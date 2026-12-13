using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using VisioForge.Core;
using VisioForge.Core.GStreamer;
using VisioForge.Core.Helpers;
using VisioForge.Core.LiveVideoCompositorV2;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Decklink;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.Types.MediaInfo;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.Decklink;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.UI.WPF;
using Rect = VisioForge.Core.Types.Rect;

namespace Multi_Camera_Switcher_Demo
{
    public partial class MainWindow : Window
    {
        // The program format, and the SDI output mode that matches it.
        private const int OutputWidth = 1920;
        private const int OutputHeight = 1080;
        private const DecklinkMode SdiMode = DecklinkMode.HD1080p25;

        private const string NdiPrefix = "NDI: ";
        private const string DecklinkPrefix = "DeckLink: ";

        private static readonly Rect FullFrame = new Rect(0, 0, OutputWidth, OutputHeight);

        private LiveVideoCompositor _compositor;

        // One input per camera slot; null for an empty slot.
        private readonly LVCInput[] _cameras = new LVCInput[4];

        private LVCVideoAudioOutput _recording;

        private NDISourceInfo[] _ndiSources = Array.Empty<NDISourceInfo>();
        private DecklinkVideoSourceInfo[] _decklinkInputs = Array.Empty<DecklinkVideoSourceInfo>();
        private DecklinkVideoSinkInfo[] _decklinkOutputs = Array.Empty<DecklinkVideoSinkInfo>();

        private readonly ComboBox[] _sources;
        private readonly VideoView[] _views;
        private readonly Border[] _tiles;
        private readonly TextBlock[] _labels;

        private bool _closing;

        private Task _loading;

        private Task _starting;

        public MainWindow()
        {
            InitializeComponent();

            _sources = new[] { cbSource1, cbSource2, cbSource3, cbSource4 };
            _views = new[] { View1, View2, View3, View4 };
            _tiles = new[] { Tile1, Tile2, Tile3, Tile4 };
            _labels = new[] { lbTile1, lbTile2, lbTile3, lbTile4 };
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = LoadAsync();
            await _loading;
        }

        private async Task LoadAsync()
        {
            IsEnabled = false;
            await VisioForgeX.InitSDKAsync();

            Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

            cbDecklinkInputMode.ItemsSource = new[]
            {
                DecklinkMode.HD1080p25, DecklinkMode.HD1080p2997, DecklinkMode.HD1080p30, DecklinkMode.HD1080p50,
                DecklinkMode.HD1080p5994, DecklinkMode.HD1080p60, DecklinkMode.HD1080i50, DecklinkMode.HD720p50
            };
            cbDecklinkInputMode.SelectedIndex = 0;

            await RefreshSourcesAsync();

            IsEnabled = !_closing;
            SetRunning(false);
        }

        private async void btRefresh_Click(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;
            await RefreshSourcesAsync();
            IsEnabled = true;
        }

        // Fills every camera list with the NDI senders on the network and the DeckLink inputs.
        // An RTSP camera is typed in as its rtsp:// URL.
        private async Task RefreshSourcesAsync()
        {
            _ndiSources = await DeviceEnumerator.Shared.NDISourcesAsync();
            _decklinkInputs = await DeviceEnumerator.Shared.DecklinkVideoSourcesAsync();
            _decklinkOutputs = await DeviceEnumerator.Shared.DecklinkVideoSinksAsync();

            var items = _ndiSources.Select(x => NdiPrefix + x.Name)
                .Concat(_decklinkInputs.Select(x => DecklinkPrefix + x.Name))
                .ToList();
            foreach (var box in _sources)
            {
                var text = box.Text;
                box.ItemsSource = items;
                box.Text = text;
            }

            cbDecklinkOutput.ItemsSource = new[] { "(none)" }.Concat(_decklinkOutputs.Select(x => x.Name)).ToList();
            cbDecklinkOutput.SelectedIndex = 0;

            Log($"Found {_ndiSources.Length} NDI source(s), {_decklinkInputs.Length} DeckLink input(s), {_decklinkOutputs.Length} DeckLink output(s).");
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;

            // Kept so that closing the window waits for the start in flight.
            _starting = StartAsync();
            await _starting;

            IsEnabled = true;
        }

        private async Task StartAsync()
        {
            var settings = new LiveVideoCompositorSettings(OutputWidth, OutputHeight, VideoFrameRate.FPS_25)
            {
                AudioEnabled = true,

                // The program audio on the default speakers.
                AudioOutput = new AudioRendererBlock(),

                // A camera that stops sending keeps its last frame for 30 seconds, then turns black.
                InputFrameHoldTimeout = TimeSpan.FromSeconds(30)
            };

            _compositor = new LiveVideoCompositor(settings);
            _compositor.OnError += Compositor_OnError;

            // The program monitor: the composed output.
            await _compositor.Output_AddAsync(new LVCVideoViewOutput("Program", _compositor, ProgramView, autostart: true));

            // The program on SDI.
            if (cbDecklinkOutput.SelectedIndex > 0)
            {
                await AddSdiOutputAsync(_decklinkOutputs[cbDecklinkOutput.SelectedIndex - 1]);
            }

            for (var i = 0; i < _cameras.Length; i++)
            {
                var input = await CreateCameraAsync($"Camera {i + 1}", _sources[i].Text.Trim(), _views[i]);
                if (input == null)
                {
                    continue;
                }

                if (await AddInputAsync(input))
                {
                    _cameras[i] = input;
                    _labels[i].Text = $"{i + 1}  {_sources[i].Text}";
                }
                else
                {
                    Log($"Camera {i + 1} was not added.");
                    input.Dispose();
                }
            }

            if (_cameras.All(x => x == null) || !await _compositor.StartAsync())
            {
                Log("The switcher did not start: add at least one camera that sends video.");
                await StopAsync();
                return;
            }

            Cut(Array.FindIndex(_cameras, x => x != null));
            SetRunning(true);
        }

