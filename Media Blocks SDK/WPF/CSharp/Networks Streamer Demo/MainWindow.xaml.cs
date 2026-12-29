using System;
using System.IO;
using System.Linq;
using System.Security.Policy;
using System.Windows;
using System.Windows.Controls;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.AWS;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AudioEncoders;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEncoders;
using System.Diagnostics;

namespace Networks_Streamer_Demo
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

        private const string RTSP_URL = "rtsp://127.0.0.1:7777/live";

        private MediaBlocksPipeline _pipeline;

        private VideoRendererBlock _videoRenderer;

        private AudioRendererBlock _audioRenderer;

        private MediaBlock _videoSource;

        private SystemAudioSourceBlock _audioSource;

        private YouTubeSinkBlock _youtubeSink;
        
        private FacebookLiveSinkBlock _facebookSink;

        private AWSS3SinkBlock _awsS3Sink;

        private MP4SinkBlock _mp4Sink;

        private HTTPMJPEGLiveSinkBlock _mjpegSink;

        private HLSSinkBlock _hlsSink;

        private SRTMPEGTSSinkBlock _srtSink;

        private RTSPServerBlock _rtspSink;

        private WHIPSinkBlock _whipSink;

        private H264EncoderBlock _h264Encoder;

        private NDISinkBlock _ndiSink;

        private TeeBlock _videoTee;

        private TeeBlock _audioTee;

        private AACEncoderBlock _aacEncoder;

        private OPUSEncoderBlock _opusEncoder;

        private System.Timers.Timer _timer;

        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Device enumerator on audio source added.
        /// </summary>
        private void DeviceEnumerator_OnAudioSourceAdded(object sender, AudioCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioInput.Items.Add(e.DisplayName);
            });
        }

        /// <summary>
        /// Device enumerator on video source added.
        /// </summary>
        private void DeviceEnumerator_OnVideoSourceAdded(object sender, VideoCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbVideoInput.Items.Add(e.DisplayName);

                if (cbVideoInput.Items.Count == 1)
                {
                    cbVideoInput.SelectedIndex = 0;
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
                mmLog.Text = mmLog.Text + e.Message + Environment.NewLine;
            }));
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

                DeviceEnumerator.Shared.OnVideoSourceAdded += DeviceEnumerator_OnVideoSourceAdded;
                DeviceEnumerator.Shared.OnAudioSourceAdded += DeviceEnumerator_OnAudioSourceAdded;

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                _pipeline = new MediaBlocksPipeline();
                _pipeline.OnError += Pipeline_OnError;

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                cbAudioInput.Items.Add("None");
                cbAudioInput.SelectedIndex = 0;

                await DeviceEnumerator.Shared.StartVideoSourceMonitorAsync();
                await DeviceEnumerator.Shared.StartAudioSourceMonitorAsync();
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
        /// Timer elapsed.
        /// </summary>
        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            try
            {
                var position = await _pipeline.Position_GetAsync();

                Dispatcher.Invoke(() =>
                {
                    lbTime.Text = position.ToString("hh\\:mm\\:ss");
                });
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
                mmLog.Clear();

                // The RTSP server needs an absolute rtsp:// URL with a host, and both a user name and a password when the URL has credentials.
                Uri rtspUri = null;
                if (cbPlatform.SelectedIndex == 7
                    && (!Uri.TryCreate(edStreamingKey.Text, UriKind.Absolute, out rtspUri)
                        || !string.Equals(rtspUri.Scheme, "rtsp", StringComparison.OrdinalIgnoreCase)
                        || string.IsNullOrEmpty(rtspUri.Host)
                        || (rtspUri.UserInfo.Length > 0
                            && (rtspUri.UserInfo.IndexOf(':') < 1 || rtspUri.UserInfo.IndexOf(':') == rtspUri.UserInfo.Length - 1))))
                {
                    mmLog.Text = "Invalid RTSP URL. Use rtsp://host:port/live or rtsp://user:password@host:port/live.";
                    return;
                }

                if (cbVideoInput.SelectedIndex < 0)
                {
                    MessageBox.Show(this, "Select video input device");
                    return;
                }

                btStart.IsEnabled = false;

                bool audioEnabled = cbAudioInput.SelectedIndex > 0;

                // video source
                if (rbCameraSource.IsChecked == true)
                {
                    // camera source
                    VideoCaptureDeviceSourceSettings videoSourceSettings = null;

                    var deviceName = cbVideoInput.Text;
                    var format = cbVideoFormat.Text;
                    if (!string.IsNullOrEmpty(deviceName) && !string.IsNullOrEmpty(format))
                    {
                        var device = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
                        if (device != null)
                        {
                            var formatItem = device.VideoFormats.FirstOrDefault(x => x.Name == format);
                            if (formatItem != null)
                            {
                                videoSourceSettings = new VideoCaptureDeviceSourceSettings(device)
                                {
                                    Format = formatItem.ToFormat()
                                };

                                if (!string.IsNullOrEmpty(cbVideoFrameRate.Text))
                                {
                                    videoSourceSettings.Format.FrameRate = new VideoFrameRate(Convert.ToDouble(cbVideoFrameRate.Text));
                                }
                            }
                        }
                    }

                    _videoSource = new SystemVideoSourceBlock(videoSourceSettings);
                }
                else
                {
                    // screen source
                    var screenSourceSettings = new ScreenCaptureD3D11SourceSettings() { Rectangle = new VisioForge.Core.Types.Rect(0, 0 , 640, 480) };   
                    _videoSource = new ScreenSourceBlock(screenSourceSettings);                
                }

                // audio source
                if (audioEnabled)
                {
                    IAudioCaptureDeviceSourceSettings audioSourceSettings = null;

                    var deviceName = cbAudioInput.Text;
                    var format = cbAudioFormat.Text;
                    if (!string.IsNullOrEmpty(deviceName))
                    {
                        var device = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
                        if (device != null)
                        {
                            var formatItem = device.Formats.FirstOrDefault(x => x.Name == format);
                            if (formatItem != null)
                            {
                                audioSourceSettings = device.CreateSourceSettings(formatItem.ToFormat());
                            }
                        }
                    }

                    _audioSource = new SystemAudioSourceBlock(audioSourceSettings);
                }

                // video renderer
                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1) { IsSync = false };

                // audio renderer
                if (audioEnabled)
                {
                    _audioRenderer = new AudioRendererBlock() { IsSync = false };
                }

                // capture
                _videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);

                if (audioEnabled)
                {
                    _audioTee = new TeeBlock(2, MediaBlockPadMediaType.Audio);
                }

                // connect inputs
                _pipeline.Connect(_videoSource.Output, _videoTee.Input);
                _pipeline.Connect(_videoTee.Outputs[0], _videoRenderer.Input);

                if (audioEnabled)
                {
                    _pipeline.Connect(_audioSource.Output, _audioTee.Input);
                    _pipeline.Connect(_audioTee.Outputs[0], _audioRenderer.Input);
                }

                // MJPEG
                if (cbPlatform.SelectedIndex == 3)
                {
                    _mjpegSink = new HTTPMJPEGLiveSinkBlock(8090);
                    _pipeline.Connect(_videoTee.Outputs[1], _mjpegSink.Input);
                    edStreamingKey.Text = "IMG tag URL is http://127.0.0.1:8090";
                }
                // NDI
                else if (cbPlatform.SelectedIndex == 6)
                {
                    _ndiSink = new NDISinkBlock(edStreamingKey.Text);
                    _pipeline.Connect(_videoTee.Outputs[1], _ndiSink.CreateNewInput(MediaBlockPadMediaType.Video));

                    if (audioEnabled)
                    {
                        _pipeline.Connect(_audioTee.Outputs[1], _ndiSink.CreateNewInput(MediaBlockPadMediaType.Audio));
                    }
                }
                // RTSP
                else if (cbPlatform.SelectedIndex == 7)
                {
                    IVideoEncoder videoEncoder = new OpenH264EncoderSettings();
                    IAudioEncoder audioEncoder = null;
                    if (audioEnabled)
                    {
                        audioEncoder = new AVENCAACEncoderSettings();
                    }

                    _rtspSink = new RTSPServerBlock(new RTSPServerSettings(rtspUri, videoEncoder, audioEncoder));
                    _pipeline.Connect(_videoTee.Outputs[1], _rtspSink.VideoInput);

                    if (audioEnabled)
                    {
                        _pipeline.Connect(_audioTee.Outputs[1], _rtspSink.AudioInput);
                    }
                }
                // WebRTC WHIP (requires H264 + Opus)
                else if (cbPlatform.SelectedIndex == 8)
                {
                    var h264Settings = new OpenH264EncoderSettings() { GOPSize = 10, ParseStream = false };
                    _h264Encoder = new H264EncoderBlock(h264Settings);
                    _pipeline.Connect(_videoTee.Outputs[1], _h264Encoder.Input);

                    var whipSettings = new WHIPSinkSettings()
                    {
                        Location = edStreamingKey.Text
                    };

                    _whipSink = new WHIPSinkBlock(whipSettings);
                    _pipeline.Connect(_h264Encoder.Output, _whipSink.CreateNewInput(MediaBlockPadMediaType.Video));

                    if (audioEnabled)
                    {
                        _opusEncoder = new OPUSEncoderBlock(new OPUSEncoderSettings());
                        _pipeline.Connect(_audioTee.Outputs[1], _opusEncoder.Input);
                        _pipeline.Connect(_opusEncoder.Output, _whipSink.CreateNewInput(MediaBlockPadMediaType.Audio));
                    }
                }
                // Streaming with H264/AAC encoders
                else
                {
                    // Create H264 encoder
                    var h264Settings = new OpenH264EncoderSettings() { GOPSize = 10 };
                    _h264Encoder = new H264EncoderBlock(h264Settings);

                    if (audioEnabled)
                    {
                        // Create AAC encoder
                        _aacEncoder = new AACEncoderBlock(new AVENCAACEncoderSettings());
                    }

                    _pipeline.Connect(_videoTee.Outputs[1], _h264Encoder.Input);

                    if (audioEnabled)
                    {
                        _pipeline.Connect(_audioTee.Outputs[1], _aacEncoder.Input);
                    }

                    // YouTube
                    if (cbPlatform.SelectedIndex == 0)
                    {
                        _youtubeSink = new YouTubeSinkBlock(new YouTubeSinkSettings(edStreamingKey.Text));
                        _pipeline.Connect(_h264Encoder.Output, _youtubeSink.CreateNewInput(MediaBlockPadMediaType.Video));

                        if (audioEnabled)
                        {
                            _pipeline.Connect(_aacEncoder.Output, _youtubeSink.CreateNewInput(MediaBlockPadMediaType.Audio));
                        }
                    }
                    // Facebook Live
                    else if (cbPlatform.SelectedIndex == 1)
                    {
                        _facebookSink = new FacebookLiveSinkBlock(new FacebookLiveSinkSettings(edStreamingKey.Text));
                        _pipeline.Connect(_h264Encoder.Output, _facebookSink.CreateNewInput(MediaBlockPadMediaType.Video));

                        if (audioEnabled)
                        {
                            _pipeline.Connect(_aacEncoder.Output, _facebookSink.CreateNewInput(MediaBlockPadMediaType.Audio));
                        }
                    }
                    // HLS
                    else if (cbPlatform.SelectedIndex == 2)
                    {
                        const string URL = "http://localhost:8088/";
                        string serverPath = AppContext.BaseDirectory;
                        var hlsSettings = new HLSSinkSettings
                        {
                            Location = Path.Combine(serverPath, "segment_%05d.ts"),
                            MaxFiles = 10,
                            PlaylistLength = 5,
                            PlaylistLocation = Path.Combine(serverPath, "playlist.m3u8"),
                            PlaylistRoot = URL,
                            SendKeyframeRequests = true,
                            TargetDuration = TimeSpan.FromSeconds(5),
                            Custom_HTTP_Server_Enabled = true,
                            Custom_HTTP_Server_Port = 8088
                        };

                        _hlsSink = new HLSSinkBlock(hlsSettings);
                        _pipeline.Connect(_h264Encoder.Output, _hlsSink.CreateNewInput(MediaBlockPadMediaType.Video));

                        if (audioEnabled)
                        {
                            _pipeline.Connect(_aacEncoder.Output, _hlsSink.CreateNewInput(MediaBlockPadMediaType.Audio));
                        }

                        MessageBox.Show($"Open {URL} in your browser to see HLS stream. Open {URL}playlist.m3u8 in VLC or other player.");
                    }
                    // AWS S3
                    else if (cbPlatform.SelectedIndex == 4)
                    {
                        // mux into MP4 stream
                        var mp4Settings = new MP4SinkSettings() { MuxOnly = true };
                        _mp4Sink = new MP4SinkBlock(mp4Settings);

                        _pipeline.Connect(_h264Encoder.Output, _mp4Sink.CreateNewInput(MediaBlockPadMediaType.Video));

                        if (audioEnabled)
                        {
                            _pipeline.Connect(_aacEncoder.Output, _mp4Sink.CreateNewInput(MediaBlockPadMediaType.Audio));
                        }

                        // S3 sink
                        var s3settings = new AWSS3SinkSettings();
                        s3settings.Region = "us-west-2";
                        s3settings.ContentType = "video/mp4";
                        s3settings.Uri = "s3://us-west-2/my-bucket-name/output.mp4";

                        s3settings.AccessKey = "#####";
                        s3settings.SecretAccessKey = "#####";

                        _awsS3Sink = new AWSS3SinkBlock(s3settings);

                        // connect
                        _pipeline.Connect(_mp4Sink.Output, _awsS3Sink.Input);
                    }
                    // SRT
                    else if (cbPlatform.SelectedIndex == 5)
                    {
                        _srtSink = new SRTMPEGTSSinkBlock(new SRTSinkSettings() { Uri = edStreamingKey.Text });
                        _pipeline.Connect(_h264Encoder.Output, _srtSink.CreateNewInput(MediaBlockPadMediaType.Video));

                        if (audioEnabled)
                        {
                            _pipeline.Connect(_aacEncoder.Output, _srtSink.CreateNewInput(MediaBlockPadMediaType.Audio));
                        }
                    }
                }

                // start
                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    mmLog.Text += "Failed to start the pipeline." + Environment.NewLine;
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    btStart.IsEnabled = true; btStop.IsEnabled = false;
                    return;
                }

                _timer.Start();
                btStop.IsEnabled = true;
            }
            catch (Exception ex)
            {
                btStart.IsEnabled = true; btStop.IsEnabled = false;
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
                btStop.IsEnabled = false;
                _timer.Stop();

                await _pipeline?.StopAsync();

                _pipeline?.ClearBlocks();

                VideoView1.CallRefresh();

                btStart.IsEnabled = true;
            }
            catch (Exception ex)
            {
                btStart.IsEnabled = true; btStop.IsEnabled = true;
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
        /// Cb video input selection changed.
        /// </summary>
        private async void cbVideoInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (cbVideoInput.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
                {
                    var deviceName = (string)e.AddedItems[0];

                    if (!string.IsNullOrEmpty(deviceName))
                    {
                        cbVideoFormat.Items.Clear();

                        var device = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
                        if (device != null)
                        {
                            foreach (var item in device.VideoFormats)
                            {
                                cbVideoFormat.Items.Add(item.Name);
                            }

                            if (cbVideoFormat.Items.Count > 0)
                            {
                                cbVideoFormat.SelectedIndex = 0;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Cb video format selection changed.
        /// </summary>
        private async void cbVideoFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                cbVideoFrameRate.Items.Clear();

                if (cbVideoInput.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
                {
                    var deviceName = cbVideoInput.SelectedValue.ToString();
                    var format = (string)e.AddedItems[0];
                    if (!string.IsNullOrEmpty(deviceName) && !string.IsNullOrEmpty(format))
                    {
                        var device = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
                        if (device != null)
                        {
                            var formatItem = device.VideoFormats.FirstOrDefault(x => x.Name == format);
                            if (formatItem != null)
                            {
                                // build int range from tuple (min, max)    
                                var frameRateList = formatItem.GetFrameRateRangeAsStringList();
                                foreach (var item in frameRateList)
                                {
                                    cbVideoFrameRate.Items.Add(item);
                                }

                                if (cbVideoFrameRate.Items.Count > 0)
                                {
                                    cbVideoFrameRate.SelectedIndex = 0;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Cb audio input selection changed.
        /// </summary>
        private async void cbAudioInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                cbAudioFormat.Items.Clear();

                if (cbAudioInput.SelectedIndex > 0 && e != null && e.AddedItems.Count > 0)
                {
                    var deviceName = (string)e.AddedItems[0];
                    if (!string.IsNullOrEmpty(deviceName))
                    {
                        var device = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
                        if (device != null)
                        {
                            foreach (var format in device.Formats)
                            {
                                cbAudioFormat.Items.Add(format.Name);
                            }

                            if (cbAudioFormat.Items.Count > 0)
                            {
                                cbAudioFormat.SelectedIndex = 0;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Cb platform selection changed.
        /// </summary>
        private void cbPlatform_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (edStreamingKey == null)
            {
                return;
            }

            switch (cbPlatform.SelectedIndex)
            {
                case 0:
                    edStreamingKey.Text = "YouTube streaming key";
                    break;
                case 1:
                    edStreamingKey.Text = "Facebook streaming key";
                    break;
                case 2:
                    edStreamingKey.Text = "HLS URL";
                    break;
                case 3:
                    edStreamingKey.Text = "";
                    break;
                case 4:
                    edStreamingKey.Text = "AWS S3 URL";
                    break;
                case 5:
                    edStreamingKey.Text = "srt://192.168.1.45:8890?streamid=publish:testxxx";
                    break;
                case 6:
                    edStreamingKey.Text = "NDI name";
                    break;
                case 7:
                    edStreamingKey.Text = RTSP_URL;
                    break;
                case 8:
                    edStreamingKey.Text = "http://localhost:8889/stream/whip";
                    break;
            }
        }
    }
}
