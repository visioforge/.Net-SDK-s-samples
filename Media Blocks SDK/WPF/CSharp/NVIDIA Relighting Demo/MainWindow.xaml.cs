using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.Nvidia;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.Types.X.VideoEncoders;

namespace MediaBlocks_NVIDIA_Relighting_Demo_WPF
{
    /// <summary>
    /// Runs a camera or a file through NVIDIA Relighting: the person is lit by an HDRI panorama and placed over the
    /// original background, an image or the panorama itself. Light direction, field of view, panorama, background
    /// and matte change while the video plays. Needs Windows x64, an NVIDIA RTX GPU and the NVIDIA Video Effects
    /// SDK with the Relighting and AI Green Screen features.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        private MediaBlocksPipeline _pipeline;

        private NvidiaRelightingBlock _relighting;

        private VideoCaptureDeviceInfo[] _cameras = Array.Empty<VideoCaptureDeviceInfo>();

        // Full paths of the panoramas listed in cbHdri, in the same order.
        private readonly List<string> _hdriFiles = new List<string>();

        // Turns the light around the person: 2 degrees every 40 ms.
        private readonly DispatcherTimer _rotateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };

        public MainWindow()
        {
            InitializeComponent();
            _rotateTimer.Tick += (s, e) => slPan.Value = slPan.Value >= 180 ? -180 : slPan.Value + 2;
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

                // The sample panoramas copied next to the exe (Poly Haven, CC0).
                var hdriFolder = Path.Combine(AppContext.BaseDirectory, "HDRI");
                if (Directory.Exists(hdriFolder))
                {
                    foreach (var file in Directory.GetFiles(hdriFolder, "*.hdr").OrderBy(f => f))
                    {
                        AddHdri(file);
                    }
                }

                // Transparent is left out: the video view shows no alpha.
                cbBackground.Items.Add(NvidiaRelightingBackgroundMode.Original);
                cbBackground.Items.Add(NvidiaRelightingBackgroundMode.Image);
                cbBackground.Items.Add(NvidiaRelightingBackgroundMode.Environment);
                cbBackground.SelectedIndex = 0;

                foreach (NvidiaRelightingMatteSource matte in Enum.GetValues(typeof(NvidiaRelightingMatteSource)))
                {
                    cbMatte.Items.Add(matte);
                }

                cbMatte.SelectedIndex = 0;

                foreach (NvidiaRelightingGreenScreenMode mode in Enum.GetValues(typeof(NvidiaRelightingGreenScreenMode)))
                {
                    cbGreenScreen.Items.Add(mode);
                }

                cbGreenScreen.SelectedIndex = 0;

                edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "relighting_output.mp4");

                _cameras = await DeviceEnumerator.Shared.VideoSourcesAsync();
                foreach (var camera in _cameras)
                {
                    cbCamera.Items.Add(camera.DisplayName);
                }

                if (cbCamera.Items.Count > 0)
                {
                    cbCamera.SelectedIndex = 0;
                }

                if (!NvidiaRelightingBlock.IsAvailable())
                {
                    AddToLog("The NVIDIA Relighting plugin is not available: it needs Windows x64, an NVIDIA GPU and the VisioForge.CrossPlatform.Core.Windows.x64 package.");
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

        private void AddHdri(string file)
        {
            _hdriFiles.Add(file);
            cbHdri.Items.Add(Path.GetFileName(file));
            cbHdri.SelectedIndex = cbHdri.Items.Count - 1;
        }

        private void UpdateUI(bool running)
        {
            btStart.IsEnabled = !running;
            btStop.IsEnabled = running;

            // The relighting controls change the running effect; the rest applies on Start.
            rbCamera.IsEnabled = !running;
            rbFile.IsEnabled = !running;
            cbCamera.IsEnabled = !running;
            edFilename.IsEnabled = !running;
            btSelectFile.IsEnabled = !running;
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

        private NvidiaRelightingSettings CreateSettings()
        {
            return new NvidiaRelightingSettings
            {
                HdriFile = cbHdri.SelectedIndex >= 0 ? _hdriFiles[cbHdri.SelectedIndex] : null,
                Pan = (float)slPan.Value,
                VerticalFieldOfView = (float)slVfov.Value,
                BackgroundMode = (NvidiaRelightingBackgroundMode)cbBackground.SelectedItem,
                BackgroundImageFile = string.IsNullOrEmpty(edImage.Text) ? null : edImage.Text,
                MatteSource = (NvidiaRelightingMatteSource)cbMatte.SelectedItem,
                GreenScreenMode = (NvidiaRelightingGreenScreenMode)cbGreenScreen.SelectedItem,
                SdkPath = string.IsNullOrWhiteSpace(edSdkPath.Text) ? null : edSdkPath.Text.Trim(),
            };
        }

        private void btCheck_Click(object sender, RoutedEventArgs e)
        {
            var availability = NvidiaRelightingBlock.CheckAvailability(CreateSettings());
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
            var useCamera = rbCamera.IsChecked == true;
            if (useCamera && cbCamera.SelectedIndex < 0)
            {
                MessageBox.Show(this, "No camera found.");
                return;
            }

            if (!useCamera && !File.Exists(edFilename.Text))
            {
                MessageBox.Show(this, "Select a video file.");
                return;
            }

            // A missing panorama or an Image background without an image is refused here, before anything starts.
            var settings = CreateSettings();
            try
            {
                settings.Validate();
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(this, ex.Message);
                return;
            }

            edLog.Clear();
            await StopEngineAsync();

            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;

            MediaBlockPad videoOutput;
            if (useCamera)
            {
                var camera = _cameras[cbCamera.SelectedIndex];
                var format = camera.GetHDVideoFormatAndFrameRate(out var frameRate);
                var cameraSettings = new VideoCaptureDeviceSourceSettings(camera) { Format = format.ToFormat() };
                cameraSettings.Format.FrameRate = frameRate;
                videoOutput = new SystemVideoSourceBlock(cameraSettings).Output;
            }
            else
            {
                var source = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text), renderAudio: false));
                videoOutput = source.VideoOutput;
                if (videoOutput == null)
                {
                    AddToLog("The file has no video stream.");
                    await StopEngineAsync();
                    return;
                }
            }

            _relighting = new NvidiaRelightingBlock(settings);

            var renderer = new VideoRendererBlock(_pipeline, VideoView1);
            _pipeline.Connect(videoOutput, _relighting.Input);

            if (cbRecord.IsChecked == true)
            {
                var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                var encoder = new H264EncoderBlock(new NVENCH264EncoderSettings());
                var sink = new MP4SinkBlock(new MP4SinkSettings(edOutput.Text));

                _pipeline.Connect(_relighting.Output, tee.Input);
                _pipeline.Connect(tee.Outputs[0], renderer.Input);
                _pipeline.Connect(tee.Outputs[1], encoder.Input);
                _pipeline.Connect(encoder.Output, sink.CreateNewInput(MediaBlockPadMediaType.Video));
            }
            else
            {
                _pipeline.Connect(_relighting.Output, renderer.Input);
            }

            // For a file the start waits for the first frame, so this includes loading the models on the GPU.
            var started = Stopwatch.StartNew();
            if (!await _pipeline.StartAsync())
            {
                AddToLog("The pipeline did not start.");
                await StopEngineAsync();
                return;
            }

            AddToLog($"Started in {started.ElapsedMilliseconds} ms.");
            UpdateUI(true);
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            _rotateTimer.Stop();
            cbRotate.IsChecked = false;
            await StopEngineAsync();
            UpdateUI(false);
        }

        // Pushes the controls onto the running effect; every change takes effect on the next frame.
        private void ApplyToRunningEffect()
        {
            if (_relighting == null)
            {
                return;
            }

            var settings = CreateSettings();
            _relighting.Settings.HdriFile = settings.HdriFile;
            _relighting.Settings.Pan = settings.Pan;
            _relighting.Settings.VerticalFieldOfView = settings.VerticalFieldOfView;
            _relighting.Settings.BackgroundMode = settings.BackgroundMode;
            _relighting.Settings.BackgroundImageFile = settings.BackgroundImageFile;
            _relighting.Settings.MatteSource = settings.MatteSource;
            _relighting.Settings.GreenScreenMode = settings.GreenScreenMode;

            try
            {
                _relighting.ApplySettings();
            }
            catch (ArgumentException ex)
            {
                AddToLog(ex.Message);
            }
        }

        private void Setting_Changed(object sender, SelectionChangedEventArgs e)
        {
            ApplyToRunningEffect();
        }

        private void slPan_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (lbPan == null)
            {
                return;
            }

            lbPan.Content = $"Pan: {slPan.Value:F0}°";
            ApplyToRunningEffect();
        }

        private void slVfov_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (lbVfov == null)
            {
                return;
            }

            lbVfov.Content = $"Vertical field of view: {slVfov.Value:F0}°";
            ApplyToRunningEffect();
        }

        private void cbRotate_Click(object sender, RoutedEventArgs e)
        {
            if (cbRotate.IsChecked == true)
            {
                _rotateTimer.Start();
            }
            else
            {
                _rotateTimer.Stop();
            }
        }

        private void btSelectHdri_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "HDRI panoramas|*.hdr;*.exr" };
            if (dlg.ShowDialog() == true)
            {
                AddHdri(dlg.FileName);
            }
        }

        private void btSelectImage_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp" };
            if (dlg.ShowDialog() == true)
            {
                edImage.Text = dlg.FileName;
                cbBackground.SelectedItem = NvidiaRelightingBackgroundMode.Image;
                ApplyToRunningEffect();
            }
        }

        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Video files|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.ts|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                edFilename.Text = dlg.FileName;
                rbFile.IsChecked = true;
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

            _relighting = null;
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

            _rotateTimer.Stop();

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