        private async Task AddSdiOutputAsync(DecklinkVideoSinkInfo device)
        {
            // The audio half of the same sub-device: matched by persistent ID, not by number.
            var audioDevice = (await DeviceEnumerator.Shared.DecklinkAudioSinksAsync()).FirstOrDefault(x => x.PersistentID == device.PersistentID);
            var audio = audioDevice != null ? new DecklinkAudioSinkSettings(audioDevice) : new DecklinkAudioSinkSettings(device.DeviceNumber);

            var sink = new DecklinkVideoAudioSinkBlock(new DecklinkVideoSinkSettings(device, SdiMode), audio);
            var output = new LVCVideoAudioOutput($"SDI {device.Name}", _compositor, sink, autostart: true);
            if (!await _compositor.Output_AddAsync(output))
            {
                Log($"The SDI output {device.Name} was not added.");
                output.Dispose();
            }
        }

        // Turns one slot's text into a compositor input with its own preview: an NDI sender, a DeckLink
        // input or an RTSP URL. Every camera covers the whole frame; the cut decides which one is seen.
        private async Task<LVCInput> CreateCameraAsync(string name, string source, VideoView preview)
        {
            if (source.StartsWith(NdiPrefix, StringComparison.Ordinal))
            {
                var ndi = _ndiSources.FirstOrDefault(x => x.Name == source.Substring(NdiPrefix.Length));
                var settings = ndi != null ? await NDISourceSettings.CreateAsync(new ContextX(), ndi) : null;
                if (settings == null)
                {
                    Log($"{name}: the NDI sender {source} is not available.");
                    return null;
                }

                return CreateInput(name, new NDISourceBlock(settings), settings.GetInfo(), preview);
            }

            if (source.StartsWith(DecklinkPrefix, StringComparison.Ordinal))
            {
                var device = _decklinkInputs.FirstOrDefault(x => x.Name == source.Substring(DecklinkPrefix.Length));
                if (device == null)
                {
                    Log($"{name}: the DeckLink input {source} is not available.");
                    return null;
                }

                return await CreateDecklinkInputAsync(name, device, preview);
            }

            if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == "rtsp")
            {
                var settings = await RTSPSourceSettings.CreateAsync(uri, null, null, audioEnabled: true);
                if (settings == null)
                {
                    Log($"{name}: unable to open {source}.");
                    return null;
                }

                return CreateInput(name, new RTSPSourceBlock(settings), settings.GetInfo(), preview);
            }

            if (source.Length > 0)
            {
                Log($"{name}: pick an NDI or DeckLink source, or type an rtsp:// URL.");
            }

            return null;
        }

        // A network camera's format is read from the stream itself. One with audio becomes a video+audio input.
        private LVCInput CreateInput(string name, MediaBlock source, MediaFileInfo info, VideoView preview)
        {
            if (info == null || info.VideoStreams.Count == 0)
            {
                Log($"{name}: the source sends no video.");
                source.Dispose();
                return null;
            }

            if (info.AudioStreams.Count > 0)
            {
                return new LVCVideoAudioInput(name, _compositor, source, info.GetVideoInfo(), info.GetAudioInfo(), FullFrame, autostart: true)
                {
                    VideoView = preview
                };
            }

            return new LVCVideoInput(name, _compositor, source, info.GetVideoInfo(), FullFrame, autostart: true)
            {
                VideoView = preview
            };
        }

        // A DeckLink input runs in the mode picked above; its embedded audio comes from the same sub-device.
        private async Task<LVCInput> CreateDecklinkInputAsync(string name, DecklinkVideoSourceInfo device, VideoView preview)
        {
            var mode = (DecklinkMode)cbDecklinkInputMode.SelectedItem;
            var video = new DecklinkVideoSourceSettings(device) { Mode = mode };

            var audioDevice = (await DeviceEnumerator.Shared.DecklinkAudioSourcesAsync()).FirstOrDefault(x => x.PersistentID == device.PersistentID);
            var audio = audioDevice != null ? new DecklinkAudioSourceSettings(audioDevice) : new DecklinkAudioSourceSettings(device.DeviceNumber);

            mode.GetVideoInfoFromMode(out var width, out var height, out var frameRate);
            var audioInfo = new AudioInfoX(audio.Format.ToFormat(), audio.SampleRate, (int)audio.Channels);

            return new LVCVideoAudioInput(name, _compositor, new DecklinkVideoAudioSourceBlock(video, audio),
                new VideoFrameInfoX(width, height, frameRate), audioInfo, FullFrame, autostart: true)
            {
                VideoView = preview
            };
        }

