using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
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
using VisioForge.Core.Types.Output;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.AudioEncoders;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEncoders;
using System.Diagnostics;
using System.IO;

namespace MediaBlocks_Simple_Video_Capture_Demo_WPF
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

        /// <summary>
        /// The pipeline.
        /// </summary>
        private MediaBlocksPipeline _pipeline;

        /// <summary>
        /// The video renderer.
        /// </summary>
        private VideoRendererBlock _videoRenderer;

        /// <summary>
        /// The audio renderer.
        /// </summary>
        private AudioRendererBlock _audioRenderer;

        /// <summary>
        /// The video source.
        /// </summary>
        private SystemVideoSourceBlock _videoSource;

        /// <summary>
        /// The selected video capture device.
        /// </summary>
        private VideoCaptureDeviceInfo _videoDevice;

        /// <summary>
        /// The HD format and frame rate the demo starts with, picked by the SDK.
        /// </summary>
        private string _defaultVideoFormat;

        private VideoFrameRate _defaultVideoFrameRate;

        /// <summary>
        /// The audio source.
        /// </summary>
        private SystemAudioSourceBlock _audioSource;

        /// <summary>
        /// The muxer.
        /// </summary>
        private MediaBlock _muxer;

        /// <summary>
        /// The video encoder.
        /// </summary>
        private MediaBlock _videoEncoder;

        /// <summary>
        /// The video tee.
        /// </summary>
        private TeeBlock _videoTee;

        /// <summary>
        /// The audio tee.
        /// </summary>
        private TeeBlock _audioTee;

        /// <summary>
        /// The audio encoder.
        /// </summary>
        private MediaBlock _audioEncoder;

        /// <summary>
        /// The timer.
        /// </summary>
        private System.Timers.Timer _timer;

        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Device enumerator on audio sink added.
        /// </summary>
        private void DeviceEnumerator_OnAudioSinkAdded(object sender, AudioOutputDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioOutput.Items.Add(e.DisplayName);

                if (cbAudioOutput.Items.Count == 1)
                {
                    cbAudioOutput.SelectedIndex = 0;
                }
            });
        }

        /// <summary>
        /// Device enumerator on audio source added.
        /// </summary>
        private void DeviceEnumerator_OnAudioSourceAdded(object sender, AudioCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioInput.Items.Add(e.DisplayName);

                if (cbAudioInput.Items.Count == 1)
                {
                    cbAudioInput.SelectedIndex = 0;
                }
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
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                DeviceEnumerator.Shared.OnVideoSourceAdded += DeviceEnumerator_OnVideoSourceAdded;
                DeviceEnumerator.Shared.OnAudioSourceAdded += DeviceEnumerator_OnAudioSourceAdded;
                DeviceEnumerator.Shared.OnAudioSinkAdded += DeviceEnumerator_OnAudioSinkAdded;

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                _pipeline = new MediaBlocksPipeline();
                _pipeline.OnError += Pipeline_OnError;

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                await DeviceEnumerator.Shared.StartVideoSourceMonitorAsync();
                await DeviceEnumerator.Shared.StartAudioSourceMonitorAsync();
                await DeviceEnumerator.Shared.StartAudioSinkMonitorAsync();

                edFilename.Text = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp4");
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
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _pipeline.Debug_Mode = cbDebugMode.IsChecked == true;
                _pipeline.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

                bool capture = cbOutputFormat.SelectedIndex > 0;

                mmLog.Clear();

                if (cbVideoInput.SelectedIndex < 0)
                {
                    MessageBox.Show(this, "Select video input device");
                    return;
                }

                btStart.IsEnabled = false;

                // video source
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
                                videoSourceSettings.Format.FrameRate = new VideoFrameRate(Convert.ToDouble(cbVideoFrameRate.Text, CultureInfo.InvariantCulture));
                            }
                        }
                    }
                }

                _videoSource = new SystemVideoSourceBlock(videoSourceSettings);

                // audio source
                IAudioCaptureDeviceSourceSettings audioSourceSettings = null;

                deviceName = cbAudioInput.Text;
                format = cbAudioFormat.Text;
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

                // video renderer
                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1) { IsSync = false };

                // audio renderer; no audio output device: the sound is not played
                var audioOutputDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync()).FirstOrDefault(device => device.DisplayName == cbAudioOutput.Text);
                _audioRenderer = audioOutputDevice != null ? new AudioRendererBlock(audioOutputDevice) { IsSync = false } : null;

                // capture
                if (capture)
                {
                    _videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                    _audioTee = new TeeBlock(2, MediaBlockPadMediaType.Audio);

                    switch (cbOutputFormat.SelectedIndex)
                    {
                        case 1: // MP4
                            _muxer = new MP4SinkBlock(new MP4SinkSettings(edFilename.Text));
                            _videoEncoder = new H264EncoderBlock();
                            _audioEncoder = new AACEncoderBlock();
                            break;
                        case 2: // MPEG-TS
                            _muxer = new MPEGTSSinkBlock(new MPEGTSSinkSettings(edFilename.Text));
                            _videoEncoder = new H264EncoderBlock();
                            _audioEncoder = new AACEncoderBlock();
                            break;
                        case 3: // WebM
                            _muxer = new WebMSinkBlock(new WebMSinkSettings(edFilename.Text));
                            _videoEncoder = new VPXEncoderBlock(new VP8EncoderSettings());
                            _audioEncoder = new VorbisEncoderBlock(new VorbisEncoderSettings());
                            break;
                        default:
                            break;
                    }
                }

                // connect all
                if (capture)
                {
                    _pipeline.Connect(_videoSource.Output, _videoTee.Input);
                    _pipeline.Connect(_videoTee.Outputs[0], _videoRenderer.Input);
                    _pipeline.Connect(_videoTee.Outputs[1], _videoEncoder.Input);
                    _pipeline.Connect(_videoEncoder.Output, (_muxer as IMediaBlockDynamicInputs).CreateNewInput(MediaBlockPadMediaType.Video));

                    _pipeline.Connect(_audioSource.Output, _audioTee.Input);
                    if (_audioRenderer != null)
                    {
                        _pipeline.Connect(_audioTee.Outputs[0], _audioRenderer.Input);
                    }

                    _pipeline.Connect(_audioTee.Outputs[1], _audioEncoder.Input);
                    _pipeline.Connect(_audioEncoder.Output, (_muxer as IMediaBlockDynamicInputs).CreateNewInput(MediaBlockPadMediaType.Audio));
                }
                else
                {
                    // Preview without an audio output device leaves the audio source out of the pipeline.
                    if (_audioRenderer != null)
                    {
                        _pipeline.Connect(_audioSource.Output, _audioRenderer.Input);
                    }

                    _pipeline.Connect(_videoSource.Output, _videoRenderer.Input);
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
        /// Handles the bt select file click event.
        /// </summary>
        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog();
            dialog.Filter = "MP4 files (*.mp4)|*.mp4|WebM files (*.webm)|*.mp4|All files (*.*)|*.*";
            if (dialog.ShowDialog() == true)
            {
                edFilename.Text = dialog.FileName;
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
        /// Handles the bt pause click event.
        /// </summary>
        private async void btPause_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await _pipeline.PauseAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt resume click event.
        /// </summary>
        private async void btResume_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await _pipeline.ResumeAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        private void btSaveDiagram_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                FileName = "pipeline_diagram.png",
                Filter = "PNG Image|*.png"
            };

            if (dlg.ShowDialog() == true)
            {
                using (var image = _pipeline.GetDiagramAsImage())
                {
                    if (image != null)
                    {
                        using (var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100))
                        {
                            using (var stream = File.Create(dlg.FileName))
                            {
                                data.SaveTo(stream);
                            }
                        }
                    }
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
                _ = Dispatcher.BeginInvoke(new System.Action(Close));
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

                        _videoDevice = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(x => x.DisplayName == deviceName);
                        if (_videoDevice != null)
                        {
                            var formatItem = _videoDevice.GetHDOrAnyVideoFormatAndFrameRate(out var frameRate);
                            _defaultVideoFormat = formatItem?.Name;
                            _defaultVideoFrameRate = frameRate;

                            foreach (var item in _videoDevice.VideoFormats)
                            {
                                cbVideoFormat.Items.Add(item.Name);
                            }

                            if (cbVideoFormat.Items.Count > 0)
                            {
                                // Start from the HD format the SDK picks instead of the first listed one.
                                var formatIndex = cbVideoFormat.Items.IndexOf(_defaultVideoFormat);
                                cbVideoFormat.SelectedIndex = formatIndex >= 0 ? formatIndex : 0;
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
        private void cbVideoFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            cbVideoFrameRate.Items.Clear();

            var format = cbVideoFormat.SelectedItem?.ToString();
            if (_videoDevice == null || string.IsNullOrEmpty(format))
            {
                return;
            }

            var formatItem = _videoDevice.VideoFormats.FirstOrDefault(x => x.Name == format);
            if (formatItem == null)
            {
                return;
            }

            // build int range from tuple (min, max)    
            var frameRateList = formatItem.GetFrameRateRangeAsStringList();
            foreach (var item in frameRateList)
            {
                cbVideoFrameRate.Items.Add(item);
            }

            if (cbVideoFrameRate.Items.Count > 0)
            {
                // The HD default keeps its own frame rate; any other format starts at the first rate.
                var index = 0;
                if (formatItem.Name == _defaultVideoFormat)
                {
                    var rateIndex = cbVideoFrameRate.Items.IndexOf(_defaultVideoFrameRate.ToString());
                    if (rateIndex >= 0)
                    {
                        index = rateIndex;
                    }
                }

                cbVideoFrameRate.SelectedIndex = index;
            }
        }

        /// <summary>
        /// Cb audio input selection changed.
        /// </summary>
        private async void cbAudioInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (cbAudioInput.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
                {
                    var deviceName = (string)e.AddedItems[0];
                    if (!string.IsNullOrEmpty(deviceName))
                    {
                        cbAudioFormat.Items.Clear();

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
        /// Tb volume value changed.
        /// </summary>
        private void tbVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_audioRenderer != null)
            {
                _audioRenderer.Volume = tbVolume.Value / 100.0;
            }
        }
    }
}
