using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.Nvidia;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.Types.X.VideoEncoders;

namespace MediaBlocks_NVIDIA_VSR_Demo_WPF
{
    /// <summary>
    /// Plays a file through NVIDIA Video Super Resolution: upscaling, denoise or deblur on the GPU, with a
    /// preview and an optional MP4 recording. Needs Windows x64, an NVIDIA RTX GPU and the NVIDIA VFX runtime
    /// with the Video Super Resolution feature.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        private MediaBlocksPipeline _pipeline;

        private NvidiaVideoSuperResolutionBlock _vsr;

        private System.Windows.Threading.DispatcherTimer _timer;

        // Frames out of the effect, counted on the streaming thread.
        private long _frames;

        private long _framesAtLastTick;

        private readonly Stopwatch _sinceStart = new Stopwatch();

        // Start to the first processed frame: includes loading the model on the GPU.
        private long _firstFrameMs = -1;

        public MainWindow()
        {
            InitializeComponent();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                foreach (NvidiaVideoSuperResolutionMode mode in Enum.GetValues(typeof(NvidiaVideoSuperResolutionMode)))
                {
                    cbMode.Items.Add(mode);
                }

                cbMode.SelectedItem = NvidiaVideoSuperResolutionMode.High;
                edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "vsr_output.mp4");

                _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                _timer.Tick += Timer_Tick;

                if (!NvidiaVideoSuperResolutionBlock.IsAvailable())
                {
                    AddToLog("The NVIDIA VSR plugin is not available: it needs Windows x64 and the VisioForge.CrossPlatform.Core.Windows.x64 package.");
                }

                UpdateUI(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);

                if (!_closeAfterInit)
                {
                    MessageBox.Show(this, $"Error during initialization: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                _loading = false;

                if (_closeAfterInit)
                {
                    Close();
                }
            }
        }

        private void UpdateUI(bool running)
        {
            btStart.IsEnabled = !running;
            btStop.IsEnabled = running;

            // Strength changes on the running effect; everything else applies on Start.
            cbMode.IsEnabled = !running;
            edSdkPath.IsEnabled = !running;
            btCheck.IsEnabled = !running;
            cbRecord.IsEnabled = !running;
            edOutput.IsEnabled = !running;
            UpdateSizeFields(running);
        }

        private void UpdateSizeFields(bool running)
        {
            var resizes = cbMode.SelectedItem is NvidiaVideoSuperResolutionMode mode && !NvidiaVideoSuperResolutionSettings.KeepsInputSize(mode);
            edWidth.IsEnabled = resizes && !running;
            edHeight.IsEnabled = resizes && !running;
        }

