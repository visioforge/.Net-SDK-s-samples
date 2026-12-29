using System.Diagnostics;

using System.Windows;
using System.Windows.Input;

using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types;
using VisioForge.Core.UI;
using VisioForge.Core;
using System.IO;
using VisioForge.Core.Types.X.Special;
using System.Threading.Tasks;
using System;
using System.Linq;

namespace Live_Source_Switch_Demo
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

        private MediaBlocksPipeline _pipeline;

        private VideoRendererBlock _videoRenderer;

        private ScreenSourceBlock _screenSource;

        private SystemVideoSourceBlock _cameraSource;

        private SourceSwitchBlock _switch;

        private int _switchIndex = 0;

        private const int VIDEO_WIDTH = 1280;

        private const int VIDEO_HEIGHT = 720;

        private const int VIDEO_FPS = 25;

        public MainWindow()
        {
            InitializeComponent();

            
        }

        /// <summary>
        /// Shared on video source added.
        /// </summary>
        private void Shared_OnVideoSourceAdded(object sender, VideoCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbCamera.Items.Add(e.DisplayName);

                cbCamera.SelectedIndex = 0;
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
        /// Create screen capture source.
        /// </summary>
        private ScreenCaptureDX9SourceSettings CreateScreenCaptureSource()
        {
            var screenID = Convert.ToInt32(0);

            var source = new ScreenCaptureDX9SourceSettings();

            source.FrameRate = new VideoFrameRate(VIDEO_FPS);

            source.Rectangle = new VisioForge.Core.Types.Rect(0, 0, VIDEO_WIDTH, VIDEO_HEIGHT);

            source.CaptureCursor = true;
            source.Monitor = screenID;

            return source;
        }

        /// <summary>
        /// Create camera source async.
        /// </summary>
        private async Task<VideoCaptureDeviceSourceSettings> CreateCameraSourceAsync()
        {
            VideoCaptureDeviceSourceSettings videoSourceSettings = null;

            var deviceName = cbCamera.Text;
            if (!string.IsNullOrEmpty(deviceName))
            {
                var device = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
                if (device != null)
                {
                    var formatItem = device.VideoFormats.Where(f => f.Width == VIDEO_WIDTH && f.Height == VIDEO_HEIGHT && f.Format != "H264").FirstOrDefault();
                    if (formatItem != null)
                    {
                        videoSourceSettings = new VideoCaptureDeviceSourceSettings(device)
                        {
                            Format = formatItem.ToFormat()
                        };
                    }
                }
            }

            return videoSourceSettings;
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
                var screenSettings = CreateScreenCaptureSource();
                _screenSource = new ScreenSourceBlock(screenSettings);

                // camera source
                var cameraSettings = await CreateCameraSourceAsync();
                _cameraSource = new SystemVideoSourceBlock(cameraSettings);

                // switch
                var switchSettings = new SourceSwitchSettings(2);
                _switch = new SourceSwitchBlock(switchSettings);

                // video renderer
                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1) { IsSync = false };

                // connect
                _pipeline.Connect(_screenSource.Output, _switch.Inputs[0]);
                _pipeline.Connect(_cameraSource.Output, _switch.Inputs[1]);

                _pipeline.Connect(_switch.Output, _videoRenderer.Input);

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    mmLog.Text += "Failed to start the pipeline." + Environment.NewLine;
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    await DestroyEnginesAsync();
                    return;
                }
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
                Title += "[FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                DeviceEnumerator.Shared.OnVideoSourceAdded += Shared_OnVideoSourceAdded;

                CreateEngines();

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                DeviceEnumerator.Shared.StartVideoSourceMonitor();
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
        /// Handles the bt switch click event.
        /// </summary>
        private void btSwitch_Click(object sender, RoutedEventArgs e)
        {
            if (_switch != null)
            {
                if (_switchIndex == 0)
                {
                    _switchIndex = 1;
                }
                else
                {
                    _switchIndex = 0;
                }

                _switch.Switch(_switchIndex);
            }
        }
    }
}