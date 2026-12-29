using System;
using System.Linq;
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
using VisioForge.Core.MediaBlocks;
using VisioForge.Core;
using System.Diagnostics;
using VisioForge.Core.Types.Events;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Bridge;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.X.Bridge;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.Output;
using System.Threading.Tasks;

namespace Bridge_Source_Switch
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
        /// The video width.
        /// </summary>
        private const int VIDEO_WIDTH = 1280;

        /// <summary>
        /// The video height.
        /// </summary>
        private const int VIDEO_HEIGHT = 720;

        /// <summary>
        /// The video frame rate.
        /// </summary>
        private readonly VideoFrameRate VIDEO_FRAME_RATE = VideoFrameRate.FPS_25;


        /// <summary>
        /// The audio ID.
        /// </summary>
        private const string AUDIO_ID = "audio_pair";

        /// <summary>
        /// The audio channels.
        /// </summary>
        private const int AUDIO_CHANNELS = 2;

        /// <summary>
        /// The audio sample rate.
        /// </summary>
        private const int AUDIO_SAMPLE_RATE = 44100;

        /// <summary>
        /// The audio format.
        /// </summary>
        private const AudioFormatX AUDIO_FORMAT = AudioFormatX.S16LE;


        /// <summary>
        /// The pipeline source 1.
        /// </summary>
        private MediaBlocksPipeline _pipelineSource1;

        /// <summary>
        /// The video source 1.
        /// </summary>
        private VirtualVideoSourceBlock _videoSource1;

        /// <summary>
        /// The video bridge sink 1.
        /// </summary>
        private BridgeVideoSinkBlock _videoBridgeSink1;

        /// <summary>
        /// The audio source 1.
        /// </summary>
        private VirtualAudioSourceBlock _audioSource1;

        /// <summary>
        /// The audio bridge sink 1.
        /// </summary>
        private BridgeAudioSinkBlock _audioBridgeSink1;


        /// <summary>
        /// The pipeline source 2.
        /// </summary>
        private MediaBlocksPipeline _pipelineSource2;

        /// <summary>
        /// The video source 2.
        /// </summary>
        private VirtualVideoSourceBlock _videoSource2;

        /// <summary>
        /// The video bridge sink 2.
        /// </summary>
        private BridgeVideoSinkBlock _videoBridgeSink2;

        /// <summary>
        /// The audio source 2.
        /// </summary>
        private VirtualAudioSourceBlock _audioSource2;

        /// <summary>
        /// The audio bridge sink 2.
        /// </summary>
        private BridgeAudioSinkBlock _audioBridgeSink2;


        /// <summary>
        /// The main pipeline.
        /// </summary>
        private MediaBlocksPipeline _pipelineMain;

        /// <summary>
        /// The video renderer.
        /// </summary>
        private VideoRendererBlock _videoRenderer;

        /// <summary>
        /// The video bridge source.
        /// </summary>
        private BridgeVideoSourceBlock _videoBridgeSource;

        /// <summary>
        /// The audio renderer.
        /// </summary>
        private MediaBlock _audioRenderer;

        /// <summary>
        /// The audio bridge source.
        /// </summary>
        private BridgeAudioSourceBlock _audioBridgeSource;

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

                var audioOutputs = await AudioRendererBlock.GetDevicesAsync(AudioOutputDeviceAPI.DirectSound);
                foreach (var audioOutput in audioOutputs)
                {
                    cbAudioOutput.Items.Add(audioOutput.Name);
                }

                if (audioOutputs.Length > 0)
                {
                    cbAudioOutput.SelectedIndex = 0;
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
        /// Add sources.
        /// </summary>
        private void AddSources()
        {
            // Source 1
            _pipelineSource1 = new MediaBlocksPipeline("pipeline-src1");
            _pipelineSource1.OnError += Pipeline_OnError;

            _videoSource1 = new VirtualVideoSourceBlock(VIDEO_WIDTH, VIDEO_HEIGHT, VIDEO_FRAME_RATE);
            _videoBridgeSink1 = new BridgeVideoSinkBlock(
                new BridgeVideoSinkSettings(VIDEO_ID, new VideoFrameInfoX(VIDEO_WIDTH, VIDEO_HEIGHT, VIDEO_FRAME_RATE)));
            _pipelineSource1.Connect(_videoSource1, _videoBridgeSink1);

            _audioSource1 = new VirtualAudioSourceBlock(new VirtualAudioSourceSettings(VirtualAudioSourceSettingsWave.Sine, AUDIO_SAMPLE_RATE, AUDIO_CHANNELS, AUDIO_FORMAT));
            _audioBridgeSink1 = new BridgeAudioSinkBlock(
                new BridgeAudioSinkSettings(AUDIO_ID, new AudioInfoX(AUDIO_FORMAT, AUDIO_SAMPLE_RATE, AUDIO_CHANNELS)));
            _pipelineSource1.Connect(_audioSource1, _audioBridgeSink1);

            // Source 2
            _pipelineSource2 = new MediaBlocksPipeline("pipeline-src2");
            _pipelineSource2.OnError += Pipeline_OnError;
            _videoSource2 = new VirtualVideoSourceBlock(VIDEO_WIDTH, VIDEO_HEIGHT, VIDEO_FRAME_RATE);
            _videoSource2.Settings.Pattern = VisioForge.Core.Types.X.Sources.VirtualVideoSourcePattern.Ball;
            _videoBridgeSink2 = new BridgeVideoSinkBlock(
                new BridgeVideoSinkSettings(VIDEO_ID, new VideoFrameInfoX(VIDEO_WIDTH, VIDEO_HEIGHT, VIDEO_FRAME_RATE)));
            _pipelineSource2.Connect(_videoSource2, _videoBridgeSink2);

            _audioSource2 = new VirtualAudioSourceBlock(new VirtualAudioSourceSettings(VirtualAudioSourceSettingsWave.Sine, AUDIO_SAMPLE_RATE, AUDIO_CHANNELS, AUDIO_FORMAT));
            _audioSource2.Settings.Wave = VirtualAudioSourceSettingsWave.Ticks;
            _audioBridgeSink2 = new BridgeAudioSinkBlock(
                new BridgeAudioSinkSettings(AUDIO_ID, new AudioInfoX(AUDIO_FORMAT, AUDIO_SAMPLE_RATE, AUDIO_CHANNELS)));
            _pipelineSource2.Connect(_audioSource2, _audioBridgeSink2);
        }

        /// <summary>
        /// Add main pipeline async.
        /// </summary>
        private async Task AddMainPipelineAsync()
        {
            _pipelineMain = new MediaBlocksPipeline("pipeline-main");
            _pipelineMain.OnError += Pipeline_OnError;
            _videoBridgeSource = new BridgeVideoSourceBlock(
                new BridgeVideoSourceSettings(VIDEO_ID, new VideoFrameInfoX(VIDEO_WIDTH, VIDEO_HEIGHT, VIDEO_FRAME_RATE)));
            _videoRenderer = new VideoRendererBlock(_pipelineMain, VideoView1) { IsSync = false };
            _pipelineMain.Connect(_videoBridgeSource, _videoRenderer);

            // No audio output device: the main pipeline takes the video only.
            _audioBridgeSource = null;
            _audioRenderer = null;
            var audioOutputDevice = (await AudioRendererBlock.GetDevicesAsync(AudioOutputDeviceAPI.DirectSound)).ElementAtOrDefault(cbAudioOutput.SelectedIndex);
            if (audioOutputDevice != null)
            {
                _audioBridgeSource = new BridgeAudioSourceBlock(
                    new BridgeAudioSourceSettings(AUDIO_ID, new AudioInfoX(AUDIO_FORMAT, AUDIO_SAMPLE_RATE, AUDIO_CHANNELS)));
                _audioRenderer = new AudioRendererBlock(audioOutputDevice);
                _pipelineMain.Connect(_audioBridgeSource, _audioRenderer);
            }
        }

        /// <summary>
        /// Destroy engines async.
        /// </summary>
        private async Task DestroyEnginesAsync()
        {
            if (_pipelineSource1 != null)
            {
                _pipelineSource1.OnError -= Pipeline_OnError;
                await _pipelineSource1.DisposeAsync();
                _pipelineSource1 = null;
            }

            if (_pipelineSource2 != null)
            {
                _pipelineSource2.OnError -= Pipeline_OnError;
                await _pipelineSource2.DisposeAsync();
                _pipelineSource2 = null;
            }

            if (_pipelineMain != null)
            {
                _pipelineMain.OnError -= Pipeline_OnError;
                await _pipelineMain.DisposeAsync();
                _pipelineMain = null;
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

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            btStart.IsEnabled = false;

            AddSources();
            await AddMainPipelineAsync();

            // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
            if (!await _pipelineSource1.StartAsync())
            {
                Debug.WriteLine("Failed to start the pipeline.");
                try { await _pipelineSource1.StopAsync(); _pipelineSource1.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                await DestroyEnginesAsync();
                btStart.IsEnabled = true;
                return;
            }

            if (!await _pipelineMain.StartAsync())
            {
                Debug.WriteLine("Failed to start the pipeline.");
                try { await _pipelineMain.StopAsync(); _pipelineMain.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                await DestroyEnginesAsync();
                btStart.IsEnabled = true;
                return;
            }
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await DestroyEnginesAsync();
            btStart.IsEnabled = true;
        }

        /// <summary>
        /// Handles the bt switch click event.
        /// </summary>
        private async void btSwitch_Click(object sender, RoutedEventArgs e)
        {
            btSwitch.IsEnabled = false;

            if (_pipelineSource1.State == PlaybackState.Play)
            {
                await _pipelineSource1.StopAsync();

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipelineSource2.StartAsync())
                {
                    Debug.WriteLine("Failed to start the pipeline.");
                    try { await _pipelineSource2.StopAsync(); _pipelineSource2.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    if (!await _pipelineSource1.StartAsync())
                    {
                        Debug.WriteLine("Failed to start the pipeline.");
                        try { await _pipelineSource1.StopAsync(); _pipelineSource1.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    }

                    btSwitch.IsEnabled = true;
                    return;
                }
            }
            else
            {
                await _pipelineSource2.StopAsync();

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipelineSource1.StartAsync())
                {
                    Debug.WriteLine("Failed to start the pipeline.");
                    try { await _pipelineSource1.StopAsync(); _pipelineSource1.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    if (!await _pipelineSource2.StartAsync())
                    {
                        Debug.WriteLine("Failed to start the pipeline.");
                        try { await _pipelineSource2.StopAsync(); _pipelineSource2.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    }

                    btSwitch.IsEnabled = true;
                    return;
                }
            }

            btSwitch.IsEnabled = true;
        }
    }
}