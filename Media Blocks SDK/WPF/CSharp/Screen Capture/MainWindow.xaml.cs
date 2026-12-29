using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.UI;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.MediaBlocks.Sources;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using VisioForge.Core;
using VisioForge.Core.Types.X.Output;
using System.Threading.Tasks;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.Types.X;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.Types.X.VideoEncoders;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.AudioEncoders;
using System.Linq;
using VisioForge.Core.Types.X.VideoCapture;
using System.Windows.Media;
using VisioForge.Core.UI.WinForms.Dialogs;
using System.Runtime.InteropServices;

namespace Screen_Capture_MB_WPF
{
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
        /// The pipeline.
        /// </summary>
        private MediaBlocksPipeline _pipeline;

        /// <summary>
        /// The video renderer.
        /// </summary>
        private VideoRendererBlock _videoRenderer;

        /// <summary>
        /// The screen source.
        /// </summary>
        private ScreenSourceBlock _screenSource;

        /// <summary>
        /// The audio input source.
        /// </summary>
        private SystemAudioSourceBlock _audioInput;

        /// <summary>
        /// The audio renderer.
        /// </summary>
        private AudioRendererBlock _audioRenderer;

        /// <summary>
        /// The video tee.
        /// </summary>
        private TeeBlock _videoTee;

        /// <summary>
        /// The audio tee.
        /// </summary>
        private TeeBlock _audioTee;

        /// <summary>
        /// The video encoder.
        /// </summary>
        private H264EncoderBlock _videoEncoder;

        /// <summary>
        /// The audio encoder.
        /// </summary>
        private AACEncoderBlock _audioEncoder;

        /// <summary>
        /// The MP4 sink.
        /// </summary>
        private MP4SinkBlock _sink;

        /// <summary>
        /// The window capture form.
        /// </summary>
        private WindowCaptureForm windowCaptureForm;

        // Dialogs
        /// <summary>
        /// The save file dialog.
        /// </summary>
        private readonly SaveFileDialog saveFileDialog1 = new SaveFileDialog();

        public MainWindow()
        {
            InitializeComponent();

            
        }

