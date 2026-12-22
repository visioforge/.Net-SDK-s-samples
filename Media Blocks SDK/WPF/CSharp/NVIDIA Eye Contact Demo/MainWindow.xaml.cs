using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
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
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.Types.X.VideoEncoders;

namespace MediaBlocks_NVIDIA_Eye_Contact_Demo_WPF
{
    /// <summary>
    /// Runs a camera or a file through NVIDIA Eye Contact: the eyes are redirected toward the camera, or only the
    /// gaze is measured. Shows the preview, the gaze of every face and can record to MP4. Needs Windows x64, an
    /// NVIDIA RTX GPU and the NVIDIA AR SDK with the gaze redirection feature.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        private MediaBlocksPipeline _pipeline;

        private NvidiaEyeContactBlock _eyeContact;

        private VideoCaptureDeviceInfo[] _cameras = Array.Empty<VideoCaptureDeviceInfo>();

        // Start to the first gaze event: includes loading the model on the GPU.
        private readonly Stopwatch _sinceStart = new Stopwatch();

        private bool _firstEvent;

        // The gaze readout is refreshed at most every 100 ms.
        private DateTime _lastReadout;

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

                foreach (NvidiaEyeContactMode mode in Enum.GetValues(typeof(NvidiaEyeContactMode)))
                {
                    cbMode.Items.Add(mode);
                }

                cbMode.SelectedItem = NvidiaEyeContactMode.Redirection;
                edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "eye_contact_output.mp4");

                _cameras = await DeviceEnumerator.Shared.VideoSourcesAsync();
                foreach (var camera in _cameras)
                {
                    cbCamera.Items.Add(camera.DisplayName);
                }

                if (cbCamera.Items.Count > 0)
                {
                    cbCamera.SelectedIndex = 0;
                }

                if (!NvidiaEyeContactBlock.IsAvailable())
                {
                    AddToLog("The NVIDIA Eye Contact plugin is not available: it needs Windows x64, an NVIDIA GPU and the VisioForge.CrossPlatform.Core.Windows.x64 package.");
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

            // Mode, multi-person, eye size and look-away change on the running effect; the rest applies on Start.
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

        private NvidiaEyeContactSettings CreateSettings()
        {
            return new NvidiaEyeContactSettings
            {
                Mode = (NvidiaEyeContactMode)cbMode.SelectedItem,
                MultiPerson = cbMultiPerson.IsChecked == true,
                EyeSizeSensitivity = (int)slEyeSize.Value,
                EnableLookAway = cbLookAway.IsChecked == true,
                SdkPath = string.IsNullOrWhiteSpace(edSdkPath.Text) ? null : edSdkPath.Text.Trim(),
            };
        }

        private void btCheck_Click(object sender, RoutedEventArgs e)
        {
            var availability = NvidiaEyeContactBlock.CheckAvailability(CreateSettings());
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

        private void EyeContact_GazeEstimated(object sender, NvidiaEyeContactGazeEventArgs e)
        {
            if (!_firstEvent)
            {
                _firstEvent = true;
                AddToLog($"First frame processed after {_sinceStart.ElapsedMilliseconds} ms (includes loading the model).");
            }

            var now = DateTime.UtcNow;
            if ((now - _lastReadout).TotalMilliseconds < 100)
            {
                return;
            }

            _lastReadout = now;

            var text = new StringBuilder($"{e.Timestamp:hh\\:mm\\:ss\\.ff}{Environment.NewLine}");
            if (!e.FaceDetected)
            {
                text.Append("No face");
            }

            foreach (var face in e.Faces)
            {
                // No angles: the face is found but its eyes are not (closed, covered or turned away).
                var gaze = face.GazePitch.HasValue ? $"pitch {face.GazePitch,6:F1} yaw {face.GazeYaw,6:F1}" : "gaze not estimated";
                text.AppendLine($"#{face.TrackId}: {gaze}");
            }

            Dispatcher.BeginInvoke((Action)(() => lbGaze.Text = text.ToString()));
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

            edLog.Clear();
            lbGaze.Text = "";
            await StopEngineAsync();

            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;

            MediaBlockPad videoOutput;
            if (useCamera)
            {
                var camera = _cameras[cbCamera.SelectedIndex];
                var format = camera.GetHDVideoFormatAndFrameRate(out var frameRate);
                var settings = new VideoCaptureDeviceSourceSettings(camera) { Format = format.ToFormat() };
                settings.Format.FrameRate = frameRate;
                videoOutput = new SystemVideoSourceBlock(settings).Output;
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

            _eyeContact = new NvidiaEyeContactBlock(CreateSettings());
            _eyeContact.GazeEstimated += EyeContact_GazeEstimated;

            var renderer = new VideoRendererBlock(_pipeline, VideoView1);
            _pipeline.Connect(videoOutput, _eyeContact.Input);

            if (cbRecord.IsChecked == true)
            {
                var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                var encoder = new H264EncoderBlock(new NVENCH264EncoderSettings());
                var sink = new MP4SinkBlock(new MP4SinkSettings(edOutput.Text));

                _pipeline.Connect(_eyeContact.Output, tee.Input);
                _pipeline.Connect(tee.Outputs[0], renderer.Input);
                _pipeline.Connect(tee.Outputs[1], encoder.Input);
                _pipeline.Connect(encoder.Output, sink.CreateNewInput(MediaBlockPadMediaType.Video));
            }
            else
            {
                _pipeline.Connect(_eyeContact.Output, renderer.Input);
            }

            _firstEvent = false;
            _sinceStart.Restart();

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

        // Pushes the controls onto the running effect: the mode switches on the next frame, any other change
        // loads the model again (about half a second).
        private void ApplyToRunningEffect()
        {
            if (_eyeContact == null)
            {
                return;
            }

            var settings = CreateSettings();
            _eyeContact.Settings.Mode = settings.Mode;
            _eyeContact.Settings.MultiPerson = settings.MultiPerson;
            _eyeContact.Settings.EyeSizeSensitivity = settings.EyeSizeSensitivity;
            _eyeContact.Settings.EnableLookAway = settings.EnableLookAway;
            _eyeContact.ApplySettings();
        }

        private void cbMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyToRunningEffect();
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            ApplyToRunningEffect();
        }

        private void slEyeSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (lbEyeSize == null)
            {
                return;
            }

            lbEyeSize.Content = $"Eye size sensitivity: {(int)slEyeSize.Value}";
            ApplyToRunningEffect();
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

            _eyeContact = null;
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
