using GLib;
using System;
using System.Text;
using System.Windows;

using VisioForge.Core.MediaBlocks.Decklink;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Decklink;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.Types.X.VideoEncoders;
using VisioForge.Core;
using VisioForge.Libs.Decklink.SDK;
using System.IO;
using VisioForge.Core.Types;
using System.Linq;
using System.Diagnostics;

namespace Decklink_MultiOutput
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private bool _closeAfterInit;

        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        private MediaBlocksPipeline _pipeline;

        private MediaBlock _videoSource;

        private MediaBlock _videoResize;

        private VideoRendererBlock _videoRenderer;

        private TeeBlock _videoTee;

        private DecklinkVideoSinkBlock _decklinkVideoSink1;

        private DecklinkVideoSinkBlock _decklinkVideoSink2;

        private System.Timers.Timer _timer;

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
            _pipeline.Debug_Mode = cbDebugMode.IsChecked == true;
            _pipeline.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");
        }

        /// <summary>
        /// Pipeline on error.
        /// </summary>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                mmLog.Text = mmLog.Text + e.Message + Environment.NewLine;
            }));
        }

        /// <summary>
        /// Timer elapsed.
        /// </summary>
        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            try
            {
                if (_pipeline != null)
                {
                    var position = await _pipeline.Position_GetAsync();

                    Dispatcher.Invoke(() =>
                    {
                        lbTime.Text = position.ToString("hh\\:mm\\:ss");
                    });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Window loaded.
        /// </summary>
        private async void Window_Loaded(object sender, RoutedEventArgs e)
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

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                var videoSinkDevices = await DecklinkVideoSinkBlock.GetDevicesAsync();
                if (videoSinkDevices.Length > 0)
                {
                    foreach (var item in videoSinkDevices)
                    {
                        cbDecklinkVideoOutput1.Items.Add(item.Name);
                        cbDecklinkVideoOutput2.Items.Add(item.Name);
                    }

                    cbDecklinkVideoOutput1.SelectedIndex = 0;
                    cbDecklinkVideoOutput2.SelectedIndex = 0;
                }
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
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _timer.Stop();

                if (_pipeline != null)
                {
                    await _pipeline.StopAsync();
                    _pipeline.ClearBlocks();
                }

                VideoView1.CallRefresh();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CreatePipeline();

                mmLog.Clear();

                // video renderer
                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1) { IsSync = false };

                // tees
                _videoTee = new TeeBlock(3, MediaBlockPadMediaType.Video);

                // sources
                if (rbVirtualSource.IsChecked == true)
                {
                    _videoSource = new VirtualVideoSourceBlock(new VirtualVideoSourceSettings(1920, 1080, new VideoFrameRate(30)));

                    _pipeline.Connect(_videoSource.Output, _videoTee.Input);
                }
                else if (rbScreenSource.IsChecked == true)
                {
                    // The whole primary monitor at its native size, scaled to the 1080p output.
                    var screenSource = new ScreenCaptureD3D11SourceSettings();
                    screenSource.FrameRate = new VideoFrameRate(30);
                    _videoSource = new ScreenSourceBlock(screenSource);

                    _videoResize = new VideoResizeBlock(new ResizeVideoEffect(1920, 1080));

                    _pipeline.Connect(_videoSource.Output, _videoResize.Input);
                    _pipeline.Connect(_videoResize.Output, _videoTee.Input);
                }
                else
                {
                    var screenSource = new ScreenCaptureD3D11SourceSettings();

                    var wih = new System.Windows.Interop.WindowInteropHelper(this);

                    // The SDK measures the window, in physical pixels, when the handle is set and again at the start.
                    screenSource.WindowHandle = wih.Handle;
                    screenSource.FrameRate = new VideoFrameRate(30);
                    screenSource.API = D3D11ScreenCaptureAPI.WGC;

                    _videoSource = new ScreenSourceBlock(screenSource);

                    _videoResize = new VideoResizeBlock(new ResizeVideoEffect(1920, 1080));

                    _pipeline.Connect(_videoSource.Output, _videoResize.Input);
                    _pipeline.Connect(_videoResize.Output, _videoTee.Input);
                }

                _pipeline.Connect(_videoTee.Outputs[0], _videoRenderer.Input);

                // create Decklink outputs
                DecklinkVideoSinkSettings videoSinkSettings1 = null;

                var deviceName1 = cbDecklinkVideoOutput1.Text;
                if (!string.IsNullOrEmpty(deviceName1))
                {
                    var device1 = (await DecklinkVideoSinkBlock.GetDevicesAsync()).FirstOrDefault(x => x.Name == deviceName1);
                    if (device1 != null)
                    {
                        videoSinkSettings1 = new DecklinkVideoSinkSettings(device1, DecklinkMode.HD1080p30);
                    }
                }

                _decklinkVideoSink1 = new DecklinkVideoSinkBlock(videoSinkSettings1);

                _pipeline.Connect(_videoTee.Outputs[1], _decklinkVideoSink1.Input);

                DecklinkVideoSinkSettings videoSinkSettings2 = null;

                var deviceName2 = cbDecklinkVideoOutput2.Text;
                if (!string.IsNullOrEmpty(deviceName2))
                {
                    var device2 = (await DecklinkVideoSinkBlock.GetDevicesAsync()).FirstOrDefault(x => x.Name == deviceName2);
                    if (device2 != null)
                    {
                        videoSinkSettings2 = new DecklinkVideoSinkSettings(device2, DecklinkMode.HD1080p30);
                    }
                }

                _decklinkVideoSink2 = new DecklinkVideoSinkBlock(videoSinkSettings2);

                _pipeline.Connect(_videoTee.Outputs[2], _decklinkVideoSink2.Input);

                // start
                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    mmLog.Text += "Failed to start the pipeline." + Environment.NewLine;
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    return;
                }

                _timer.Start();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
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
                _timer?.Stop();

                if (_pipeline != null)
                {
                    await _pipeline.StopAsync();

                    _pipeline.OnError -= Pipeline_OnError;

                    await _pipeline.DisposeAsync();

                    _pipeline = null;
                }

                VideoView1.CallRefresh();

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
                _ = Dispatcher.BeginInvoke(new System.Action(Close));
            }
        }
    }
}
