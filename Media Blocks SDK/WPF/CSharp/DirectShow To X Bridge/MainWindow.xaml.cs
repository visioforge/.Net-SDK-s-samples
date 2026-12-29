using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioProcessing;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.VideoCapture;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.VideoCapture;
using System.Diagnostics;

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

        private MediaBlocksPipeline _pipeline;

        private VideoRendererBlock _videoRenderer;

        private AudioRendererBlock _audioRenderer;

        private PushVideoSourceBlock _videoSource;

        private PushAudioSourceBlock _audioSource;

        private VideoCaptureCore VideoCapture1;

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
                if (e.API != AudioOutputDeviceAPI.DirectSound)
                {
                    return;
                }

                cbAudioOutput.Items.Add(e.Name);

                if (cbAudioOutput.Items.Count == 1)
                {
                    cbAudioOutput.SelectedIndex = 0;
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

                DeviceEnumerator.Shared.OnAudioSinkAdded += DeviceEnumerator_OnAudioSinkAdded;

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                _pipeline = new MediaBlocksPipeline();
                _pipeline.OnError += Pipeline_OnError;

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                await DeviceEnumerator.Shared.StartAudioSinkMonitorAsync();

                VideoCapture1 = await VideoCaptureCore.CreateAsync();
                VideoCapture1.OnError += VideoCapture1_OnError;

                foreach (var device in VideoCapture1.Video_CaptureDevices())
                {
                    cbVideoInput.Items.Add(device.Name);
                }

                if (cbVideoInput.Items.Count > 0)
                {
                    cbVideoInput.SelectedIndex = 0;
                }

                cbVideoInput_SelectionChanged(null, null);

                foreach (var device in VideoCapture1.Audio_CaptureDevices())
                {
                    cbAudioInput.Items.Add(device.Name);
                }

                if (cbAudioInput.Items.Count > 0)
                {
                    cbAudioInput.SelectedIndex = 0;
                    cbAudioInput_SelectionChanged(null, null);
                }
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
        /// Log.
        /// </summary>
        private void Log(string txt)
        {
            Dispatcher.Invoke(() => { mmLog.Text = mmLog.Text + txt + Environment.NewLine; });
        }

        /// <summary>
        /// Video capture 1 on error.
        /// </summary>
        private void VideoCapture1_OnError(object sender, ErrorsEventArgs e)
        {
            Log(e.Message);
        }

        /// <summary>
        /// Parse video format.
        /// </summary>
        public static void ParseVideoFormat(string formatString, out int width, out int height)
        {
            width = 0;
            height = 0;

            // Parse resolution and format
            var resolutionMatch = Regex.Match(formatString, @"(\d+)x(\d+)\s+(\w+)");
            if (resolutionMatch.Success)
            {
                width = int.Parse(resolutionMatch.Groups[1].Value);
                height = int.Parse(resolutionMatch.Groups[2].Value);
            }
        }

        /// <summary>
        /// Parse audio format.
        /// </summary>
        public static void ParseAudioFormat(string formatString, out int sampleRate, out int channels, out int bps)
        {
            sampleRate = 0;
            channels = 0;
            bps = 0;

            // Parse sample rate
            var sampleRateMatch = Regex.Match(formatString, @"(\d+)\s+Hz");
            if (sampleRateMatch.Success)
            {
                sampleRate = int.Parse(sampleRateMatch.Groups[1].Value);
            }

            // Parse bit depth
            var bitDepthMatch = Regex.Match(formatString, @"(\d+)\s+Bits");
            if (bitDepthMatch.Success)
            {
                bps = int.Parse(bitDepthMatch.Groups[1].Value);
            }

            // Parse channels
            var channelsMatch = Regex.Match(formatString, @"(\d+)\s+Channels");
            if (channelsMatch.Success)
            {
                channels = int.Parse(channelsMatch.Groups[1].Value);
            }
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // An empty list means the camera published no rate. Start anyway and use the pin's rate.
                if (cbVideoFrameRate.Items.Count > 0 && cbVideoFrameRate.SelectedIndex == -1)
                {
                    MessageBox.Show("The frame rate should be specified.");
                    return;
                }

                _pipeline.Debug_Mode = cbDebugMode.IsChecked == true;
                _pipeline.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

                mmLog.Clear();

                if (cbVideoInput.SelectedIndex < 0)
                {
                    MessageBox.Show(this, "Select video input device");
                    return;
                }

                btStart.IsEnabled = false;

                // Configure DirectShow video/audio source
                VideoCapture1.Video_Sample_Grabber_Enabled = true;

                VideoCapture1.Debug_Mode = cbDebugMode.IsChecked == true;
                VideoCapture1.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

                // Set NULL audio output, because we don't need real audio output but need to get audio frames in sample grabber    
                VideoCapture1.Audio_PlayAudio = true;
                VideoCapture1.Audio_OutputDevice = "NULL";
                VideoCapture1.Audio_Sample_Grabber_Enabled = true;

                // Set video and audio devices
                VideoCapture1.Video_CaptureDevice = new VideoCaptureSource(cbVideoInput.Text);
                VideoCapture1.Video_CaptureDevice.Format = cbVideoFormat.Text;
                VideoCapture1.Video_CaptureDevice.Format_UseBest = false;

                VideoCapture1.Audio_CaptureDevice = new AudioCaptureSource(cbAudioInput.Text);
                VideoCapture1.Audio_CaptureDevice.Format = cbAudioFormat.Text;
                VideoCapture1.Audio_CaptureDevice.Format_UseBest = false;

                var frameRate = VideoFrameRate.Empty;
                if (!string.IsNullOrEmpty(cbVideoFrameRate.Text))
                {
                    frameRate = new VideoFrameRate(Convert.ToDouble(cbVideoFrameRate.Text));
                }

                // The device constructor stored another format's rate. An empty box clears it.
                VideoCapture1.Video_CaptureDevice.FrameRate = frameRate;

                VideoCapture1.Mode = VideoCaptureMode.VideoPreview;

                // Disable video renderer
                VideoCapture1.Video_Renderer.VideoRenderer = VideoRendererMode.None;

                // Add video and audio frame callbacks (a retry after a failed start must not subscribe twice)
                VideoCapture1.OnVideoFrameBuffer -= VideoCapture1_OnVideoFrameBuffer;
                VideoCapture1.OnAudioFrameBuffer -= VideoCapture1_OnAudioFrameBuffer;
                VideoCapture1.OnVideoFrameBuffer += VideoCapture1_OnVideoFrameBuffer;
                VideoCapture1.OnAudioFrameBuffer += VideoCapture1_OnAudioFrameBuffer;

                // Configure Media Blocks      
                ParseVideoFormat(cbVideoFormat.Text, out int width, out int height);
                var videoSettings = new PushVideoSourceSettings(width, height, frameRate, VideoFormatX.BGR);
                _videoSource = new PushVideoSourceBlock(videoSettings); //new PushVideoSourceBlock(videoSettings);

                ParseAudioFormat(cbAudioFormat.Text, out int sampleRate, out int channels, out int bps);
                if (bps != 16)
                {
                    MessageBox.Show("Only 16-bit audio is supported in this sample to make it simpler.");
                    btStart.IsEnabled = true;
                    return;
                }

                var audioSettings = new PushAudioSourceSettings(isLive: true, sampleRate, channels, AudioFormatX.S16LE);
                audioSettings.DoTimestamp = true;

                // No audio output device: no audio source and renderer, the video only.
                var audioOutputDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync()).FirstOrDefault(device => device.Name == cbAudioOutput.Text);
                _audioSource = audioOutputDevice != null ? new PushAudioSourceBlock(audioSettings) : null;

                // Video renderer
                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1);

                // Audio renderer
                _audioRenderer = audioOutputDevice != null ? new AudioRendererBlock(audioOutputDevice) { IsSync = false } : null;

                // Connect all
                if (_audioSource != null)
                {
                    _pipeline.Connect(_audioSource.Output, _audioRenderer.Input);
                }

                _pipeline.Connect(_videoSource.Output, _videoRenderer.Input);

                // Start DirectShow part first
                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await VideoCapture1.StartAsync())
                {
                    Log("Failed to start the pipeline.");
                    try { await VideoCapture1.StopAsync(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    btStart.IsEnabled = true; btStop.IsEnabled = false;
                    return;
                }

                // The pin's frame time is known only after the camera starts. Without it, videotestsrc runs at 30 fps.
                if (videoSettings.FrameRate.IsEmpty)
                {
                    videoSettings.FrameRate = VideoCapture1.Video_CaptureDevice.FrameRate;
                    if (videoSettings.FrameRate.IsEmpty)
                    {
                        MessageBox.Show("The camera did not report a frame rate.");
                        await VideoCapture1.StopAsync();
                        _pipeline.ClearBlocks();
                        btStart.IsEnabled = true; btStop.IsEnabled = false;
                        return;
                    }
                }

                await Task.Delay(500); // give some time to DirectShow to start

                // Start Media Blocks part
                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _pipeline.StartAsync())
                {
                    Log("Failed to start the pipeline.");
                    try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    try { await VideoCapture1.StopAsync(); } catch (Exception ex) { Debug.WriteLine(ex); }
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
        /// Video capture 1 on audio frame buffer.
        /// </summary>
        private void VideoCapture1_OnAudioFrameBuffer(object sender, AudioFrameBufferEventArgs e)
        {
            _audioSource?.PushData(e.Frame);
        }

        /// <summary>
        /// Video capture 1 on video frame buffer.
        /// </summary>
        private void VideoCapture1_OnVideoFrameBuffer(object sender, VideoFrameBufferEventArgs e)
        {
            _videoSource?.PushFrame(e.Frame.ToVideoFrameX(false));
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

                await VideoCapture1.StopAsync();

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

                if (VideoCapture1 != null)
                {
                    VideoCapture1.OnError -= VideoCapture1_OnError;

                    VideoCapture1.Dispose();
                    VideoCapture1 = null;
                }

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
        private void cbVideoInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cbVideoInput.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
            {
                cbVideoFormat.Items.Clear();

                var deviceItem =
                    VideoCapture1.Video_CaptureDevices().FirstOrDefault(device => device.Name == e.AddedItems[0].ToString());
                if (deviceItem == null)
                {
                    return;
                }

                foreach (var format in deviceItem.VideoFormats)
                {
                    cbVideoFormat.Items.Add(format);
                }

                if (cbVideoFormat.Items.Count > 0)
                {
                    cbVideoFormat.SelectedIndex = 0;
                    cbVideoFormat_SelectionChanged(null, null);
                }
            }
        }

        /// <summary>
        /// Cb video format selection changed.
        /// </summary>
        private void cbVideoFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (string.IsNullOrEmpty(cbVideoFormat.SelectedValue?.ToString()) || string.IsNullOrEmpty(cbVideoInput.SelectedValue.ToString()))
            {
                return;
            }

            if (cbVideoInput.SelectedIndex != -1)
            {
                var deviceItem = VideoCapture1.Video_CaptureDevices().FirstOrDefault(device => device.Name == cbVideoInput.SelectedValue.ToString());
                if (deviceItem == null)
                {
                    return;
                }

                var videoFormat = deviceItem.VideoFormats.FirstOrDefault(format => format.Name == cbVideoFormat.SelectedValue.ToString());
                if (videoFormat == null)
                {
                    return;
                }

                cbVideoFrameRate.Items.Clear();
                foreach (var frameRate in videoFormat.FrameRates)
                {
                    cbVideoFrameRate.Items.Add(frameRate.ToString(CultureInfo.CurrentCulture));
                }

                if (cbVideoFrameRate.Items.Count > 0)
                {
                    cbVideoFrameRate.SelectedIndex = 0;
                }
            }
        }

        /// <summary>
        /// Cb audio input selection changed.
        /// </summary>
        private void cbAudioInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cbAudioInput.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
            {
                cbAudioFormat.Items.Clear();

                var deviceItem = VideoCapture1.Audio_CaptureDevices().FirstOrDefault(device => device.Name == e.AddedItems[0].ToString());
                if (deviceItem == null)
                {
                    return;
                }

                var defaultValue = "PCM, 44100 Hz, 16 Bits, 2 Channels";
                var defaultValueExists = false;
                foreach (string format in deviceItem.Formats)
                {
                    cbAudioFormat.Items.Add(format);

                    if (defaultValue == format)
                    {
                        defaultValueExists = true;
                    }
                }

                if (cbAudioFormat.Items.Count > 0)
                {
                    cbAudioFormat.SelectedIndex = 0;

                    if (defaultValueExists)
                    {
                        cbAudioFormat.Text = defaultValue;
                    }
                }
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