        // Input_AddAsync has one overload per input type, so a camera typed as LVCInput is cast to its own type.
        private Task<bool> AddInputAsync(LVCInput input)
        {
            return input is LVCVideoAudioInput videoAudio
                ? _compositor.Input_AddAsync(videoAudio)
                : _compositor.Input_AddAsync((LVCVideoInput)input);
        }

        private void Tile_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Cut(int.Parse((string)((Border)sender).Tag));
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            // Keys 1-4 cut while the switcher runs (the source lists are locked then, so typing never cuts).
            var index = e.Key >= Key.D1 && e.Key <= Key.D4 ? e.Key - Key.D1
                : e.Key >= Key.NumPad1 && e.Key <= Key.NumPad4 ? e.Key - Key.NumPad1
                : -1;
            if (index >= 0)
            {
                Cut(index);
            }
        }

        // The cut: the chosen camera goes fully opaque and the others transparent, and its audio is the only
        // one heard (audio follows video).
        private void Cut(int index)
        {
            if (_compositor == null || index < 0 || _cameras[index] == null)
            {
                return;
            }

            for (var i = 0; i < _cameras.Length; i++)
            {
                var camera = _cameras[i];
                if (camera == null)
                {
                    continue;
                }

                var stream = _compositor.Input_VideoStream_Get(camera);
                if (stream != null)
                {
                    stream.Alpha = i == index ? 1.0 : 0.0;
                    _compositor.Input_VideoStream_Update(stream);
                }

                // false for a camera without audio: nothing to mute.
                _compositor.Input_AudioMute_Set(camera, i != index);

                _tiles[i].BorderBrush = i == index ? Brushes.Red : new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33));
            }

            lbProgram.Text = $"Program: camera {index + 1}";
        }

        // Records the program to MP4 while the switcher runs. Removing the output finalizes the file.
        private async void btRecord_Click(object sender, RoutedEventArgs e)
        {
            btRecord.IsEnabled = false;

            if (_recording == null)
            {
                var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), $"switcher_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
                var mp4 = new MP4OutputBlock(new MP4SinkSettings(file), H264EncoderBlock.GetDefaultSettings(), AACEncoderBlock.GetDefaultSettings());
                var output = new LVCVideoAudioOutput("Recording", _compositor, mp4, autostart: true);
                if (await _compositor.Output_AddAsync(output, start: true))
                {
                    _recording = output;
                    lbRecording.Text = $"REC {file}";
                    btRecord.Content = "Stop recording";
                }
                else
                {
                    Log("The recording did not start.");
                    output.Dispose();
                }
            }
            else
            {
                await StopRecordingAsync();
            }

            btRecord.IsEnabled = _compositor != null;
        }

        private async Task StopRecordingAsync()
        {
            if (_recording == null)
            {
                return;
            }

            await _compositor.Output_RemoveAsync(_recording.ID);
            Log($"Saved {lbRecording.Text.Substring(4)}");
            _recording = null;
            lbRecording.Text = string.Empty;
            btRecord.Content = "Record";
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopAsync();
        }

        private async Task StopAsync()
        {
            // Nothing can be clicked while the switcher stops.
            IsEnabled = false;

            if (_compositor != null)
            {
                await StopRecordingAsync();
                await _compositor.StopAsync();
                _compositor.OnError -= Compositor_OnError;
                await _compositor.DisposeAsync();
                _compositor = null;
            }

            for (var i = 0; i < _cameras.Length; i++)
            {
                _cameras[i] = null;
                _labels[i].Text = $"{i + 1}";
                _tiles[i].BorderBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33));
            }

            lbProgram.Text = "Program";
            SetRunning(false);
            IsEnabled = !_closing;
        }

        private void Compositor_OnError(object sender, ErrorsEventArgs e)
        {
            Log(e.Message);
        }

        private void SetRunning(bool running)
        {
            btStart.IsEnabled = !running;
            btStop.IsEnabled = running;
            btRecord.IsEnabled = running;
            btRefresh.IsEnabled = !running;
            cbDecklinkInputMode.IsEnabled = !running;
            cbDecklinkOutput.IsEnabled = !running;
            foreach (var box in _sources)
            {
                box.IsEnabled = !running;
            }
        }

        private void Log(string message)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
                edLog.ScrollToEnd();
            }));
        }

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_closing)
            {
                return;
            }

            // Stop and dispose everything before the window goes away, then close again.
            e.Cancel = true;
            _closing = true;
            IsEnabled = false;

            // A close during loading or starting waits for it to finish first.
            if (_loading != null)
            {
                await _loading;
            }

            if (_starting != null)
            {
                await _starting;
            }

            await StopAsync();
            VisioForgeX.DestroySDK();

            _ = Dispatcher.BeginInvoke((Action)Close);
        }
    }
}
