using System;
using System.Windows;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.X.AudioEncoders;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.Types.X.VideoEncoders;
using System.Diagnostics;

namespace RTSP_Restreamer
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        private RTSPServerBlock _server;

        private MediaBlocksPipeline _pipeline;

        private RTSPSourceBlock _rtspSource;

        private TeeBlock _videoTee;

        private VideoRendererBlock _videoRenderer;

        private TextOverlayBlock _textOverlay;

        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Window loaded.
        /// </summary>
        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                this.IsEnabled = false;

                // We have to initialize the engine on start
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                this.IsEnabled = true;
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
        /// Window closing.
        /// </summary>
        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            VisioForgeX.DestroySDK();
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            // The RTSP server needs an absolute rtsp:// URL with a host, and both a user name and a password when the URL has credentials.
            if (!Uri.TryCreate(edOutputURL.Text, UriKind.Absolute, out var outputUri)
                || !string.Equals(outputUri.Scheme, "rtsp", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrEmpty(outputUri.Host)
                || (outputUri.UserInfo.Length > 0
                    && (outputUri.UserInfo.IndexOf(':') < 1 || outputUri.UserInfo.IndexOf(':') == outputUri.UserInfo.Length - 1)))
            {
                MessageBox.Show(this, "Invalid RTSP URL. Use rtsp://host:port/live or rtsp://user:password@host:port/live, for example rtsp://127.0.0.1:7777/live.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            try
            {
                // Create pipeline
                _pipeline = new MediaBlocksPipeline();

                // Create RTSP source
                var rtspSourceSettings = await RTSPSourceSettings.CreateAsync(new Uri(edSourceURL.Text), edUsername.Text, edPassword.Text, audioEnabled: true);
                var videoAvailable = rtspSourceSettings.GetInfo().VideoStreams.Count > 0;
                var audioAvailable = rtspSourceSettings.GetInfo().AudioStreams.Count > 0;

                _rtspSource = new RTSPSourceBlock(rtspSourceSettings);

                if (videoAvailable)
                {
                    // Create video tee
                    _videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);

                    // Create video renderer
                    _videoRenderer = new VideoRendererBlock(_pipeline, videoView1);

                    // Connect video source to video tee
                    _pipeline.Connect(_rtspSource.VideoOutput, _videoTee.Input);

                    // Connect video tee to video renderer
                    _pipeline.Connect(_videoTee.Outputs[0], _videoRenderer.Input);
                }

                // Create video and audio encoders, if streams are available
                IVideoEncoder videoEncoder = null;
                if (videoAvailable)
                {
                    videoEncoder = H264EncoderBlock.GetDefaultSettings(); 
                }

                IAudioEncoder audioEncoder = null;
                if (audioAvailable)
                {
                    audioEncoder = new AVENCAACEncoderSettings();
                }

                var rtspSettings = new RTSPServerSettings(outputUri, videoEncoder, audioEncoder);
                _server = new RTSPServerBlock(rtspSettings);

                // Connect RTSP server
                if (videoAvailable)
                {
                    // Add text overlay?
                    if (cbAddTextOverlay.IsChecked == true)
                    {
                        _textOverlay = new TextOverlayBlock(new TextOverlaySettings("SAMPLE TEXT OVERLAY") { HorizontalAlignment = TextOverlayHAlign.Center, VerticalAlignment = TextOverlayVAlign.Top });
                        _pipeline.Connect(_videoTee.Outputs[1], _textOverlay.Input);
                        _pipeline.Connect(_textOverlay.Output, _server.VideoInput);
                    }
                    else
                    {
                        _pipeline.Connect(_videoTee.Outputs[1], _server.VideoInput);
                    }
                }

                if (audioAvailable)
                {
                    _pipeline.Connect(_rtspSource.AudioOutput, _server.AudioInput);
                }

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    MessageBox.Show("Failed to start the pipeline.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    return;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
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
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }
    }
}