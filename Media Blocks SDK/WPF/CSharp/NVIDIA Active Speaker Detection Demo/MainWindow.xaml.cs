using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Nvidia;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AI;
using VisioForge.Core.Types.X.Nvidia;
using VisioForge.Core.Types.X.Sources;

namespace MediaBlocks_NVIDIA_Active_Speaker_Detection_Demo_WPF
{
    /// <summary>
    /// Runs a camera with its microphone, or a video file with one audio track per speaker (or the mixed audio and
    /// its diarization), through NVIDIA Active Speaker Detection: shows which face speaks and which audio belongs to
    /// it. Needs Windows x64, an NVIDIA RTX GPU and the NVIDIA AR SDK with the Active Speaker Detection feature.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        private MediaBlocksPipeline _pipeline;

        private VideoCaptureDeviceInfo[] _cameras = Array.Empty<VideoCaptureDeviceInfo>();

        private AudioCaptureDeviceInfo[] _microphones = Array.Empty<AudioCaptureDeviceInfo>();

        // The face readout is refreshed at most every 100 ms.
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

                cbMode.ItemsSource = Enum.GetValues(typeof(NvidiaActiveSpeakerDetectionMode));
                cbMode.SelectedItem = NvidiaActiveSpeakerDetectionMode.Tracks;
                cbVoiceActivity.ItemsSource = Enum.GetValues(typeof(NvidiaActiveSpeakerVoiceActivityFilter));
                cbVoiceActivity.SelectedItem = NvidiaActiveSpeakerVoiceActivityFilter.Vad;
                cbSmoothing.ItemsSource = Enum.GetValues(typeof(NvidiaActiveSpeakerSmoothing));
                cbSmoothing.SelectedItem = NvidiaActiveSpeakerSmoothing.Default;

                _cameras = await DeviceEnumerator.Shared.VideoSourcesAsync();
                cbCamera.ItemsSource = _cameras.Select(c => c.DisplayName).ToList();
                cbCamera.SelectedIndex = _cameras.Length > 0 ? 0 : -1;

                _microphones = await DeviceEnumerator.Shared.AudioSourcesAsync();
                cbMicrophone.ItemsSource = _microphones.Select(m => m.DisplayName).ToList();
                cbMicrophone.SelectedIndex = _microphones.Length > 0 ? 0 : -1;

                if (!NvidiaActiveSpeakerDetectionBlock.IsAvailable())
                {
                    AddToLog("The NVIDIA Active Speaker Detection plugin is not available: it needs Windows x64, an NVIDIA GPU and the VisioForge.CrossPlatform.Core.Windows.x64 package.");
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
            rbCamera.IsEnabled = !running;
            rbFile.IsEnabled = !running;
            cbCamera.IsEnabled = !running;
            cbMicrophone.IsEnabled = !running;
            edFilename.IsEnabled = !running;
            btSelectFile.IsEnabled = !running;
            cbMode.IsEnabled = !running;
            btAddTrack.IsEnabled = !running;
            btRemoveTrack.IsEnabled = !running;
            edDiarization.IsEnabled = !running;
            btSelectDiarization.IsEnabled = !running;
            cbOverlay.IsEnabled = !running;
            cbVoiceActivity.IsEnabled = !running;
            cbSmoothing.IsEnabled = !running;
            edSdkPath.IsEnabled = !running;
            btCheck.IsEnabled = !running;
        }