        private void AddToLog(string text)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText(text + Environment.NewLine);
                edLog.ScrollToEnd();
            }));
        }

        private NvidiaVideoSuperResolutionSettings CreateSettings()
        {
            var mode = (NvidiaVideoSuperResolutionMode)cbMode.SelectedItem;
            var settings = new NvidiaVideoSuperResolutionSettings
            {
                Mode = mode,
                Strength = slStrength.Value,
                SdkPath = string.IsNullOrWhiteSpace(edSdkPath.Text) ? null : edSdkPath.Text.Trim(),
            };

            // Denoise and deblur keep the input size; the upscale modes take the size typed in.
            if (!NvidiaVideoSuperResolutionSettings.KeepsInputSize(mode))
            {
                settings.Width = int.Parse(edWidth.Text);
                settings.Height = int.Parse(edHeight.Text);
            }

            return settings;
        }

        private void btCheck_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var availability = NvidiaVideoSuperResolutionBlock.CheckAvailability(CreateSettings());
                AddToLog($"Availability: {availability}");
            }
            catch (Exception ex)
            {
                AddToLog($"Check failed: {ex.Message}");
            }
        }

        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            AddToLog($"Error: {e.Message}");
        }

        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                _timer.Stop();
                _sinceStart.Stop();
                UpdateUI(false);
            }));
        }

        private void Grabber_OnVideoFrameBuffer(object sender, VideoFrameXBufferEventArgs e)
        {
            if (Interlocked.Increment(ref _frames) == 1)
            {
                Interlocked.Exchange(ref _firstFrameMs, _sinceStart.ElapsedMilliseconds);
                AddToLog($"First frame {e.Frame.Width}x{e.Frame.Height} after {_sinceStart.ElapsedMilliseconds} ms (includes loading the model).");
            }
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            var frames = Interlocked.Read(ref _frames);
            var fps = frames - _framesAtLastTick;
            _framesAtLastTick = frames;

            var firstFrame = Interlocked.Read(ref _firstFrameMs);
            lbStatus.Text = $"{fps} fps, {frames} frames" + (firstFrame >= 0 ? $", first frame after {firstFrame} ms" : ", waiting for the first frame");
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(edFilename.Text))
            {
                MessageBox.Show(this, "Select a video file.");
                return;
            }

            NvidiaVideoSuperResolutionSettings settings;
            try
            {
                settings = CreateSettings();
                settings.Validate();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Settings");
                return;
            }

            edLog.Clear();
            await StopEngineAsync();

            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;

            var source = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text), renderAudio: false));
            if (source.VideoOutput == null)
            {
                AddToLog("The file has no video stream.");
                await StopEngineAsync();
                return;
            }

            _vsr = new NvidiaVideoSuperResolutionBlock(settings);

            // Counts the frames the effect produces; RGBA is converted on the GPU before the download.
            var grabber = new VideoSampleGrabberBlock(VideoFormatX.RGBA);
            grabber.OnVideoFrameBuffer += Grabber_OnVideoFrameBuffer;

            var renderer = new VideoRendererBlock(_pipeline, VideoView1);

            _pipeline.Connect(source.VideoOutput, _vsr.Input);
            _pipeline.Connect(_vsr.Output, grabber.Input);

            if (cbRecord.IsChecked == true)
            {
                var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                var encoder = new H264EncoderBlock(new NVENCH264EncoderSettings());
                var sink = new MP4SinkBlock(new MP4SinkSettings(edOutput.Text));

                _pipeline.Connect(grabber.Output, tee.Input);
                _pipeline.Connect(tee.Outputs[0], renderer.Input);
                _pipeline.Connect(tee.Outputs[1], encoder.Input);
                _pipeline.Connect(encoder.Output, sink.CreateNewInput(MediaBlockPadMediaType.Video));
            }
            else
            {
                _pipeline.Connect(grabber.Output, renderer.Input);
            }

            Interlocked.Exchange(ref _frames, 0);
            Interlocked.Exchange(ref _firstFrameMs, -1);
            _framesAtLastTick = 0;
            lbStatus.Text = "";
            _sinceStart.Restart();

            if (!await _pipeline.StartAsync())
            {
                AddToLog("The pipeline did not start.");
                await StopEngineAsync();
                return;
            }

            _timer.Start();
            UpdateUI(true);
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopEngineAsync();
            UpdateUI(false);
        }

        private void slStrength_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (lbStrength == null)
            {
                return;
            }

            lbStrength.Content = $"Strength: {slStrength.Value:F2}";

            // Strength is the one setting that changes on the running effect.
            if (_vsr != null)
            {
                _vsr.Settings.Strength = slStrength.Value;
                _vsr.ApplySettings();
            }
        }

        private void cbMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateSizeFields(btStop.IsEnabled);
        }

        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Video files|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.ts|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                edFilename.Text = dlg.FileName;
            }
        }

        private async Task StopEngineAsync()
        {
            _timer?.Stop();

            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                await _pipeline.StopAsync();
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }

            _vsr = null;
        }

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            if (_pipeline != null)
            {
                // Finish the stop first, so a recording is closed properly, then close again.
                e.Cancel = true;
                await StopEngineAsync();
                _ = Dispatcher.BeginInvoke(new Action(Close));
                return;
            }

            VisioForgeX.DestroySDK();
        }
    }
}
