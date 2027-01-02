using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using SkiaSharp;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using System.Diagnostics;

namespace scrolling_text
{
    /// <summary>
    /// Simple scrolling text overlay sample using Media Blocks SDK.
    /// </summary>
    public partial class MainWindow : Window
    {

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        private MediaBlocksPipeline _pipeline;

        private OverlayManagerBlock _overlayManager;

        private OverlayManagerScrollingText _scrollingText;

        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Window loaded.
        /// </summary>
        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // Initialize the SDK on start
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                this.IsEnabled = true;
                Title = Title.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");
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
                if (string.IsNullOrEmpty(edFilename.Text))
                {
                    MessageBox.Show("Please select a video file.");
                    return;
                }

                // Stop is unavailable until the start ends
                btStart.IsEnabled = false;
                btStop.IsEnabled = false;

                // Create MediaBlocks pipeline
                var pipeline = new MediaBlocksPipeline();
                _pipeline = pipeline;

                // A failed start raises several errors, the first one names the cause
                var errorShown = false;
                pipeline.OnError += (sender2, args) => Dispatcher.BeginInvoke(new Action(async () =>
                {
                    if (!errorShown)
                    {
                        errorShown = true;
                        MessageBox.Show(this, args.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }

                    // A fatal error stops playback
                    if (args.IsFatal)
                    {
                        await StopPipelineAsync(pipeline);
                    }
                }));

                // Create file source
                var fileSourceSettings = await UniversalSourceSettings.CreateAsync(edFilename.Text);

                // No audio output device: play the video only.
                var audioOutputs = await AudioRendererBlock.GetDevicesAsync(AudioOutputDeviceAPI.DirectSound);
                if (audioOutputs.Length == 0)
                {
                    fileSourceSettings.RenderAudio = false;
                }

                var fileSource = new UniversalSourceBlock(fileSourceSettings);

                // Create overlay manager
                _overlayManager = new OverlayManagerBlock();

                // Create scrolling text overlay
                int speed = 5;
                int.TryParse(edSpeed.Text, out speed);

                _scrollingText = new OverlayManagerScrollingText(
                    edScrollText.Text,
                    x: 0,
                    y: 50,
                    speed: speed,
                    direction: ScrollDirection.RightToLeft)
                {
                    DefaultWidth = 1920,  // Set to match common video width
                    Infinite = true,
                    Color = SKColors.Yellow,
                    BackgroundTransparent = false,
                    BackgroundColor = new SKColor(0, 0, 128, 200), // Semi-transparent dark blue
                    ZIndex = 10
                };
                _scrollingText.Font.Size = 32;

                // Add shadow for better visibility
                _scrollingText.Shadow = new OverlayManagerShadowSettings
                {
                    Enabled = true,
                    Color = SKColors.Black,
                    Opacity = 0.7,
                    BlurRadius = 3,
                    Depth = 3,
                    Direction = 45
                };

                // Add scrolling text to overlay manager
                _overlayManager.Video_Overlay_Add(_scrollingText);

                // Create video renderer
                var videoRenderer = new VideoRendererBlock(pipeline, videoView1);

                // Connect: source -> overlay manager -> renderer
                pipeline.Connect(fileSource.VideoOutput, _overlayManager.Input);
                pipeline.Connect(_overlayManager.Output, videoRenderer.Input);

                // Add audio output if available. A URL has no media info: try its first audio stream.
                var info = fileSourceSettings.GetInfo();
                if (info == null || info.AudioStreams.Count > 0)
                {
                    if (audioOutputs.Length > 0)
                    {
                        var audioRenderer = new AudioRendererBlock(audioOutputs[0]);
                        pipeline.Connect(fileSource.AudioOutput, audioRenderer.Input);
                    }
                }

                // Start playback
                if (!await pipeline.StartAsync())
                {
                    if (!errorShown)
                    {
                        errorShown = true;
                        MessageBox.Show(this, "Failed to start the pipeline.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }

                    await StopPipelineAsync(pipeline);
                    return;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error starting playback: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                await StopPipelineAsync();
            }
            finally
            {
                btStart.IsEnabled = true;
                btStop.IsEnabled = true;
            }
        }

        /// <summary>
        /// Stops and disposes the current pipeline.
        /// </summary>
        private async Task StopPipelineAsync(MediaBlocksPipeline pipeline = null)
        {
            if (pipeline == null)
            {
                pipeline = _pipeline;
            }

            if (pipeline != null)
            {
                try
                {
                    await pipeline.StopAsync();
                    await pipeline.DisposeAsync();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }
            }

            if (_pipeline == pipeline)
            {
                _pipeline = null;
            }

            btStart.IsEnabled = true;
            btStop.IsEnabled = true;
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopPipelineAsync();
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
                await StopPipelineAsync();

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

        /// <summary>
        /// Handles the bt select file click event.
        /// </summary>
        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Video files|*.mp4;*.avi;*.mkv;*.mov;*.wmv|All files|*.*"
            };

            if (dlg.ShowDialog() == true)
            {
                edFilename.Text = dlg.FileName;
            }
        }
    }
}
