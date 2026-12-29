using VisioForge.Core.UI;

namespace Audio_Capture_Demo_MB
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Input;
    using VisioForge.Core.Helpers;
    using VisioForge.Core.Types.Events;
    using VisioForge.Core.Types.X.Output;
    using VisioForge.Core.VideoCaptureX;
    using VisioForge.Core.Types.X.Sources;
    using VisioForge.Core.UI.WPF.Dialogs.OutputFormats;
    using VisioForge.Core;
    using VisioForge.Core.MediaBlocks;
    using VisioForge.Core.MediaBlocks.Sources;
    using VisioForge.Core.MediaBlocks.AudioRendering;
    using VisioForge.Core.MediaBlocks.Special;
    using VisioForge.Core.MediaBlocks.Sinks;
    using VisioForge.Core.Types.X.AudioEncoders;
    using System.Threading.Tasks;

    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        /// <summary>
        /// The save file dialog.
        /// </summary>
        private readonly Microsoft.Win32.SaveFileDialog saveFileDialog1 = new Microsoft.Win32.SaveFileDialog();

        /// <summary>
        /// The recording timer.
        /// </summary>
        private System.Timers.Timer tmRecording = new System.Timers.Timer(1000);

        /// <summary>
        /// The disposed value.
        /// </summary>
        private bool disposedValue;

        /// <summary>
        /// The pipeline.
        /// </summary>
        private MediaBlocksPipeline _pipeline;

        /// <summary>
        /// The audio source.
        /// </summary>
        private SystemAudioSourceBlock _audioSource;

        /// <summary>
        /// The audio renderer.
        /// </summary>
        private AudioRendererBlock _audioRenderer;

        /// <summary>
        /// The tee.
        /// </summary>
        private TeeBlock _tee;

        /// <summary>
        /// The MP3 output.
        /// </summary>
        private MP3OutputBlock _mp3Output;

        /// <summary>
        /// Initializes a new instance of the <see cref="MainWindow"/> class.
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Create pipeline.
        /// </summary>
        private void CreatePipeline()
        {
            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;
        }

        /// <summary>
        /// Destroy pipeline async.
        /// </summary>
        private async Task DestroyPipelineAsync()
        {
            if ( _pipeline == null )
            {
                return;
            }

            await _pipeline.DisposeAsync();
            _pipeline = null;
        }

        /// <summary>
        /// Form 1 load.
        /// </summary>
        private async void Form1_Load(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                // We have to initialize the engine on start
                Title += "[FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                tmRecording.Elapsed += (senderx, args) => { UpdateRecordingTime(); };

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";
                cbMode.SelectedIndex = 0;

                // enumerate audio sources
                var audioSources = await DeviceEnumerator.Shared.AudioSourcesAsync();

                foreach (var source in audioSources)
                {
                    cbAudioInputDevice.Items.Add(source.DisplayName);

                    if (cbAudioInputDevice.Items.Count == 1)
                    {
                        cbAudioInputDevice.SelectedIndex = 0;
                    }
                }

                // enumerate audio sinks
                var audioSinks = await DeviceEnumerator.Shared.AudioOutputsAsync();
                foreach (var sink in audioSinks)
                {
                    cbAudioOutputDevice.Items.Add(sink.DisplayName);

                    if (cbAudioOutputDevice.Items.Count == 1)
                    {
                        cbAudioOutputDevice.SelectedIndex = 0;
                    }

                    if (sink.API == AudioOutputDeviceAPI.WASAPI2)
                    {
                        cbAudioLoopbackDevice.Items.Add(sink.Name);

                        if (cbAudioLoopbackDevice.Items.Count == 1)
                        {
                            cbAudioLoopbackDevice.SelectedIndex = 0;
                        }
                    }
                }

                edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp3");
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

        /// <summary>
        /// Cb audio input device selected index changed.
        /// </summary>
        private async void cbAudioInputDevice_SelectedIndexChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (cbAudioInputDevice.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
                {
                    cbAudioInputFormat.Items.Clear();

                    var deviceItem = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(device => device.DisplayName == e.AddedItems[0].ToString());
                    if (deviceItem == null)
                    {
                        return;
                    }

                    foreach (var format in deviceItem.Formats)
                    {
                        cbAudioInputFormat.Items.Add(format.Name);
                    }

                    if (cbAudioInputFormat.Items.Count > 0)
                    {
                        cbAudioInputFormat.SelectedIndex = 0;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the tb audio volume scroll event.
        /// </summary>
        private void tbAudioVolume_Scroll(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_audioRenderer == null)
            {
                return;
            }

            _audioRenderer.Volume = tbAudioVolume.Value / 100.0;
        }

        /// <summary>
        /// Handles the bt select output click event.
        /// </summary>
        private void btSelectOutput_Click(object sender, RoutedEventArgs e)
        {
            if (saveFileDialog1.ShowDialog() == true)
            {
                edOutput.Text = saveFileDialog1.FileName;
            }
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                mmLog.Clear();

                // audio output
                var audioOutputDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync()).FirstOrDefault(device => device.DisplayName == cbAudioOutputDevice.Text);
                if (audioOutputDevice == null && cbMode.SelectedIndex == 0)
                {
                    MessageBox.Show(this, "No audio output device found.");
                    return;
                }

                CreatePipeline();

                _pipeline.Debug_Mode = cbDebugMode.IsChecked == true;
                _pipeline.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

                // No audio output device: record the sound without playing it.
                _audioRenderer = audioOutputDevice != null ? new AudioRendererBlock(audioOutputDevice) { IsSync = false } : null;

                // audio input
                if (rbSystemAudio.IsChecked == true)
                {
                    var deviceItem = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(device => device.DisplayName == cbAudioInputDevice.Text);
                    if (deviceItem == null)
                    {
                        return;
                    }

                    AudioCaptureDeviceFormat format = null;
                    var formats = deviceItem.Formats.Where(fmt => fmt.Name == cbAudioInputFormat.Text).ToList();
                    if (formats.Count > 0)
                    {
                        format = formats[0].ToFormat();
                    }

                    var audioSource = deviceItem.CreateSourceSettings(format);
                    _audioSource = new SystemAudioSourceBlock(audioSource);
                }
                else
                {
                    var deviceItem = (await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.WASAPI2)).FirstOrDefault(device => device.Name == cbAudioLoopbackDevice.Text);
                    if (deviceItem == null)
                    {
                        return;
                    }

                    var audioSource = new LoopbackAudioCaptureDeviceSourceSettings(deviceItem);
                    _audioSource = new SystemAudioSourceBlock(audioSource);
                }

                if (cbMode.SelectedIndex == 0)
                {
                    _pipeline.Connect(_audioSource.Output, _audioRenderer.Input);
                }
                else
                {
                    _tee = new TeeBlock(2, MediaBlockPadMediaType.Audio);
                    _mp3Output = new MP3OutputBlock(edOutput.Text, new MP3EncoderSettings());

                    _pipeline.Connect(_audioSource.Output, _tee.Input);
                    if (_audioRenderer != null)
                    {
                        _pipeline.Connect(_tee.Outputs[0], _audioRenderer.Input);
                    }

                    _pipeline.Connect(_tee.Outputs[1], _mp3Output.Input);
                }

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    Log("Failed to start the pipeline.");
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    await DestroyPipelineAsync();
                    return;
                }

                tmRecording.Start();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                tmRecording.Stop();

                await _pipeline.StopAsync();

                await DestroyPipelineAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Update recording time.
        /// </summary>
        private void UpdateRecordingTime()
        {
            var ts = _pipeline.Position_Get();

            if (Math.Abs(ts.TotalMilliseconds) < 0.01)
            {
                return;
            }

            Dispatcher.BeginInvoke((Action)(() =>
            {
                lbTimestamp.Text = "Recording time: " + ts.ToString(@"hh\:mm\:ss");
            }));
        }

        /// <summary>
        /// Ll video tutorials mouse down.
        /// </summary>
        private void llVideoTutorials_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var startInfo = new ProcessStartInfo("explorer.exe", HelpLinks.VideoTutorials);
            Process.Start(startInfo);
        }

        /// <summary>
        /// Log.
        /// </summary>
        private void Log(string txt)
        {
            Dispatcher.Invoke((Action)(() => { mmLog.Text = mmLog.Text + txt + Environment.NewLine; }));
        }

        /// <summary>
        /// Pipeline on error.
        /// </summary>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Log(e.Message);
        }

        /// <summary>
        /// Handles the pipeline on stop event.
        /// </summary>
        private void Pipeline_OnStop(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                lbTimestamp.Text = "Recording time: 00:00:00";
            }));
        }

        /// <summary>
        /// Window closing.
        /// </summary>
        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            if (_readyToClose)
            {
                return; // our own Close() after the teardown: let it through
            }

            if (_closing)
            {
                // The teardown is still running: block the repeated close, or the window
                // vanishes before the SDK shutdown completes.
                e.Cancel = true;
                return;
            }

            // The teardown awaits: hold the window open until it ends, then close for real.
            e.Cancel = true;
            _closing = true;

            try
            {
                await DestroyPipelineAsync();

                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
            finally
            {
                // The teardown is done: close for real.
                _readyToClose = true;
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }
    }
}

