using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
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
using VisioForge.Core.MediaBlocks.Sinks;
using System.IO;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.VideoEncoders;
using System.Net.Http;
using VisioForge.Core.MediaBlocks.VideoDecoders;
using VisioForge.Core.Types.Events;
using System.Drawing;
using System.Threading;
using System;
using System.Diagnostics;

namespace video_from_images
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

        private PushSourceBlock _source;

        private JPEGDecoderBlock _jpegDecoder;

        private string _outputFile;

        private string[] _files;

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
                // We have to initialize the engine on start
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
        /// Load images.
        /// </summary>
        private bool LoadImages(out int width, out int height)
        {
            // get images
            _files = System.IO.Directory.GetFiles(edSourceFolder.Text);

            // read first image to get resolution
            var firstImage = new Bitmap(_files[0]);

            width = firstImage.Width;
            height = firstImage.Height;

            firstImage.Dispose();

            // check resolution
            foreach (var file in _files)
            {
                var image = new Bitmap(file);
                if (image.Width != width || image.Height != height)
                {
                    MessageBox.Show("All images must have the same resolution.");
                    image.Dispose();
                    return false;
                }

                image.Dispose();
            }

            return true;
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!Directory.Exists(edSourceFolder.Text))
                {
                    MessageBox.Show("Please select a folder with images.");
                    return;
                }

                // Create VideoCaptureCoreX object
                _pipeline = new MediaBlocksPipeline();
                _pipeline.OnStop += _pipeline_OnStop;

                // Create video renderer
                var videoRenderer = new VideoRendererBlock(_pipeline, videoView1) { IsSync = false };

                // Load images
                if (!LoadImages(out int width, out int height))
                    { 
                    return; 
                }

                // Create source
                var jpegSource = new PushJPEGSourceSettings(1280, 720, VideoFrameRate.FPS_25);
                _source = new PushSourceBlock(jpegSource);

                // JPEG decoder
                _jpegDecoder = new JPEGDecoderBlock();

                // Video tee
                var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);

                // Connect blocks
                _pipeline.Connect(_source, _jpegDecoder);
                _pipeline.Connect(_jpegDecoder, tee);
                _pipeline.Connect(tee, videoRenderer);

                // MP4 output
                _outputFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "jpegs.mp4");
                var mp4Output = new MP4OutputBlock(new MP4SinkSettings(_outputFile), h264settings: new OpenH264EncoderSettings(), aacSettings: null);
                _pipeline.Connect(tee.Outputs[1], mp4Output.CreateNewInput(MediaBlockPadMediaType.Video));

                // Start
                await _pipeline.StartAsync(onlyPreload: true);

                // Push data loop
                var _pushThread = new Thread(async () =>
                {
                    // Load images
                    foreach (var file in _files)
                    {
                        var data = System.IO.File.ReadAllBytes(file);
                        for (int i = 0; i < VideoFrameRate.FPS_25.Num; i++)
                        {
                            _source.PushData(data, data.Length);
                        }
                    }

                    _source.SendEOS();
                });

                _pushThread.Start();

                // Start playback
                await _pipeline.ResumeAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Pipeline on stop.
        /// </summary>
        private void _pipeline_OnStop(object sender, StopEventArgs e)
        {
            _pipeline.OnStop -= _pipeline_OnStop;

            Dispatcher.Invoke(() =>
            {
                _pipeline?.Dispose();
                _pipeline = null;

                MessageBox.Show("Done. Video saved to " + _outputFile);
            });
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_pipeline == null)
                {
                    return;
                }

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
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }

        /// <summary>
        /// Handles the bt select folder click event.
        /// </summary>
        private void btSelectFolder_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new System.Windows.Forms.FolderBrowserDialog();
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                edSourceFolder.Text = dlg.SelectedPath;
            }
        }
    }
}