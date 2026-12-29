using System.Windows;

using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core;
using System;
using System.Threading.Tasks;
using Microsoft.Win32;
using VisioForge.Core.MediaBlocks.Bridge;
using VisioForge.Core.Types.X.Bridge;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.Types.X;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using System.Diagnostics;

namespace Bridge_Demo
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        private bool _closingHandled;

        private bool _teardownDone;

        /// <summary>
        /// The video ID.
        /// </summary>
        private const string VIDEO_ID = "video_pair";

        /// <summary>
        /// The audio ID.
        /// </summary>
        private const string AUDIO_ID = "audio_pair";

        /// <summary>
        /// The pipeline source.
        /// </summary>
        private MediaBlocksPipeline _pipelineSource;

        /// <summary>
        /// The pipeline file output.
        /// </summary>
        private MediaBlocksPipeline _pipelineFileOutput;

        /// <summary>
        /// The video renderer.
        /// </summary>
        private VideoRendererBlock _videoRenderer;

        /// <summary>
        /// The audio renderer.
        /// </summary>
        private AudioRendererBlock _audioRenderer;

        /// <summary>
        /// The video bridge sink.
        /// </summary>
        private BridgeVideoSinkBlock _videoBridgeSink;

        /// <summary>
        /// The video bridge source.
        /// </summary>
        private BridgeVideoSourceBlock _videoBridgeSource;

        /// <summary>
        /// The audio bridge sink.
        /// </summary>
        private BridgeAudioSinkBlock _audioBridgeSink;

        /// <summary>
        /// The audio bridge source.
        /// </summary>
        private BridgeAudioSourceBlock _audioBridgeSource;

        /// <summary>
        /// The video tee.
        /// </summary>
        private TeeBlock _videoTee;

        /// <summary>
        /// The audio tee.
        /// </summary>
        private TeeBlock _audioTee;

        /// <summary>
        /// The video source.
        /// </summary>
        private VirtualVideoSourceBlock _videoSource;

        /// <summary>
        /// The audio source.
        /// </summary>
        private VirtualAudioSourceBlock _audioSource;

        /// <summary>
        /// The MP4 output.
        /// </summary>
        private MP4OutputBlock _mp4Output;

        /// <summary>
        /// Initializes a new instance of the <see cref="MainWindow"/> class.
        /// </summary>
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
                // We have to initialize the engine on start
                Title += "[FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";
                edFilename.Text = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp4");

                await CreateSourceEngineAsync();

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipelineSource.StartAsync())
                {
                    MessageBox.Show(this, "Failed to start the pipeline.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    await DestroyEnginesAsync();
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);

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
        /// Pipeline on error.
        /// </summary>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Debug.WriteLine(e.Message);
        }

        /// <summary>
        /// Create source engine async.
        /// </summary>
        private async Task CreateSourceEngineAsync()
        {
            _pipelineSource = new MediaBlocksPipeline(name: "SOURCE");
            _pipelineSource.OnError += Pipeline_OnError;
            
            // video
            _videoSource = new VirtualVideoSourceBlock(new VirtualVideoSourceSettings());
            
            var videoInfo = new VideoFrameInfoX(_videoSource.Settings.Width, _videoSource.Settings.Height, _videoSource.Settings.FrameRate);
            _videoBridgeSink = new BridgeVideoSinkBlock(new BridgeVideoSinkSettings(VIDEO_ID, videoInfo));
           
            _videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);
            
            _videoRenderer = new VideoRendererBlock(_pipelineSource, VideoView1) { IsSync = false };
            _videoRenderer.IsSync = false;

            _pipelineSource.Connect(_videoSource.Output, _videoTee.Input);
            _pipelineSource.Connect(_videoTee.Outputs[0], _videoBridgeSink.Input);
            _pipelineSource.Connect(_videoTee.Outputs[1], _videoRenderer.Input);

            // audio
            _audioSource = new VirtualAudioSourceBlock(new VirtualAudioSourceSettings());

            var audioInfo = new AudioInfoX(_audioSource.Settings.Format, _audioSource.Settings.SampleRate, _audioSource.Settings.Channels);
            _audioBridgeSink = new BridgeAudioSinkBlock(new BridgeAudioSinkSettings(AUDIO_ID, audioInfo));

            _audioTee = new TeeBlock(2, MediaBlockPadMediaType.Audio);

            _audioRenderer = new AudioRendererBlock() { IsSync = false };

            _pipelineSource.Connect(_audioSource.Output, _audioTee.Input);
            _pipelineSource.Connect(_audioTee.Outputs[0], _audioBridgeSink.Input);
            _pipelineSource.Connect(_audioTee.Outputs[1], _audioRenderer.Input);
        }

        /// <summary>
        /// Create file output engine.
        /// </summary>
        private void CreateFileOutputEngine()
        {
            _pipelineFileOutput = new MediaBlocksPipeline(name: "FILE_OUTPUT");
            _pipelineFileOutput.OnError += Pipeline_OnError;
            
            // video bridge source
            var videoInfo = new VideoFrameInfoX(_videoSource.Settings.Width, _videoSource.Settings.Height, _videoSource.Settings.FrameRate);
            _videoBridgeSource = new BridgeVideoSourceBlock(new BridgeVideoSourceSettings(VIDEO_ID, videoInfo));

            // audio bridge source
            var audioInfo = new AudioInfoX(_audioSource.Settings.Format, _audioSource.Settings.SampleRate, _audioSource.Settings.Channels);
            _audioBridgeSource = new BridgeAudioSourceBlock(new BridgeAudioSourceSettings(AUDIO_ID, audioInfo));

            // encoder
            _mp4Output = new MP4OutputBlock(new MP4SinkSettings(edFilename.Text), H264EncoderBlock.GetDefaultSettings(), AACEncoderBlock.GetDefaultSettings());

            _pipelineFileOutput.Connect(_videoBridgeSource.Output, _mp4Output.CreateNewInput(MediaBlockPadMediaType.Video));
            _pipelineFileOutput.Connect(_audioBridgeSource.Output, _mp4Output.CreateNewInput(MediaBlockPadMediaType.Audio));
        }

        /// <summary>
        /// Destroy file output engine async. EOS does not cross the bridge, so stop the recorder
        /// gracefully before disposing it to write the MP4's moov atom.
        /// </summary>
        private async Task DestroyFileOutputEngineAsync()
        {
            if (_pipelineFileOutput != null)
            {
                // A failed stop must not skip the disposals that follow it.
                try
                {
                    await _pipelineFileOutput.StopAsync();
                }
                catch (Exception ex)
                {
                    Trace.WriteLine(ex);
                }

                _pipelineFileOutput.OnError -= Pipeline_OnError;
                await _pipelineFileOutput.DisposeAsync();
                _pipelineFileOutput = null;
            }
        }

        /// <summary>
        /// Destroy engines async.
        /// </summary>
        private async Task DestroyEnginesAsync()
        {
            await DestroyFileOutputEngineAsync();

            if (_pipelineSource != null)
            {
                _pipelineSource.OnError -= Pipeline_OnError;
                await _pipelineSource.DisposeAsync();
                _pipelineSource = null;
            }
        }

        /// <summary>
        /// Handles the bt select file click event.
        /// </summary>
        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog();
            if (dialog.ShowDialog() == true)
            {
                edFilename.Text = dialog.FileName;
            }
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(edFilename.Text))
            {
                MessageBox.Show("Please specify the output file.");
                return;
            }

            await DestroyFileOutputEngineAsync();
            CreateFileOutputEngine();

            // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
            if (!await _pipelineFileOutput.StartAsync())
            {
                Debug.WriteLine("Failed to start the pipeline.");
                try { await _pipelineFileOutput.StopAsync(); _pipelineFileOutput.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                await DestroyFileOutputEngineAsync();
                return;
            }
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await DestroyFileOutputEngineAsync();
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

            // The Closing event does not await an async-void handler, so teardown would race with the
            // window tearing down. Cancel every close until teardown is done, then close for real.
            if (_teardownDone)
            {
                return;
            }

            e.Cancel = true;

            if (_closingHandled)
            {
                return;
            }

            _closingHandled = true;

            try
            {
                await DestroyEnginesAsync();
            }
            catch (Exception ex)
            {
                Trace.WriteLine(ex);
            }
            finally
            {
                try
                {
                    VisioForgeX.DestroySDK();
                }
                catch (Exception ex)
                {
                    Trace.WriteLine(ex);
                }

                _teardownDone = true;

                _ = Dispatcher.BeginInvoke(new Action(() => Close()));
            }
        }
    }
}
