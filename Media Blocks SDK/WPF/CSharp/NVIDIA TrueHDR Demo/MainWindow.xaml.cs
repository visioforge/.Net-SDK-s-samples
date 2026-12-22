using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.Nvidia;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Special;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.Types.X.VideoEncoders;

namespace MediaBlocks_NVIDIA_TrueHDR_Demo_WPF
{
    /// <summary>
    /// Plays an SDR file through NVIDIA TrueHDR, which converts it to HDR10 on the GPU, with a preview and an
    /// optional HDR10 MP4 recording. Needs Windows x64, an NVIDIA RTX GPU and the NVIDIA VFX runtime with the
    /// TrueHDR feature. The preview is HDR on a display with HDR turned on in Windows, tone-mapped to SDR otherwise.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        private MediaBlocksPipeline _pipeline;

        private NvidiaTrueHdrBlock _trueHdr;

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

                edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "truehdr_output.mp4");

                if (!NvidiaTrueHdrBlock.IsAvailable())
                {
                    AddToLog("The NVIDIA TrueHDR plugin is not available: it needs Windows x64 and the VisioForge.CrossPlatform.Core.Windows.x64 package.");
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

            // The creative controls change on the running effect; the rest applies on Start.
            edSdkPath.IsEnabled = !running;
            btCheck.IsEnabled = !running;
            cbRecord.IsEnabled = !running;
            edOutput.IsEnabled = !running;
        }

        private void AddToLog(string text)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText(text + Environment.NewLine);
                edLog.ScrollToEnd();
            }));
        }

        private NvidiaTrueHdrSettings CreateSettings()
        {
            return new NvidiaTrueHdrSettings
            {
                PeakLuminance = (int)slPeakLuminance.Value,
                Contrast = (int)slContrast.Value,
                Saturation = (int)slSaturation.Value,
                MiddleGray = (int)slMiddleGray.Value,
                Debanding = cbDebanding.IsChecked == true,
                SdkPath = string.IsNullOrWhiteSpace(edSdkPath.Text) ? null : edSdkPath.Text.Trim(),
            };
        }

        private void btCheck_Click(object sender, RoutedEventArgs e)
        {
            var availability = NvidiaTrueHdrBlock.CheckAvailability(CreateSettings());
            AddToLog($"Availability: {availability}");
        }

        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            AddToLog($"Error: {e.Message}");
        }

        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() => UpdateUI(false)));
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

            var record = cbRecord.IsChecked == true;
            var source = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text), renderAudio: record));
            if (source.VideoOutput == null)
            {
                AddToLog("The file has no video stream.");
                await StopEngineAsync();
                return;
            }

            _trueHdr = new NvidiaTrueHdrBlock(CreateSettings());
            var renderer = new VideoRendererBlock(_pipeline, VideoView1);

            _pipeline.Connect(source.VideoOutput, _trueHdr.Input);

            if (record)
            {
                // HDR10 needs a 10-bit HEVC encoder: NVENC HEVC with the Main10 profile.
                var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                var encoder = new HEVCEncoderBlock(new NVENCHEVCEncoderSettings { Profile = NVENCHEVCProfile.Main10 });
                var sink = new MP4SinkBlock(new MP4SinkSettings(edOutput.Text));

                // Pace the record branch to real time: the preview renderer syncs to the clock, the encoder
                // and the sink do not, so without this the recorded file runs ahead of the play time.
                var clockSync = new ClockSyncBlock(new ClockSyncSettings());
                _pipeline.Connect(_trueHdr.Output, clockSync.Input);
                _pipeline.Connect(clockSync.Output, tee.Input);
                _pipeline.Connect(tee.Outputs[0], renderer.Input);
                _pipeline.Connect(tee.Outputs[1], encoder.Input);
                _pipeline.Connect(encoder.Output, sink.CreateNewInput(MediaBlockPadMediaType.Video));

                if (source.AudioOutput != null)
                {
                    var aac = new AACEncoderBlock();
                    var audioClockSync = new ClockSyncBlock(new ClockSyncSettings());
                    _pipeline.Connect(source.AudioOutput, audioClockSync.Input);
                    _pipeline.Connect(audioClockSync.Output, aac.Input);
                    _pipeline.Connect(aac.Output, sink.CreateNewInput(MediaBlockPadMediaType.Audio));
                }
            }
            else
            {
                _pipeline.Connect(_trueHdr.Output, renderer.Input);
            }

            if (!await _pipeline.StartAsync())
            {
                AddToLog("The pipeline did not start.");
                await StopEngineAsync();
                return;
            }

            UpdateUI(true);
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopEngineAsync();
            UpdateUI(false);
        }

        private void Control_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (lbMiddleGray == null)
            {
                return;
            }

            lbPeakLuminance.Content = $"Peak luminance: {slPeakLuminance.Value:F0} nits";
            lbContrast.Content = $"Contrast: {slContrast.Value:F0}";
            lbSaturation.Content = $"Saturation: {slSaturation.Value:F0}";
            lbMiddleGray.Content = $"Middle gray: {slMiddleGray.Value:F0}";
            ApplyLiveSettings();
        }

        private void cbDebanding_Click(object sender, RoutedEventArgs e)
        {
            ApplyLiveSettings();
        }

        // The creative controls change on the running effect.
        private void ApplyLiveSettings()
        {
            if (_trueHdr == null)
            {
                return;
            }

            _trueHdr.Settings.PeakLuminance = (int)slPeakLuminance.Value;
            _trueHdr.Settings.Contrast = (int)slContrast.Value;
            _trueHdr.Settings.Saturation = (int)slSaturation.Value;
            _trueHdr.Settings.MiddleGray = (int)slMiddleGray.Value;
            _trueHdr.Settings.Debanding = cbDebanding.IsChecked == true;
            _trueHdr.ApplySettings();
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
            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                await _pipeline.StopAsync();
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }

            _trueHdr = null;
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
