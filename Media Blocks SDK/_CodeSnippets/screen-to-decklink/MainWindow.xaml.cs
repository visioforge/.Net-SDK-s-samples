using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types;
using VisioForge.Core;
using VisioForge.Core.Types.X.Decklink;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Decklink;
using VisioForge.Core.MediaBlocks.Special;
using System.ComponentModel;
using System.Diagnostics;

namespace screen_to_decklink_mb
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        private MediaBlocksPipeline _pipeline;

        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Create screen capture source.
        /// </summary>
        private IScreenCaptureSourceSettings CreateScreenCaptureSource()
        {
            var source = new ScreenCaptureD3D11SourceSettings();

            source.FrameRate = new VideoFrameRate(60);
            // An empty rectangle captures the whole monitor at its native resolution
            source.Rectangle = new VisioForge.Core.Types.Rect();

            source.CaptureCursor = true;

            return source;
        }

        /// <summary>
        /// Window loaded.
        /// </summary>
        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // We have to initialize the engine on start
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                this.IsEnabled = true;
                Title = Title.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                var devices = await DeviceEnumerator.Shared.DecklinkVideoSinksAsync();
                foreach (var device in devices)
                {
                    cbDecklinkOutput.Items.Add(device.Name);
                }

                if (devices.Length > 0)
                {
                    cbDecklinkOutput.SelectedIndex = 0;
                }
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
                // Create VideoCaptureCoreX object
                _pipeline = new MediaBlocksPipeline();

                // Create video renderer
                var videoRenderer = new VideoRendererBlock(_pipeline, videoView1);

                // Set screen capture with full screen enabled
                var videoSource = new ScreenSourceBlock(CreateScreenCaptureSource());

                // Add Decklink output
                var videoSinks = await DeviceEnumerator.Shared.DecklinkVideoSinksAsync();
                var videoSink = new DecklinkVideoSinkSettings(videoSinks[cbDecklinkOutput.SelectedIndex], DecklinkMode.HD1080p60)
                {
                    CustomVideoSize = new ResizeVideoEffect(1920, 1080)
                };
                var decklinkVideoOutput = new DecklinkVideoSinkBlock(videoSink);

                // Video tee
                var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);

                // Connect blocks
                _pipeline.Connect(videoSource, tee);
                _pipeline.Connect(tee, videoRenderer);
                _pipeline.Connect(tee, decklinkVideoOutput);

                // Start
                await _pipeline.StartAsync();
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

                await _pipeline.DisposeAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Window closing.
        /// </summary>
        private async void Window_Closing(object sender, CancelEventArgs e)
        {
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
                if (_pipeline != null)
                {
                    await _pipeline.StopAsync();
                    await _pipeline.DisposeAsync();
                    _pipeline = null;
                }

                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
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