        private void AddToLog(string text)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText(text + Environment.NewLine);
                edLog.ScrollToEnd();
            }));
        }

        // Audio ID n for input n; in mixed mode speaker n of the diarization gets audio ID n.
        private NvidiaActiveSpeakerDetectionSettings CreateSettings(int audioInputs, IEnumerable<int> speakers)
        {
            var settings = new NvidiaActiveSpeakerDetectionSettings(Enumerable.Range(0, audioInputs).Select(i => new NvidiaActiveSpeakerAudioInput(i)).ToArray())
            {
                Mode = (NvidiaActiveSpeakerDetectionMode)cbMode.SelectedItem,
                Smoothing = (NvidiaActiveSpeakerSmoothing)cbSmoothing.SelectedItem,
                DrawOverlay = cbOverlay.IsChecked == true,
                SdkPath = string.IsNullOrWhiteSpace(edSdkPath.Text) ? null : edSdkPath.Text.Trim(),
            };

            if (settings.Mode == NvidiaActiveSpeakerDetectionMode.Tracks)
            {
                settings.VoiceActivityFilter = (NvidiaActiveSpeakerVoiceActivityFilter)cbVoiceActivity.SelectedItem;
            }

            foreach (var speaker in speakers)
            {
                settings.SpeakerAudioIds[speaker] = speaker;
            }

            return settings;
        }

        // NVIDIA's sample format: { "words": [ { "start": 0.2, "end": 0.6, "speaker_id": 0 }, ... ] }, seconds.
        private static List<SpeakerSegment> ReadDiarization(string file)
        {
            using (var json = JsonDocument.Parse(File.ReadAllText(file)))
            {
                return json.RootElement.GetProperty("words").EnumerateArray()
                    .Select(w => new SpeakerSegment(
                        w.GetProperty("speaker_id").GetInt32(),
                        TimeSpan.FromSeconds(w.GetProperty("start").GetDouble()),
                        TimeSpan.FromSeconds(w.GetProperty("end").GetDouble()),
                        1.0))
                    .ToList();
            }
        }

        private void btCheck_Click(object sender, RoutedEventArgs e)
        {
            var settings = CreateSettings(1, new[] { 0 });
            settings.Mode = NvidiaActiveSpeakerDetectionMode.Tracks;
            AddToLog($"Availability: {NvidiaActiveSpeakerDetectionBlock.CheckAvailability(settings)}");
        }

        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            AddToLog($"Error: {e.Message}");
        }

        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() => UpdateUI(false)));
        }

        private void Detector_StateChanged(object sender, NvidiaActiveSpeakerStateEventArgs e)
        {
            var text = e.State == NvidiaActiveSpeakerState.Ready
                ? $"Ready after {e.Elapsed.TotalSeconds:F1} s; the video runs {e.Lookahead.TotalSeconds:F2} s ({e.LookaheadFrames} frames) behind."
                : "Loading the model...";
            AddToLog(text);
            Dispatcher.BeginInvoke((Action)(() => lbStatus.Text = text));
        }

        private void Detector_SpeakerDetected(object sender, NvidiaActiveSpeakerEventArgs e)
        {
            var now = DateTime.UtcNow;
            if ((now - _lastReadout).TotalMilliseconds < 100)
            {
                return;
            }

            _lastReadout = now;

            var text = new StringBuilder($"{e.Timestamp:hh\\:mm\\:ss\\.ff}{Environment.NewLine}");
            if (e.Faces.Count == 0)
            {
                text.Append("No face");
            }

            foreach (var face in e.Faces)
            {
                var audio = face.AudioId.HasValue ? $"audio {face.AudioId}" : "no audio";
                text.AppendLine($"Track {face.TrackId}: {audio}{(face.IsSpeaking ? ", SPEAKING" : string.Empty)}");
            }

            Dispatcher.BeginInvoke((Action)(() => lbFaces.Text = text.ToString()));
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            var useCamera = rbCamera.IsChecked == true;
            var mode = (NvidiaActiveSpeakerDetectionMode)cbMode.SelectedItem;
            if (useCamera && (cbCamera.SelectedIndex < 0 || cbMicrophone.SelectedIndex < 0))
            {
                MessageBox.Show(this, "Select a camera and a microphone.");
                return;
            }

            if (!useCamera && !File.Exists(edFilename.Text))
            {
                MessageBox.Show(this, "Select a video file.");
                return;
            }

            if (mode == NvidiaActiveSpeakerDetectionMode.Mixed && (useCamera || lbTracks.Items.Count > 1 || !File.Exists(edDiarization.Text)))
            {
                MessageBox.Show(this, "Mixed mode: a video file, at most one audio file (the mixed audio) and the diarization JSON.");
                return;
            }

            edLog.Clear();
            lbFaces.Text = "";
            lbStatus.Text = "";
            await StopEngineAsync();

            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;

            // The video and one audio output per speaker (or the one mixed audio).
            MediaBlockPad videoOutput;
            var audioOutputs = new List<MediaBlockPad>();
            if (useCamera)
            {
                var camera = _cameras[cbCamera.SelectedIndex];
                var format = camera.GetHDVideoFormatAndFrameRate(out var frameRate);
                var settings = new VideoCaptureDeviceSourceSettings(camera) { Format = format.ToFormat() };
                settings.Format.FrameRate = frameRate;
                videoOutput = new SystemVideoSourceBlock(settings).Output;
                audioOutputs.Add(new SystemAudioSourceBlock(_microphones[cbMicrophone.SelectedIndex].CreateSourceSettings()).Output);
            }
            else
            {
                var tracks = lbTracks.Items.Cast<string>().ToList();
                var source = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text), renderAudio: tracks.Count == 0));
                videoOutput = source.VideoOutput;
                if (tracks.Count == 0)
                {
                    audioOutputs.Add(source.AudioOutput);
                }

                foreach (var track in tracks)
                {
                    audioOutputs.Add(new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(track), renderVideo: false)).AudioOutput);
                }

                if (videoOutput == null || audioOutputs.Contains(null))
                {
                    AddToLog("A file has no video or no audio stream.");
                    await StopEngineAsync();
                    return;
                }
            }

            var timeline = mode == NvidiaActiveSpeakerDetectionMode.Mixed ? ReadDiarization(edDiarization.Text) : null;
            NvidiaActiveSpeakerDetectionBlock detector;
            try
            {
                detector = new NvidiaActiveSpeakerDetectionBlock(CreateSettings(audioOutputs.Count, timeline?.Select(s => s.SpeakerId).Distinct() ?? Enumerable.Empty<int>()));
            }
            catch (ArgumentException ex)
            {
                AddToLog(ex.Message);
                await StopEngineAsync();
                return;
            }

            detector.StateChanged += Detector_StateChanged;
            detector.SpeakerDetected += Detector_SpeakerDetected;
            if (timeline != null)
            {
                detector.SetSpeakerTimeline(timeline);
            }

            _pipeline.Connect(videoOutput, detector.Input);
            _pipeline.Connect(detector.Output, new VideoRendererBlock(_pipeline, VideoView1).Input);

            // Every audio output must go somewhere: the first one is played, the others are dropped.
            for (var i = 0; i < audioOutputs.Count; i++)
            {
                _pipeline.Connect(audioOutputs[i], detector.AudioInputs[i]);
                _pipeline.Connect(detector.AudioOutputs[i], i == 0 ? new AudioRendererBlock().Input : new NullRendererBlock(MediaBlockPadMediaType.Audio).Input);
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

        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Video files|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.ts|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                edFilename.Text = dlg.FileName;
                rbFile.IsChecked = true;
            }
        }

        private void btAddTrack_Click(object sender, RoutedEventArgs e)
        {
            if (lbTracks.Items.Count >= NvidiaActiveSpeakerDetectionSettings.MaxSpeakers)
            {
                MessageBox.Show(this, $"Up to {NvidiaActiveSpeakerDetectionSettings.MaxSpeakers} audio tracks.");
                return;
            }

            var dlg = new OpenFileDialog { Filter = "Audio files|*.wav;*.mp3;*.m4a;*.flac;*.ogg|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                lbTracks.Items.Add(dlg.FileName);
            }
        }

        private void btRemoveTrack_Click(object sender, RoutedEventArgs e)
        {
            if (lbTracks.SelectedItem != null)
            {
                lbTracks.Items.Remove(lbTracks.SelectedItem);
            }
        }

        private void btSelectDiarization_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "JSON files|*.json|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                edDiarization.Text = dlg.FileName;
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
                // Finish the stop first, then close again.
                e.Cancel = true;
                await StopEngineAsync();
                _ = Dispatcher.BeginInvoke(new Action(Close));
                return;
            }

            VisioForgeX.DestroySDK();
        }
    }
}
