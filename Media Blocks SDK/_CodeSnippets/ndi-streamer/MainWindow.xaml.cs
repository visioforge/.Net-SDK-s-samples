using System;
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
using System.Threading.Tasks;
using VisioForge.Core.MediaBlocks.Sinks;

namespace ndi_streamer_mb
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

        // The stop/dispose started by the Stop button; a close during it waits for the task before the SDK shuts down.
        private Task _stopTask;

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

            source.FrameRate = new VideoFrameRate(30);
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
            // We have to initialize the engine on start
            Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
            this.IsEnabled = false;
            await VisioForgeX.InitSDKAsync();
            this.IsEnabled = true;
            Title = Title.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            // One pipeline at a time: a second Start while it runs would leave the first one running and unreachable.
            if (_pipeline != null)
            {
                return;
            }

            // Create the pipeline
            var pipeline = new MediaBlocksPipeline();
            _pipeline = pipeline;

            // Create video renderer
            var videoRenderer = new VideoRendererBlock(pipeline, videoView1);

            // Set screen capture with full screen enabled
            var videoSource = new ScreenSourceBlock(CreateScreenCaptureSource());

            // Add NDI output
            var ndiSink = new NDISinkBlock(name: $"VisioForge NDI Streamer");

            // Video tee
            var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);

            // Audio fake audio source
            var audioSource = new VirtualAudioSourceBlock(VirtualAudioSourceSettingsWave.Silence);

            // Connect blocks
            pipeline.Connect(videoSource, tee);
            pipeline.Connect(tee.Outputs[0], videoRenderer.Input);
            pipeline.Connect(tee.Outputs[1], ndiSink.CreateNewInput(MediaBlockPadMediaType.Video));
            pipeline.Connect(audioSource.Output, ndiSink.CreateNewInput(MediaBlockPadMediaType.Audio));

            // Start
            if (!await pipeline.StartAsync())
            {
                // A failed start (for example, no NDI runtime) leaves the pipeline built but stopped:
                // release it, so Start can be clicked again, and say why the preview is empty.
                if (_pipeline == pipeline)
                {
                    _pipeline = null;
                    await StopPipelineAsync(pipeline);
                    MessageBox.Show(this, "Failed to start the NDI stream. Check that the NDI runtime (NDI SDK or NDI Tools) is installed.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            // Take the pipeline before the first await, so a close during the stop waits for it instead of repeating it.
            var pipeline = _pipeline;
            _pipeline = null;
            if (pipeline == null)
            {
                return;
            }

            _stopTask = StopPipelineAsync(pipeline);
            await _stopTask;
        }

        private static async Task StopPipelineAsync(MediaBlocksPipeline pipeline)
        {
            try
            {
                await pipeline.StopAsync();
                await pipeline.DisposeAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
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

            // The window stays visible while the teardown runs: grey it out so Start or Stop cannot begin new work during it.
            IsEnabled = false;

            try
            {
                var pipeline = _pipeline;
                _pipeline = null;
                if (pipeline != null)
                {
                    await StopPipelineAsync(pipeline);
                }

                if (_stopTask != null)
                {
                    // A Stop clicked just before the close is still running: let it finish before the SDK shuts down.
                    await _stopTask;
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
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }
    }
}