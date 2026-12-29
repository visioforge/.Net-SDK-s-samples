using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.AudioEncoders;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEncoders;
using System.Diagnostics;

namespace WebRTC_WHIP_Streamer_Demo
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

        private AudioRendererBlock _audioRenderer;

        private MediaBlock _videoSource;

        private SystemAudioSourceBlock _audioSource;

        private WHIPSinkBlock _whipSink;

        private H264EncoderBlock _h264Encoder;

        private OPUSEncoderBlock _opusEncoder;

        private TeeBlock _videoTee;

        private TeeBlock _audioTee;

        private System.Timers.Timer _timer;

        public MainWindow()
        {
            InitializeComponent();
        }

        private void DeviceEnumerator_OnAudioSourceAdded(object sender, AudioCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioInput.Items.Add(e.DisplayName);
            });
        }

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

        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                mmLog.Text = mmLog.Text + e.Message + Environment.NewLine;
            }));
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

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

        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            try
            {
                var pipeline = _pipeline;
                if (pipeline == null)
                    return;

                try
                {
                    var position = await pipeline.Position_GetAsync();

                    Dispatcher.Invoke(() =>
                    {
                        lbTime.Text = position.ToString("hh\\:mm\\:ss");
                    });
                }
                catch (ObjectDisposedException)
                {
                    // Pipeline was disposed between null check and usage
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                mmLog.Clear();

                if (rbCameraSource.IsChecked == true && cbVideoInput.SelectedIndex < 0)
                {
                    MessageBox.Show(this, "Select video input device");
                    return;
                }

                btStart.IsEnabled = false;

                bool audioEnabled = cbAudioInput.SelectedIndex > 0;

                // video source
                if (rbCameraSource.IsChecked == true)
                {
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

                                if (double.TryParse(cbVideoFrameRate.Text, out double frameRate))
                                {
                                    videoSourceSettings.Format.FrameRate = new VideoFrameRate(frameRate);
                                }
                            }
                        }
                    }

                    _videoSource = new SystemVideoSourceBlock(videoSourceSettings);
                }
                else
                {
                    var screenSourceSettings = new ScreenCaptureD3D11SourceSettings() { Rectangle = new VisioForge.Core.Types.Rect(0, 0, 640, 480) };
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

                // video renderer (preview)
                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1) { IsSync = false };

                // audio renderer (preview)
                if (audioEnabled)
                {
                    _audioRenderer = new AudioRendererBlock() { IsSync = false };
                }

                // tee blocks for splitting source to preview + encoder
                _videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);

                if (audioEnabled)
                {
                    _audioTee = new TeeBlock(2, MediaBlockPadMediaType.Audio);
                }

                // connect sources to tees
                _pipeline.Connect(_videoSource.Output, _videoTee.Input);
                _pipeline.Connect(_videoTee.Outputs[0], _videoRenderer.Input);

                if (audioEnabled)
                {
                    _pipeline.Connect(_audioSource.Output, _audioTee.Input);
                    _pipeline.Connect(_audioTee.Outputs[0], _audioRenderer.Input);
                }

                // H264 encoder for video
                var h264Settings = new OpenH264EncoderSettings() { GOPSize = 30, ParseStream = false };
                _h264Encoder = new H264EncoderBlock(h264Settings);
                _pipeline.Connect(_videoTee.Outputs[1], _h264Encoder.Input);

                // Opus encoder for audio
                if (audioEnabled)
                {
                    _opusEncoder = new OPUSEncoderBlock(new OPUSEncoderSettings());
                    _pipeline.Connect(_audioTee.Outputs[1], _opusEncoder.Input);
                }

                // WHIP sink
                var whipSettings = new WHIPSinkSettings()
                {
                    Location = edWHIPEndpoint.Text
                };

                if (!string.IsNullOrEmpty(edAuthToken.Text))
                {
                    whipSettings.AuthToken = edAuthToken.Text;
                }

                if (!string.IsNullOrEmpty(edStunServer.Text))
                {
                    whipSettings.StunServer = edStunServer.Text;
                }

                _whipSink = new WHIPSinkBlock(whipSettings);

                _pipeline.Connect(_h264Encoder.Output, _whipSink.CreateNewInput(MediaBlockPadMediaType.Video));

                if (audioEnabled)
                {
                    _pipeline.Connect(_opusEncoder.Output, _whipSink.CreateNewInput(MediaBlockPadMediaType.Audio));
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

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                btStop.IsEnabled = false;
                _timer?.Stop();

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

        private async void cbVideoFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                cbVideoFrameRate.Items.Clear();

                if (cbVideoInput.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
                {
                    var deviceName = cbVideoInput.Text;
                    var format = (string)e.AddedItems[0];
                    if (!string.IsNullOrEmpty(deviceName) && !string.IsNullOrEmpty(format))
                    {
                        var device = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
                        if (device != null)
                        {
                            var formatItem = device.VideoFormats.FirstOrDefault(x => x.Name == format);
                            if (formatItem != null)
                            {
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
    }
}
