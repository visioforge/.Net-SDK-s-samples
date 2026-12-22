using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;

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

namespace MediaBlocks_NVIDIA_Body_Pose_Demo_WPF
{
    /// <summary>
    /// Runs a camera or a file through NVIDIA Body Pose: 77 joints of every tracked person, in 2D or 3D. Shows the
    /// preview with the skeletons drawn on it, a readout per person, and can record to MP4 and export the poses to
    /// JSONL. Needs Windows x64, an NVIDIA RTX GPU and the NVIDIA AR SDK with the Body Pose features.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        private MediaBlocksPipeline _pipeline;

        private NvidiaBodyPoseBlock _bodyPose;

        private VideoCaptureDeviceInfo[] _cameras = Array.Empty<VideoCaptureDeviceInfo>();

        // The JSONL export, written from the bus thread; null when off.
        private StreamWriter _json;

        private readonly object _jsonLock = new object();

        private long _frameId;

        // Start to the first pose event: includes loading the models on the GPU.
        private readonly Stopwatch _sinceStart = new Stopwatch();

        private bool _firstEvent;

        // The readout is refreshed at most every 100 ms.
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

                foreach (NvidiaBodyPoseMode mode in Enum.GetValues(typeof(NvidiaBodyPoseMode)))
                {
                    cbMode.Items.Add(mode);
                }

                cbMode.SelectedItem = NvidiaBodyPoseMode.Pose2D;
                var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                edOutput.Text = Path.Combine(videos, "body_pose_output.mp4");
                edJson.Text = Path.Combine(videos, "body_pose.jsonl");

                _cameras = await DeviceEnumerator.Shared.VideoSourcesAsync();
                foreach (var camera in _cameras)
                {
                    cbCamera.Items.Add(camera.DisplayName);
                }

                if (cbCamera.Items.Count > 0)
                {
                    cbCamera.SelectedIndex = 0;
                }

                if (!NvidiaBodyPoseBlock.IsAvailable())
                {
                    AddToLog("The NVIDIA Body Pose plugin is not available: it needs Windows x64, an NVIDIA GPU and the VisioForge.CrossPlatform.Core.Windows.x64 package.");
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

            // Max people and the overlay change on the running block; the rest applies on Start.
            rbCamera.IsEnabled = !running;
            rbFile.IsEnabled = !running;
            cbCamera.IsEnabled = !running;
            edFilename.IsEnabled = !running;
            btSelectFile.IsEnabled = !running;
            cbMode.IsEnabled = !running;
            edSdkPath.IsEnabled = !running;
            btCheck.IsEnabled = !running;
            cbRecord.IsEnabled = !running;
            edOutput.IsEnabled = !running;
            cbExportJson.IsEnabled = !running;
            edJson.IsEnabled = !running;
        }