        /// <summary>
        /// Device enumerator on audio sink added.
        /// </summary>
        private void DeviceEnumerator_OnAudioSinkAdded(object sender, AudioOutputDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioOutputDevice.Items.Add(e.DisplayName);

                if (cbAudioOutputDevice.Items.Count == 1)
                {
                    cbAudioOutputDevice.SelectedIndex = 0;
                }
            });
        }

        /// <summary>
        /// Device enumerator on audio source added.
        /// </summary>
        private void DeviceEnumerator_OnAudioSourceAdded(object sender, AudioCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioInputDevice.Items.Add(e.DisplayName);

                if (cbAudioInputDevice.Items.Count == 1)
                {
                    cbAudioInputDevice.SelectedIndex = 0;
                }
            });
        }

        /// <summary>
        /// Pipeline on error.
        /// </summary>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                mmLog.Text = mmLog.Text + "[SCREEN]" + e.Message + Environment.NewLine;
            }));
        }

        /// <summary>
        /// Create engines.
        /// </summary>
        private void CreateEngines()
        {
            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
        }

        /// <summary>
        /// Destroy engines async.
        /// </summary>
        private async Task DestroyEnginesAsync()
        {
            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }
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
        /// Create window capture source.
        /// </summary>
        private IScreenCaptureSourceSettings CreateWindowCaptureSource()
        { 
            // create Direct3D11 source
            var source = new ScreenCaptureD3D11SourceSettings();
            source.API = D3D11ScreenCaptureAPI.WGC;

            // set frame rate
            source.FrameRate = new VideoFrameRate(Convert.ToDouble(edScreenFrameRate.Text));

            // get handle of the window
            source.WindowHandle = windowCaptureForm.CapturedWindowHandle;

            if (cbMouseHighlight.IsChecked == true)
            {
                source.MouseHighlight = new MouseHighlightSettings();
            }

            return source;
        }

        /// <summary>
        /// Create screen capture source.
        /// </summary>
        private IScreenCaptureSourceSettings CreateScreenCaptureSource()
        {
            var screenID = Convert.ToInt32(cbScreenCaptureDisplayIndex.Text);

            var source = new ScreenCaptureDX9SourceSettings();

            source.FrameRate = new VideoFrameRate(Convert.ToDouble(edScreenFrameRate.Text));

            // full screen: an empty rectangle captures the whole monitor that Monitor selects
            if (rbScreenFullScreen.IsChecked != true)
            {
                source.Rectangle = new VisioForge.Core.Types.Rect(
                    Convert.ToInt32(edScreenLeft.Text),
                    Convert.ToInt32(edScreenTop.Text),
                    Convert.ToInt32(edScreenRight.Text),
                    Convert.ToInt32(edScreenBottom.Text));
            }

            source.CaptureCursor = cbScreenCapture_GrabMouseCursor.IsChecked == true;
            source.Monitor = screenID;

            if (cbMouseHighlight.IsChecked == true)
            {
                source.MouseHighlight = new MouseHighlightSettings();
            }

            return source;
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                mmLog.Clear();

                CreateEngines();

                _pipeline.Debug_Mode = cbDebugMode.IsChecked == true;
                _pipeline.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

                // screen source

                if (rbWindow.IsChecked == true)
                {
                    var windowSettings = CreateWindowCaptureSource();
                    _screenSource = new ScreenSourceBlock(windowSettings);
                }
                else
                {
                    // screen source
                    var screenSettings = CreateScreenCaptureSource();
                    _screenSource = new ScreenSourceBlock(screenSettings);
                }

                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1) { IsSync = false };

                if (rbPreview.IsChecked == true)
                {
                    _pipeline.Connect(_screenSource.Output, _videoRenderer.Input);
                }
                else
                {
                    _videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);

                    _pipeline.Connect(_screenSource.Output, _videoTee.Input);

                    _pipeline.Connect(_videoTee.Outputs[0], _videoRenderer.Input);

                    _videoEncoder = new H264EncoderBlock(new OpenH264EncoderSettings());
                    _pipeline.Connect(_videoTee.Outputs[1], _videoEncoder.Input);

                    _sink = new MP4SinkBlock(new MP4SinkSettings(edOutput.Text));
                    _pipeline.Connect(_videoEncoder.Output, _sink.CreateNewInput(MediaBlockPadMediaType.Video));                
                }

                // audio source
                if (cbRecordAudio.IsChecked == true)
                {
                    // audio source
                    IAudioCaptureDeviceSourceSettings audioSourceSettings = null;

                    var deviceName = cbAudioInputDevice.Text;
                    if (!string.IsNullOrEmpty(deviceName))
                    {
                        var device = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
                        if (device != null)
                        {
                            audioSourceSettings = device.CreateSourceSettings();
                        }
                    }

                    _audioInput = new SystemAudioSourceBlock(audioSourceSettings);

                    // audio renderer; no audio output device: the sound is not played
                    var audioOutputDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync()).FirstOrDefault(x => x.DisplayName == cbAudioOutputDevice.Text);
                    _audioRenderer = audioOutputDevice != null ? new AudioRendererBlock(audioOutputDevice) { IsSync = false } : null;

                    if (rbPreview.IsChecked == true)
                    {
                        // Preview without an audio output device leaves the audio source out of the pipeline.
                        if (_audioRenderer != null)
                        {
                            _pipeline.Connect(_audioInput.Output, _audioRenderer.Input);
                        }
                    }
                    else
                    {
                        _audioTee = new TeeBlock(2, MediaBlockPadMediaType.Audio);

                        _pipeline.Connect(_audioInput.Output, _audioTee.Input);

                        _audioEncoder = new AACEncoderBlock(new AVENCAACEncoderSettings());
                        _pipeline.Connect(_audioTee.Outputs[0], _audioEncoder.Input);
                        _pipeline.Connect(_audioEncoder.Output, _sink.CreateNewInput(MediaBlockPadMediaType.Audio));

                        if (_audioRenderer != null)
                        {
                            _pipeline.Connect(_audioTee.Outputs[1], _audioRenderer.Input);
                        }
                    }
                }

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    mmLog.Text += "Failed to start the pipeline." + Environment.NewLine;
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    await DestroyEnginesAsync();
                    return;
                }

                if (cbMouseHighlight.IsChecked == true)
                {
                    _screenSource.MouseHighlightSubscribe();
                }

                tcMain.SelectedIndex = 3;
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
                await _pipeline.StopAsync();

                await DestroyEnginesAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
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
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                DeviceEnumerator.Shared.OnAudioSourceAdded += DeviceEnumerator_OnAudioSourceAdded;
                DeviceEnumerator.Shared.OnAudioSinkAdded += DeviceEnumerator_OnAudioSinkAdded;

                CreateEngines();

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                await DeviceEnumerator.Shared.StartAudioSourceMonitorAsync();
                await DeviceEnumerator.Shared.StartAudioSinkMonitorAsync();

                for (int i = 0; i < System.Windows.Forms.Screen.AllScreens.Length; i++)
                {
                    cbScreenCaptureDisplayIndex.Items.Add(i.ToString());
                }

                if (cbScreenCaptureDisplayIndex.Items.Count > 0)
                {
                    cbScreenCaptureDisplayIndex.SelectedIndex = 0;
                }

                edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp4");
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
        /// Ll video tutorials link clicked.
        /// </summary>
        private void llVideoTutorials_LinkClicked(object sender, MouseButtonEventArgs e)
        {
            var startInfo = new ProcessStartInfo("explorer.exe", HelpLinks.VideoTutorials);
            Process.Start(startInfo);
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
                await DestroyEnginesAsync();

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

        /// <summary>
        /// Handles the bt select window click event.
        /// </summary>
        private void btSelectWindow_Click(object sender, RoutedEventArgs e)
        {
            if (windowCaptureForm == null)
            {
                windowCaptureForm = new WindowCaptureForm();
                windowCaptureForm.OnCaptureHotkey += WindowCaptureForm_OnCaptureHotkey;
            }

            windowCaptureForm.StartCapture();
        }

        /// <summary>
        /// Window capture form on capture hotkey.
        /// </summary>
        private void WindowCaptureForm_OnCaptureHotkey(object sender, WindowCaptureEventArgs e)
        {
            windowCaptureForm.StopCapture();
            windowCaptureForm.Hide();

            rbWindow.Content = "Window: " + e.Caption;
        }
    }
}
