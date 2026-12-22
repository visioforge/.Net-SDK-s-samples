using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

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

namespace MediaBlocks_NVIDIA_VFG_Demo_WPF
{
    /// <summary>
    /// Plays a file through NVIDIA Video Frame Generation: 2x or 4x the frame rate, generated on the GPU, with a
    /// preview and an optional MP4 recording. Needs Windows x64, an NVIDIA RTX 40 series or newer GPU and the
    /// NVIDIA VFX runtime with the Video Frame Generation feature.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        private MediaBlocksPipeline _pipeline;

        private System.Windows.Threading.DispatcherTimer _timer;

        // Frames out of the effect, counted on the streaming thread.
        private long _frames;

        private long _framesAtLastTick;

        private readonly Stopwatch _sinceStart = new Stopwatch();

        // Start to the first output frame: includes loading the model on the GPU.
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

                foreach (NvidiaVideoFrameGenerationMultiplier multiplier in Enum.GetValues(typeof(NvidiaVideoFrameGenerationMultiplier)))
                {
                    cbMultiplier.Items.Add(multiplier);
                }

                foreach (NvidiaVideoFrameGenerationQuality quality in Enum.GetValues(typeof(NvidiaVideoFrameGenerationQuality)))
                {
                    cbQuality.Items.Add(quality);
                }

                cbMultiplier.SelectedItem = NvidiaVideoFrameGenerationMultiplier.X2;
                cbQuality.SelectedItem = NvidiaVideoFrameGenerationQuality.Medium;
                edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "vfg_output.mp4");

                _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                _timer.Tick += Timer_Tick;

                if (!NvidiaVideoFrameGenerationBlock.IsAvailable())
                {
                    AddToLog("The NVIDIA Video Frame Generation plugin is not available: it needs Windows x64 and the VisioForge.CrossPlatform.Core.Windows.x64 package.");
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

            // Every setting applies on Start: the effect does not change while it runs.
            pnSettings.IsEnabled = !running;
        }

        private void AddToLog(string text)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText(text + Environment.NewLine);
                edLog.ScrollToEnd();
            }));
        }

        private NvidiaVideoFrameGenerationSettings CreateSettings()
        {
            return new NvidiaVideoFrameGenerationSettings
            {
                Multiplier = (NvidiaVideoFrameGenerationMultiplier)cbMultiplier.SelectedItem,
                Quality = (NvidiaVideoFrameGenerationQuality)cbQuality.SelectedItem,
                AutomaticShotChangeDetection = cbShotChange.IsChecked == true,
                SdkPath = string.IsNullOrWhiteSpace(edSdkPath.Text) ? null : edSdkPath.Text.Trim(),
            };
        }

        private void btCheck_Click(object sender, RoutedEventArgs e)
        {
            var availability = NvidiaVideoFrameGenerationBlock.CheckAvailability(CreateSettings());
            AddToLog($"Availability: {availability}");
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
                AddToLog($"First frame after {_sinceStart.ElapsedMilliseconds} ms (includes loading the model).");
            }
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            var frames = Interlocked.Read(ref _frames);
            var fps = frames - _framesAtLastTick;
            _framesAtLastTick = frames;

            var firstFrame = Interlocked.Read(ref _firstFrameMs);
            lbStatus.Text = $"{fps} fps out, {frames} frames" + (firstFrame >= 0 ? $", first frame after {firstFrame} ms" : ", waiting for the first frame");
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(edFilename.Text))
            {
                MessageBox.Show(this, "Select a video file.");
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

            var vfg = new NvidiaVideoFrameGenerationBlock(CreateSettings());

            // Counts the frames the effect writes: originals and generated ones.
            var grabber = new VideoSampleGrabberBlock(VideoFormatX.RGBA);
            grabber.OnVideoFrameBuffer += Grabber_OnVideoFrameBuffer;

            var renderer = new VideoRendererBlock(_pipeline, VideoView1);

            _pipeline.Connect(source.VideoOutput, vfg.Input);
            _pipeline.Connect(vfg.Output, grabber.Input);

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