        private void AddToLog(string text)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText(text + Environment.NewLine);
                edLog.ScrollToEnd();
            }));
        }

        private NvidiaBodyPoseSettings CreateSettings()
        {
            return new NvidiaBodyPoseSettings
            {
                Mode = (NvidiaBodyPoseMode)cbMode.SelectedItem,
                MaxPeople = (int)slMaxPeople.Value,
                DrawOverlay = cbOverlay.IsChecked == true,
                SdkPath = string.IsNullOrWhiteSpace(edSdkPath.Text) ? null : edSdkPath.Text.Trim(),
            };
        }

        private void btCheck_Click(object sender, RoutedEventArgs e)
        {
            var availability = NvidiaBodyPoseBlock.CheckAvailability(CreateSettings());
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

        private void BodyPose_PoseEstimated(object sender, NvidiaBodyPoseEventArgs e)
        {
            if (!_firstEvent)
            {
                _firstEvent = true;
                AddToLog($"First frame out after {_sinceStart.ElapsedMilliseconds} ms (includes loading the models; 3D also holds 119 frames).");
            }

            WriteJson(e);

            var now = DateTime.UtcNow;
            if ((now - _lastReadout).TotalMilliseconds < 100)
            {
                return;
            }

            _lastReadout = now;

            var text = new StringBuilder($"{e.Timestamp:hh\\:mm\\:ss\\.ff}  {e.People.Count} people{Environment.NewLine}");
            foreach (var person in e.People.Take(10))
            {
                var confident = person.Keypoints.Count(k => k.Confidence > 0.5);
                text.Append($"#{person.TrackId}: {person.Box.Width}x{person.Box.Height} at {person.Box.Left},{person.Box.Top}, {confident}/77 joints");
                if (person.RootTranslation.HasValue)
                {
                    // Height from the 3D joints, meters.
                    var ys = person.Keypoints.Select(k => k.Position3D.Value.Y).ToList();
                    text.Append($", {ys.Max() - ys.Min():0.00} m tall, {person.RootTranslation.Value.Z:0.0} m away");
                }

                text.AppendLine();
            }

            Dispatcher.BeginInvoke((Action)(() => lbPeople.Text = text.ToString()));
        }

        // One line per frame in the JSON schema of NVIDIA's BodyPose3DApp (--out_json), plus the frame's timestamp
        // and the joint names.
        private void WriteJson(NvidiaBodyPoseEventArgs e)
        {
            lock (_jsonLock)
            {
                if (_json == null)
                {
                    return;
                }

                var buffer = new MemoryStream();
                using (var w = new Utf8JsonWriter(buffer))
                {
                    w.WriteStartObject();
                    w.WriteNumber("frame_id", _frameId++);
                    w.WriteNumber("timestamp_ms", (long)e.Timestamp.TotalMilliseconds);
                    w.WriteStartArray("keypoint_names");
                    foreach (NvidiaBodyPoseJoint joint in Enum.GetValues(typeof(NvidiaBodyPoseJoint)))
                    {
                        w.WriteStringValue(joint.ToString());
                    }

                    w.WriteEndArray();
                    w.WriteStartArray("detections");
                    foreach (var p in e.People)
                    {
                        w.WriteStartObject();
                        w.WriteNumber("tracking_id", p.TrackId);
                        WriteNumbers(w, "bbox", p.Box.Left, p.Box.Top, p.Box.Width, p.Box.Height);
                        w.WriteStartArray("keypoints_2d");
                        foreach (var k in p.Keypoints)
                        {
                            WriteNumbers(w, null, k.X, k.Y);
                        }

                        w.WriteEndArray();
                        w.WriteStartArray("keypoints_confidence");
                        foreach (var k in p.Keypoints)
                        {
                            w.WriteNumberValue(k.Confidence);
                        }

                        w.WriteEndArray();
                        if (p.RootTranslation.HasValue)
                        {
                            w.WriteStartArray("keypoints_3d");
                            foreach (var v in p.Keypoints.Select(k => k.Position3D.Value))
                            {
                                WriteNumbers(w, null, v.X, v.Y, v.Z);
                            }

                            w.WriteEndArray();
                            w.WriteStartArray("rest_pose");
                            foreach (var v in p.Keypoints.Select(k => k.RestPosition.Value))
                            {
                                WriteNumbers(w, null, v.X, v.Y, v.Z);
                            }

                            w.WriteEndArray();
                            w.WriteStartArray("joint_rotations");
                            foreach (var q in p.Keypoints.Select(k => k.Rotation.Value))
                            {
                                WriteNumbers(w, null, q.X, q.Y, q.Z, q.W);
                            }

                            w.WriteEndArray();
                            var r = p.RootRotation.Value;
                            var t = p.RootTranslation.Value;
                            w.WriteStartObject("root_pose");
                            WriteNumbers(w, "rotation", r.X, r.Y, r.Z, r.W);
                            WriteNumbers(w, "translation", t.X, t.Y, t.Z);
                            w.WriteEndObject();
                        }

                        w.WriteEndObject();
                    }

                    w.WriteEndArray();
                    w.WriteEndObject();
                }

                _json.WriteLine(Encoding.UTF8.GetString(buffer.ToArray()));
            }
        }

        private static void WriteNumbers(Utf8JsonWriter w, string name, params double[] values)
        {
            if (name == null)
            {
                w.WriteStartArray();
            }
            else
            {
                w.WriteStartArray(name);
            }

            foreach (var v in values)
            {
                w.WriteNumberValue(v);
            }

            w.WriteEndArray();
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
            lbPeople.Text = "";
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

            _bodyPose = new NvidiaBodyPoseBlock(CreateSettings());
            _bodyPose.PoseEstimated += BodyPose_PoseEstimated;

            if (cbExportJson.IsChecked == true)
            {
                lock (_jsonLock)
                {
                    _json = new StreamWriter(edJson.Text, false, new UTF8Encoding(false));
                    _frameId = 0;
                }
            }

            var renderer = new VideoRendererBlock(_pipeline, VideoView1);
            _pipeline.Connect(videoOutput, _bodyPose.Input);

            if (cbRecord.IsChecked == true)
            {
                var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                var encoder = new H264EncoderBlock(new NVENCH264EncoderSettings());
                var sink = new MP4SinkBlock(new MP4SinkSettings(edOutput.Text));

                _pipeline.Connect(_bodyPose.Output, tee.Input);
                _pipeline.Connect(tee.Outputs[0], renderer.Input);
                _pipeline.Connect(tee.Outputs[1], encoder.Input);
                _pipeline.Connect(encoder.Output, sink.CreateNewInput(MediaBlockPadMediaType.Video));
            }
            else
            {
                _pipeline.Connect(_bodyPose.Output, renderer.Input);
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

        // Pushes max people and the overlay switch onto the running block; both apply on the next frame.
        private void ApplyToRunningBlock()
        {
            if (_bodyPose == null)
            {
                return;
            }

            var settings = CreateSettings();
            _bodyPose.Settings.MaxPeople = settings.MaxPeople;
            _bodyPose.Settings.DrawOverlay = settings.DrawOverlay;
            _bodyPose.ApplySettings();
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            ApplyToRunningBlock();
        }

        private void slMaxPeople_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (lbMaxPeople == null)
            {
                return;
            }

            lbMaxPeople.Content = slMaxPeople.Value == 0 ? "Max people: all" : $"Max people: {(int)slMaxPeople.Value} largest";
            ApplyToRunningBlock();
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

            _bodyPose = null;

            lock (_jsonLock)
            {
                _json?.Dispose();
                _json = null;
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
                // Finish the stop first, so a recording and the export are closed properly, then close again.
                e.Cancel = true;
                await StopEngineAsync();
                _ = Dispatcher.BeginInvoke(new Action(Close));
                return;
            }

            VisioForgeX.DestroySDK();
        }
    }
}
