using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioProcessing;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Nvidia;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.AudioEffects;
using VisioForge.Core.Types.X.Sources;

namespace MediaBlocks_NVIDIA_StudioVoice_Demo_WPF
{
    /// <summary>
    /// Plays a microphone or a file through NVIDIA Studio Voice: speech enhancement on the GPU, heard on the speakers
    /// and optionally recorded to WAV. Needs Windows x64, an NVIDIA RTX GPU and the NVIDIA AFX SDK with the Studio
    /// Voice features.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        private MediaBlocksPipeline _pipeline;

        private NvidiaStudioVoiceBlock _studioVoice;

        private System.Windows.Threading.DispatcherTimer _timer;

        // Enhanced audio out of the effect, in ms; written on the streaming thread, shown by the timer.
        private double _audioMs;

        private readonly Stopwatch _sinceStart = new Stopwatch();

        // Start to the first enhanced buffer: includes loading the model on the GPU.
        private long _firstBufferMs = -1;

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

                foreach (var device in await DeviceEnumerator.Shared.AudioSourcesAsync())
                {
                    cbMicrophone.Items.Add(device.DisplayName);
                }

                if (cbMicrophone.Items.Count > 0)
                {
                    cbMicrophone.SelectedIndex = 0;
                }

                foreach (NvidiaStudioVoiceMode mode in Enum.GetValues(typeof(NvidiaStudioVoiceMode)))
                {
                    cbMode.Items.Add(mode);
                }

                foreach (NvidiaStudioVoiceMicProfile profile in Enum.GetValues(typeof(NvidiaStudioVoiceMicProfile)))
                {
                    cbProfile.Items.Add(profile);
                }

                cbMode.SelectedItem = NvidiaStudioVoiceMode.LowLatency;
                cbProfile.SelectedItem = NvidiaStudioVoiceMicProfile.Passthrough;
                edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "studio_voice.wav");

                _timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _timer.Tick += Timer_Tick;

                if (!NvidiaStudioVoiceBlock.IsAvailable())
                {
                    AddToLog("The NVIDIA Studio Voice plugin is not available: it needs Windows x64 and the VisioForge.CrossPlatform.Core.Windows.x64 package.");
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

            // Bypass changes on the running effect; everything else applies on Start.
            rbMicrophone.IsEnabled = !running;
            rbFile.IsEnabled = !running;
            cbMicrophone.IsEnabled = !running;
            edFilename.IsEnabled = !running;
            btSelectFile.IsEnabled = !running;
            cbMode.IsEnabled = !running;
            edSdkPath.IsEnabled = !running;
            btCheck.IsEnabled = !running;
            cbRecord.IsEnabled = !running;
            edOutput.IsEnabled = !running;
            UpdateProfileField(running);
        }

        private void UpdateProfileField(bool running)
        {
            // Mic profiles exist only for the low-latency model.
            var lowLatency = cbMode.SelectedItem is NvidiaStudioVoiceMode.LowLatency;
            cbProfile.IsEnabled = lowLatency && !running;
            if (!lowLatency)
            {
                cbProfile.SelectedItem = NvidiaStudioVoiceMicProfile.Passthrough;
            }
        }

        private void AddToLog(string text)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText(text + Environment.NewLine);
                edLog.ScrollToEnd();
            }));
        }

        private NvidiaStudioVoiceSettings CreateSettings()
        {
            return new NvidiaStudioVoiceSettings((NvidiaStudioVoiceMode)cbMode.SelectedItem, (NvidiaStudioVoiceMicProfile)cbProfile.SelectedItem)
            {
                Bypass = cbBypass.IsChecked == true,
                SdkPath = string.IsNullOrWhiteSpace(edSdkPath.Text) ? null : edSdkPath.Text.Trim(),
            };
        }

        private void btCheck_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var availability = NvidiaStudioVoiceBlock.CheckAvailability(CreateSettings());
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

        private void Grabber_OnAudioFrameBuffer(object sender, AudioFrameBufferEventArgs e)
        {
            if (_firstBufferMs < 0)
            {
                _firstBufferMs = _sinceStart.ElapsedMilliseconds;
                AddToLog($"First enhanced audio after {_firstBufferMs} ms (includes loading the model).");
            }

            // The grabber leaves Duration unset: count the samples instead.
            var info = e.Frame.Info;
            _audioMs += e.Frame.DataSize * 8000.0 / (info.BPS * info.Channels * info.SampleRate);
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            lbStatus.Text = _firstBufferMs >= 0
                ? $"{TimeSpan.FromMilliseconds(_audioMs):mm\\:ss\\.f} processed in {_sinceStart.Elapsed:mm\\:ss\\.f}, model loaded in {_firstBufferMs} ms"
                : "Loading the model...";
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            NvidiaStudioVoiceSettings settings;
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

            MediaBlockPad sourcePad;
            if (rbMicrophone.IsChecked == true)
            {
                var device = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(d => d.DisplayName == cbMicrophone.Text);
                if (device == null)
                {
                    MessageBox.Show(this, "Select a microphone.");
                    await StopEngineAsync();
                    return;
                }

                sourcePad = new SystemAudioSourceBlock(device.CreateSourceSettings(device.GetDefaultFormat())).Output;
            }
            else
            {
                if (!File.Exists(edFilename.Text))
                {
                    MessageBox.Show(this, "Select a file.");
                    await StopEngineAsync();
                    return;
                }

                var file = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text), renderVideo: false));
                if (file.AudioOutput == null)
                {
                    AddToLog("The file has no audio stream.");
                    await StopEngineAsync();
                    return;
                }

                sourcePad = file.AudioOutput;
            }

            // Any rate and channel count goes in: the block downmixes to mono and resamples to the model's rate.
            _studioVoice = new NvidiaStudioVoiceBlock(settings);

            // Measures the enhanced audio and the model load time.
            var grabber = new AudioSampleGrabberBlock(AudioFormatX.F32LE);
            grabber.OnAudioFrameBuffer += Grabber_OnAudioFrameBuffer;

            var speakers = new AudioRendererBlock();

            _pipeline.Connect(sourcePad, _studioVoice.Input);
            _pipeline.Connect(_studioVoice.Output, grabber.Input);

            if (cbRecord.IsChecked == true)
            {
                var tee = new TeeBlock(2, MediaBlockPadMediaType.Audio);
                var wav = new WAVSinkBlock(edOutput.Text);

                _pipeline.Connect(grabber.Output, tee.Input);
                _pipeline.Connect(tee.Outputs[0], speakers.Input);
                _pipeline.Connect(tee.Outputs[1], wav.Input);
            }
            else
            {
                _pipeline.Connect(grabber.Output, speakers.Input);
            }

            _audioMs = 0;
            _firstBufferMs = -1;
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

        private void cbBypass_Changed(object sender, RoutedEventArgs e)
        {
            // Bypass is the one setting that changes on the running effect: the original audio, in the same timing.
            if (_studioVoice != null)
            {
                _studioVoice.Settings.Bypass = cbBypass.IsChecked == true;
                _studioVoice.ApplySettings();
            }
        }

        private void cbMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateProfileField(btStop.IsEnabled);
        }

        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Media files|*.wav;*.mp3;*.m4a;*.aac;*.flac;*.ogg;*.mp4;*.mkv;*.mov;*.webm|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                edFilename.Text = dlg.FileName;
                rbFile.IsChecked = true;
            }
        }

        private async Task StopEngineAsync()
        {
            _timer?.Stop();

            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                await _pipeline.StopAsync(true);
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }

            _studioVoice = null;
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
