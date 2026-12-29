using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

using VisioForge.Core;
using VisioForge.Core.AI.Whisper.Subtitles;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AI;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AI;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.Special;

using Whisper.net.Ggml;

namespace Live_Subtitles_Demo
{
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        // Models are cached under %USERPROFILE%/VisioForge/models. Weights are NOT shipped with the SDK.
        private static readonly string ModelsCacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "VisioForge", "models");

        // Silero VAD v5 ONNX model (MIT), hosted on the samples GitHub release alongside the other models.
        private const string SileroVadUrl =
            "https://github.com/visioforge/.Net-SDK-s-samples/releases/download/onnx-models-v1/silero_vad.onnx";

        private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };

        private sealed class WhisperPreset
        {
            public string Name;
            public string Tag;
            public GgmlType Ggml;
            public string FileName;
            public bool IsCustom;
        }

        private List<WhisperPreset> _presets;

        // ---- pipeline fields ----
        private MediaBlocksPipeline _pipeline;
        private VideoRendererBlock _videoRenderer;
        private OverlayManagerBlock _overlay;
        private MediaBlock _videoSource;
        private MediaBlock _audioSource;
        private SpeechToTextBlock _sttBlock;
        private SubtitleRenderer _subtitleRenderer;
        private NullRendererBlock _nullAudio;
        private TeeBlock _audioTee;
        private AudioRendererBlock _audioRenderer;

        private VideoCaptureDeviceInfo[] _videoDevices;
        private AudioCaptureDeviceInfo[] _audioDevices;
        private CancellationTokenSource _whisperDlCts;
        private CancellationTokenSource _vadDlCts;
        private bool _isClosing;
        private bool _running;
        private bool _sdkReady;

        // Serializes Start/Stop (0 = free, 1 = in flight) so a stale OnStop can't tear down a new session.
        private int _busy;

        public MainWindow()
        {
            InitializeComponent();
        }

        private List<WhisperPreset> BuildPresets()
        {
            Directory.CreateDirectory(ModelsCacheDir);
            return new List<WhisperPreset>
            {
                new WhisperPreset { Name = "Tiny (fastest)", Tag = "tiny", Ggml = GgmlType.Tiny, FileName = "ggml-tiny.bin" },
                new WhisperPreset { Name = "Base (real-time default)", Tag = "base", Ggml = GgmlType.Base, FileName = "ggml-base.bin" },
                new WhisperPreset { Name = "Small (more accurate)", Tag = "small", Ggml = GgmlType.Small, FileName = "ggml-small.bin" },
                new WhisperPreset { Name = "Custom model...", Tag = "custom", IsCustom = true },
            };
        }

        private WhisperPreset SelectedPreset()
        {
            var tag = ((cbModel.SelectedItem as ComboBoxItem)?.Tag as string) ?? "base";
            return _presets.FirstOrDefault(p => p.Tag == tag) ?? _presets[1];
        }

        private void Log(string message) => Dispatcher.Invoke(() => mmLog.Text += message + Environment.NewLine);

        // ---- lifecycle ----
        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                IsEnabled = false;
                try { await VisioForgeX.InitSDKAsync(); }
                finally { IsEnabled = true; }
                if (_closeAfterInit) return;

                // Pipeline is created fresh per Start and disposed on Stop, not built here.
                _sdkReady = true;
                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                _videoDevices = await SystemVideoSourceBlock.GetDevicesAsync() ?? Array.Empty<VideoCaptureDeviceInfo>();
                foreach (var d in _videoDevices) cbVideoInput.Items.Add(d.DisplayName);
                if (cbVideoInput.Items.Count > 0) cbVideoInput.SelectedIndex = 0;

                _audioDevices = await SystemAudioSourceBlock.GetDevicesAsync() ?? Array.Empty<AudioCaptureDeviceInfo>();
                foreach (var d in _audioDevices) cbAudioInput.Items.Add(d.DisplayName);
                if (cbAudioInput.Items.Count > 0) cbAudioInput.SelectedIndex = 0;

                _presets = BuildPresets();
                foreach (var p in _presets) cbModel.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p.Tag });
                cbModel.SelectedIndex = 1; // Base

                // Pre-fill cached paths if present.
                var cachedVad = Path.Combine(ModelsCacheDir, "silero_vad.onnx");
                if (File.Exists(cachedVad)) edVadFile.Text = cachedVad;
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

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            if (_isClosing) return;
            e.Cancel = true; _isClosing = true; IsEnabled = false;
            try
            {
                _whisperDlCts?.Cancel();
                _vadDlCts?.Cancel();
                await TeardownPipelineAsync();
                VideoView1.CallRefresh();
                VisioForgeX.DestroySDK();
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
            try { _ = Dispatcher.BeginInvoke(new Action(() => Close())); }
            catch (Exception ex) { Debug.WriteLine(ex); _isClosing = false; IsEnabled = true; }
        }

        // ---- source UI ----
        private void rbSource_Checked(object sender, RoutedEventArgs e)
        {
            if (pnlWebcam == null) return;
            pnlWebcam.Visibility = rbWebcam.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            pnlFile.Visibility = rbFile.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void btSelectVideoFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Media files|*.mp4;*.m4a;*.mkv;*.avi;*.mov;*.webm;*.ts;*.wav;*.mp3|All files|*.*" };
            if (dlg.ShowDialog() == true) edVideoFile.Text = dlg.FileName;
        }

        private void btSelectModel_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Whisper GGML models|*.bin|All files|*.*" };
            if (dlg.ShowDialog() == true) edModelFile.Text = dlg.FileName;
        }

        private void btSelectVad_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "ONNX models|*.onnx|All files|*.*" };
            if (dlg.ShowDialog() == true) edVadFile.Text = dlg.FileName;
        }

        private void btSelectSrt_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "SubRip subtitles|*.srt", FileName = "subtitles.srt" };
            if (dlg.ShowDialog() == true) edSrtFile.Text = dlg.FileName;
        }

        private void cbModel_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsInitialized || _presets == null) return;
            var p = SelectedPreset();
            if (p.IsCustom)
            {
                btDownloadModel.IsEnabled = false;
                return;
            }

            btDownloadModel.IsEnabled = true;
            var cached = Path.Combine(ModelsCacheDir, p.FileName);
            if (File.Exists(cached)) edModelFile.Text = cached;
        }

        private void cbVideoInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (cbVideoInput.SelectedIndex < 0 || e?.AddedItems.Count == 0) return;
                var device = _videoDevices?.FirstOrDefault(x => x.DisplayName == (string)e.AddedItems[0]);
                if (device == null) return;
                cbVideoFormat.Items.Clear();
                foreach (var f in device.VideoFormats) cbVideoFormat.Items.Add(f.Name);
                if (cbVideoFormat.Items.Count > 0) cbVideoFormat.SelectedIndex = 0;
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }

        private void cbVideoFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                cbVideoFrameRate.Items.Clear();
                if (cbVideoInput.SelectedIndex < 0 || e?.AddedItems.Count == 0) return;
                var device = _videoDevices?.FirstOrDefault(x => x.DisplayName == cbVideoInput.SelectedValue?.ToString());
                var fmt = device?.VideoFormats.FirstOrDefault(x => x.Name == (string)e.AddedItems[0]);
                if (fmt == null) return;
                foreach (var r in fmt.GetFrameRateRangeAsStringList()) cbVideoFrameRate.Items.Add(r);
                if (cbVideoFrameRate.Items.Count > 0) cbVideoFrameRate.SelectedIndex = 0;
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }

        // ---- downloads ----
        private async void btDownloadModel_Click(object sender, RoutedEventArgs e)
        {
            var preset = SelectedPreset();
            if (preset.IsCustom) return;

            Directory.CreateDirectory(ModelsCacheDir);
            var destPath = Path.Combine(ModelsCacheDir, preset.FileName);
            var tempPath = destPath + ".part";

            _whisperDlCts?.Cancel();
            _whisperDlCts?.Dispose();
            _whisperDlCts = new CancellationTokenSource();
            var token = _whisperDlCts.Token;

            btDownloadModel.IsEnabled = false;
            btDownloadModel.Content = "...";
            Log($"Downloading Whisper {preset.Name}...");

            try
            {
                // Download + disk copy off the UI thread so the large model fetch can't freeze the window.
                await System.Threading.Tasks.Task.Run(async () =>
                {
                    using (var modelStream = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(preset.Ggml, cancellationToken: token))
                    using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                    {
                        await modelStream.CopyToAsync(fileStream, token);
                    }

                    File.Move(tempPath, destPath, overwrite: true);
                });

                edModelFile.Text = destPath;
                Log($"Saved Whisper model ({new FileInfo(destPath).Length / 1024 / 1024} MB).");
            }
            catch (OperationCanceledException) { TryDeleteTemp(tempPath); Log("Whisper download canceled."); }
            catch (Exception ex) { TryDeleteTemp(tempPath); Log("Whisper download failed: " + ex.Message); }
            finally { btDownloadModel.IsEnabled = true; btDownloadModel.Content = "Download"; }
        }

        private async void btDownloadVad_Click(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(ModelsCacheDir);
            var destPath = Path.Combine(ModelsCacheDir, "silero_vad.onnx");
            var tempPath = destPath + ".part";

            _vadDlCts?.Cancel();
            _vadDlCts?.Dispose();
            _vadDlCts = new CancellationTokenSource();
            var token = _vadDlCts.Token;

            btDownloadVad.IsEnabled = false;
            btDownloadVad.Content = "...";
            Log("Downloading Silero VAD model...");

            try
            {
                // Run the network + disk copy off the UI thread so the download can't freeze the window.
                await System.Threading.Tasks.Task.Run(async () =>
                {
                    using (var response = await _http.GetAsync(SileroVadUrl, HttpCompletionOption.ResponseHeadersRead, token))
                    {
                        response.EnsureSuccessStatusCode();
                        var total = response.Content.Headers.ContentLength ?? -1L;

                        using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                        {
                            await response.Content.CopyToAsync(fileStream, token);
                            await fileStream.FlushAsync(token);

                            // Reject a truncated download so a partial .onnx is never promoted to the cache.
                            if (total > 0 && fileStream.Length != total)
                            {
                                throw new IOException($"Incomplete download: received {fileStream.Length} of {total} bytes.");
                            }
                        }
                    }

                    File.Move(tempPath, destPath, overwrite: true);
                });

                edVadFile.Text = destPath;
                Log($"Saved Silero VAD model ({new FileInfo(destPath).Length / 1024} KB).");
            }
            catch (OperationCanceledException) { TryDeleteTemp(tempPath); Log("Silero download canceled."); }
            catch (Exception ex) { TryDeleteTemp(tempPath); Log("Silero download failed: " + ex.Message); }
            finally { btDownloadVad.IsEnabled = true; btDownloadVad.Content = "Download"; }
        }

        private static void TryDeleteTemp(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }

        // ---- options ----
        private SpeechToTextTask SelectedTask()
            => ((cbTask.SelectedItem as ComboBoxItem)?.Tag as string) == "translate" ? SpeechToTextTask.Translate : SpeechToTextTask.Transcribe;

        private OnnxExecutionProvider SelectedProvider()
        {
            var tag = ((cbProvider.SelectedItem as ComboBoxItem)?.Tag as string) ?? "auto";
            switch (tag)
            {
                case "cpu": return OnnxExecutionProvider.CPU;
                case "cuda": return OnnxExecutionProvider.CUDA;
                case "auto":
                default: return OnnxExecutionProvider.Auto;
            }
        }

        // ---- source builders ----
        private async System.Threading.Tasks.Task<bool> BuildSourcesAsync()
        {
            if (rbFile.IsChecked == true)
            {
                if (string.IsNullOrWhiteSpace(edVideoFile.Text) || !File.Exists(edVideoFile.Text))
                {
                    MessageBox.Show(this, "Select a media file."); return false;
                }

                var src = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(edVideoFile.Text, renderVideo: true, renderAudio: true));
                _videoSource = src;
                _audioSource = src; // same block exposes both VideoOutput and AudioOutput
                return true;
            }

            // Webcam + microphone.
            if (cbVideoInput.SelectedIndex < 0) { MessageBox.Show(this, "Select a video input device."); return false; }
            var device = _videoDevices?.FirstOrDefault(x => x.DisplayName == cbVideoInput.Text);
            var fmt = device?.VideoFormats.FirstOrDefault(x => x.Name == cbVideoFormat.Text);
            if (device == null || fmt == null) { MessageBox.Show(this, "Unable to configure the video device."); return false; }

            var vs = new VideoCaptureDeviceSourceSettings(device) { Format = fmt.ToFormat() };
            if (!string.IsNullOrEmpty(cbVideoFrameRate.Text))
                vs.Format.FrameRate = new VideoFrameRate(Convert.ToDouble(cbVideoFrameRate.Text, CultureInfo.InvariantCulture));
            _videoSource = new SystemVideoSourceBlock(vs);

            if (cbAudioInput.SelectedIndex < 0) { MessageBox.Show(this, "Select a microphone."); return false; }
            var audioDevice = _audioDevices?.FirstOrDefault(x => x.DisplayName == cbAudioInput.Text);
            if (audioDevice == null) { MessageBox.Show(this, "Unable to configure the microphone."); return false; }
            _audioSource = new SystemAudioSourceBlock(audioDevice.CreateSourceSettings());
            return true;
        }

        private MediaBlockPad VideoOutputPad()
            => _videoSource is UniversalSourceBlock u ? u.VideoOutput : _videoSource.Output;

        private MediaBlockPad AudioOutputPad()
            => _audioSource is UniversalSourceBlock u ? u.AudioOutput : _audioSource.Output;

        // ---- start / stop ----
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            // Serialize Start/Stop; a stale OnStop checks this flag and skips while one is in flight.
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;

            try
            {
                btStart.IsEnabled = false;
                if (!_sdkReady) { MessageBox.Show(this, "SDK failed to initialize."); btStart.IsEnabled = true; return; }

                mmLog.Clear();
                lbTranscript.Items.Clear();

                // Tear down any leftover pipeline/blocks from a previous run before building fresh ones.
                await TeardownPipelineAsync();

                if (string.IsNullOrWhiteSpace(edModelFile.Text) || !File.Exists(edModelFile.Text))
                {
                    MessageBox.Show(this, "Select or download a Whisper model."); btStart.IsEnabled = true; return;
                }

                var enableVad = cbEnableVad.IsChecked == true;
                if (enableVad && (string.IsNullOrWhiteSpace(edVadFile.Text) || !File.Exists(edVadFile.Text)))
                {
                    MessageBox.Show(this, "Select or download the Silero VAD model, or uncheck Enable VAD."); btStart.IsEnabled = true; return;
                }

                if (cbWriteSrt.IsChecked == true && string.IsNullOrWhiteSpace(edSrtFile.Text))
                {
                    MessageBox.Show(this, "Choose an .srt output path or uncheck 'Write .srt'."); btStart.IsEnabled = true; return;
                }

                if (!await BuildSourcesAsync()) { btStart.IsEnabled = true; return; }

                // Fresh pipeline per Start; fully disposed on Stop / OnStop / close.
                _pipeline = new MediaBlocksPipeline();
                _pipeline.OnError += Pipeline_OnError;
                _pipeline.OnStop += Pipeline_OnStop;

                var provider = SelectedProvider();
                var settings = new SpeechToTextSettings(edModelFile.Text)
                {
                    Language = string.IsNullOrWhiteSpace(edLanguage.Text) ? "auto" : edLanguage.Text.Trim(),
                    Task = SelectedTask(),
                    Provider = provider,
                    EnableVad = enableVad,
                };
                settings.Vad.ModelPath = edVadFile.Text;
                settings.Vad.Provider = provider == OnnxExecutionProvider.CUDA ? OnnxExecutionProvider.CUDA : OnnxExecutionProvider.CPU;

                if (cbWriteSrt.IsChecked == true && !string.IsNullOrWhiteSpace(edSrtFile.Text))
                {
                    settings.OutputSrtPath = edSrtFile.Text;
                }

                var audioPad = AudioOutputPad();
                if (audioPad == null) { MessageBox.Show(this, "The selected source has no audio track to transcribe."); await TeardownPipelineAsync(); btStart.IsEnabled = true; return; }

                var videoPad = VideoOutputPad();

                _sttBlock = new SpeechToTextBlock(settings);
                _sttBlock.OnSpeechRecognized += SttBlock_OnSpeechRecognized;

                // Real-time playback is a file notion: a camera and microphone already pace the pipeline, and
                // playing the microphone back through the speakers would only produce feedback.
                var realTime = cbRealTime.IsChecked == true && rbFile.IsChecked == true;

                // In real-time mode every sink is on the clock, the transcriber's included: a pipeline position
                // query answers with the furthest-advanced sink, so one unsynced sink would report the
                // transcriber's front instead of the playback position. Fast mode wants exactly that race.
                _nullAudio = new NullRendererBlock(MediaBlockPadMediaType.Audio) { IsSync = realTime };

                bool audioWired;
                if (realTime)
                {
                    // A 10-second buffer on the transcriber's leg absorbs a Whisper inference burst so it does not stall
                    // the renderer. The queue must NOT be leaky: segment times come from a sample counter, not from buffer
                    // timestamps, so a dropped buffer would shift every later caption and SRT line earlier.
                    // ponytail: a machine that cannot keep up with real time stutters the playback instead - visible,
                    // rather than a transcript that silently drifts out of step.
                    var queueSettings = new TeeQueueSettings
                    {
                        MaxSizeBuffers = 0,
                        MaxSizeBytes = 0,
                        MaxSizeTime = (ulong)TimeSpan.FromSeconds(10).TotalMilliseconds * 1000000,
                        Leaky = TeeQueueLeaky.No,
                    };

                    // Audio -> tee: output 0 plays through the speakers, output 1 feeds the transcriber.
                    _audioTee = new TeeBlock(2, MediaBlockPadMediaType.Audio, queueSettings);
                    _audioRenderer = new AudioRendererBlock();
                    audioWired =
                        _pipeline.Connect(audioPad, _audioTee.Input) &&
                        _pipeline.Connect(_audioTee.Outputs[0], _audioRenderer.Input) &&
                        _pipeline.Connect(_audioTee.Outputs[1], _sttBlock.Input) &&
                        _pipeline.Connect(_sttBlock.Output, _nullAudio.Input);
                }
                else
                {
                    // Audio -> speech-to-text -> unsynced null sink so the pipeline runs as fast as the transcriber allows.
                    audioWired =
                        _pipeline.Connect(audioPad, _sttBlock.Input) &&
                        _pipeline.Connect(_sttBlock.Output, _nullAudio.Input);
                }

                if (!audioWired)
                {
                    MessageBox.Show(this, "Failed to wire the audio branch."); await TeardownPipelineAsync(); btStart.IsEnabled = true; return;
                }

                // Video branch (only when the source has video): source -> overlay -> renderer.
                // Real-time mode paces the renderer at 1x; fast mode renders as quickly as frames arrive.
                if (videoPad != null)
                {
                    _overlay = new OverlayManagerBlock();
                    _subtitleRenderer = new SubtitleRenderer(_overlay, new SubtitleStyle { X = 40, Y = 380, FontSize = 30 });
                    _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1) { IsSync = realTime };
                    if (!_pipeline.Connect(videoPad, _overlay.Input) || !_pipeline.Connect(_overlay.Output, _videoRenderer.Input))
                    {
                        MessageBox.Show(this, "Failed to wire the video branch."); await TeardownPipelineAsync(); btStart.IsEnabled = true; return;
                    }
                }
                else
                {
                    Log("Source has no video; transcribing audio only (subtitles overlay disabled).");
                }

                // Mark running before StartAsync: a short file can EOS the moment it reaches PLAYING.
                _running = true;
                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    _running = false;
                    Log("Failed to start the pipeline.");
                    await TeardownPipelineAsync();
                    btStart.IsEnabled = true; btStop.IsEnabled = false;
                    return;
                }

                Log(realTime
                    ? "Mode: real-time playback (1x, audible audio)."
                    : rbFile.IsChecked == true
                        ? "Mode: maximum-speed transcription (no playback)."
                        : "Mode: live capture — the devices already pace the pipeline.");
                Log($"Started. VAD provider: {_sttBlock.ActiveProvider}. Whisper runtime auto-selected.");
                btStop.IsEnabled = true;
            }
            catch (Exception ex)
            {
                _running = false;
                await TeardownPipelineAsync(); btStart.IsEnabled = true; btStop.IsEnabled = false;
                Log(ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        }

        private void SttBlock_OnSpeechRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            // Raised on the GStreamer streaming thread. The caption timeline is thread-safe, so feed it here —
            // a dispatch dropped after Stop would otherwise lose the caption.
            _subtitleRenderer?.OnSpeechRecognized(sender, e);

            // The transcript ListBox does need the UI thread.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                // A queued callback can arrive after Stop; drop it so it doesn't append to a cleared transcript.
                if (_isClosing || !_running) return;
                foreach (var seg in e.Segments)
                {
                    if (!string.IsNullOrWhiteSpace(seg?.Text))
                    {
                        lbTranscript.Items.Add($"[{seg.StartTime:hh\\:mm\\:ss}] {seg.Text.Trim()}");
                    }
                }

                if (lbTranscript.Items.Count > 0)
                {
                    lbTranscript.ScrollIntoView(lbTranscript.Items[lbTranscript.Items.Count - 1]);
                }
            }));
        }

        private void Pipeline_OnError(object sender, ErrorsEventArgs e) => Log(e.Message);

        /// <summary>
        /// Raised once the pipeline has fully stopped — including a natural end-of-stream, where the bus EOS
        /// drives the same teardown as an explicit Stop. Drops the demo-owned blocks and resets the buttons so the
        /// next Start works, mirroring the player demos.
        /// </summary>
        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            // Ignore a stale Stop from a previous session: a Start/Stop in flight or a non-Free pipeline.
            if (Volatile.Read(ref _busy) != 0) return;
            var pipeline = _pipeline;
            if (pipeline != null && pipeline.State != PlaybackState.Free) return;

            Log("Pipeline OnStop fired (EOS or explicit stop).");
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                if (_isClosing) return;
                if (Volatile.Read(ref _busy) != 0) return;

                try { await TeardownPipelineAsync(); }
                catch (Exception ex) { Debug.WriteLine(ex); Log("Cleanup error: " + ex.Message); }
                btStart.IsEnabled = true;
                btStop.IsEnabled = false;
            }));
        }

        /// <summary>Stops, unsubscribes, disposes the pipeline and the demo-owned blocks, leaving everything null.</summary>
        private async System.Threading.Tasks.Task TeardownPipelineAsync()
        {
            _running = false;

            if (_sttBlock != null) { _sttBlock.OnSpeechRecognized -= SttBlock_OnSpeechRecognized; }

            if (_pipeline != null)
            {
                try { await _pipeline.StopAsync(); } catch (Exception ex) { Debug.WriteLine(ex); }
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                // DisposeAsync disposes every connected block; do NOT ClearBlocks first.
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }

            CleanupBlocks();
        }

        private void CleanupBlocks()
        {
            _running = false;
            if (_sttBlock != null) { _sttBlock.OnSpeechRecognized -= SttBlock_OnSpeechRecognized; _sttBlock.Dispose(); _sttBlock = null; }
            _subtitleRenderer?.Dispose(); _subtitleRenderer = null;
            _overlay?.Dispose(); _overlay = null;
            _nullAudio?.Dispose(); _nullAudio = null;
            _audioRenderer?.Dispose(); _audioRenderer = null;
            _audioTee?.Dispose(); _audioTee = null;
            _videoRenderer?.Dispose(); _videoRenderer = null;

            // For a file source the same block is both video and audio; dispose once.
            if (ReferenceEquals(_videoSource, _audioSource))
            {
                _videoSource?.Dispose();
            }
            else
            {
                _videoSource?.Dispose();
                _audioSource?.Dispose();
            }

            _videoSource = null;
            _audioSource = null;
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
            try
            {
                btStop.IsEnabled = false;
                await TeardownPipelineAsync();
                VideoView1.CallRefresh();
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
            finally { btStart.IsEnabled = true; Interlocked.Exchange(ref _busy, 0); }
        }
    }
}
