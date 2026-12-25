using Microsoft.Win32;
using SkiaSharp;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VisioForge.Core;
using VisioForge.Core.Helpers;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.AudioEncoders;
using VisioForge.Core.Types.X.AudioRenderers;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoCapture;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core.Types.X.VideoEncoders;
using VisioForge.Core.UI.WPF.Dialogs.OutputFormats;
using VisioForge.Core.VideoCaptureX;

namespace Main_Demo_VC_X_WPF
{
    /// <summary>
    /// The Video Capture SDK X main demo window: capture from a camera, the screen, an IP camera or NDI to a file
    /// and a network stream, with audio, effects and overlays.
    /// </summary>
    public partial class MainWindow : Window
    {
        private static readonly SKColor[] TextOverlayColors = { SKColors.White, SKColors.Yellow, SKColors.Red, SKColors.Green, SKColors.Blue, SKColors.Black };

        // The extension of each entry of the Format list, in its order.
        private static readonly string[] OutputExtensions = { ".mp4", ".avi", ".webm", ".ts", ".mov" };

        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

        private VideoCaptureCoreX _core;

        // The settings dialog of each file format, kept so its choices survive the next Start.
        private readonly UniversalOutputDialog[] _outputDialogs = new UniversalOutputDialog[5];

        private VideoCaptureDeviceInfo _videoDevice;

        private NDISourceInfo[] _ndiSources = Array.Empty<NDISourceInfo>();

        // The file output was added at Start, so it is output 0 for Start capture and Stop capture.
        private bool _fileOutputAdded;

        // The teardown is running or done; the second flag lets the final Close() through.
        private bool _closing;

        private bool _readyToClose;

        // The SDK is starting, or Start runs with the window disabled; a close asked for meanwhile waits for it.
        private bool _loading;

        private bool _closeAfterInit;

        public MainWindow()
        {
            InitializeComponent();

            _timer.Tick += Timer_Tick;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp4");

            // We have to initialize the engine on start.
            Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
            IsEnabled = false;
            _loading = true;
            await VisioForgeX.InitSDKAsync();
            if (_closeAfterInit)
            {
                _loading = false;
                Close();
                return;
            }

            Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "") + $" (SDK v{VideoCaptureCoreX.SDK_Version})";

            _core = new VideoCaptureCoreX(videoView1);
            _core.OnError += Core_OnError;
            _core.OnAudioVUMeter += Core_OnAudioVUMeter;

            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                cbScreenDisplay.Items.Add($"{screen.DeviceName} ({screen.Bounds.Width}x{screen.Bounds.Height}){(screen.Primary ? ", primary" : "")}");
            }

            cbScreenDisplay.SelectedIndex = 0;

            foreach (var output in await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.WASAPI2))
            {
                cbAudioLoopbackDevice.Items.Add(output.Name);
            }

            if (cbAudioLoopbackDevice.Items.Count > 0)
            {
                cbAudioLoopbackDevice.SelectedIndex = 0;
            }

            // The lists fill as devices are found, and change when one is plugged in or out.
            DeviceEnumerator.Shared.OnVideoSourceAdded += DeviceEnumerator_OnVideoSourceAdded;
            DeviceEnumerator.Shared.OnAudioSourceAdded += DeviceEnumerator_OnAudioSourceAdded;
            DeviceEnumerator.Shared.OnAudioSinkAdded += DeviceEnumerator_OnAudioSinkAdded;
            DeviceEnumerator.Shared.OnVideoSourceRemoved += DeviceEnumerator_OnVideoSourceRemoved;
            DeviceEnumerator.Shared.OnAudioSourceRemoved += DeviceEnumerator_OnAudioSourceRemoved;
            DeviceEnumerator.Shared.OnAudioSinkRemoved += DeviceEnumerator_OnAudioSinkRemoved;
            await DeviceEnumerator.Shared.StartVideoSourceMonitorAsync();
            await DeviceEnumerator.Shared.StartAudioSourceMonitorAsync();
            await DeviceEnumerator.Shared.StartAudioSinkMonitorAsync();

            _loading = false;
            if (_closeAfterInit)
            {
                Close();
                return;
            }

            IsEnabled = true;
        }

        #region Devices

        private void DeviceEnumerator_OnVideoSourceAdded(object sender, VideoCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbVideoDevice.Items.Add(e.DisplayName);
                if (cbVideoDevice.Items.Count == 1)
                {
                    cbVideoDevice.SelectedIndex = 0;
                }
            });
        }

        private void DeviceEnumerator_OnAudioSourceAdded(object sender, AudioCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioDevice.Items.Add(e.DisplayName);
                if (cbAudioDevice.Items.Count == 1)
                {
                    cbAudioDevice.SelectedIndex = 0;
                }
            });
        }

        private void DeviceEnumerator_OnAudioSinkAdded(object sender, AudioOutputDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioOutputDevice.Items.Add(e.DisplayName);
                if (cbAudioOutputDevice.Items.Count == 1)
                {
                    cbAudioOutputDevice.SelectedIndex = 0;
                }
            });
        }

        private void DeviceEnumerator_OnVideoSourceRemoved(object sender, VideoCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbVideoDevice.Items.Remove(e.DisplayName);
                if (cbVideoDevice.SelectedIndex < 0 && cbVideoDevice.Items.Count > 0)
                {
                    cbVideoDevice.SelectedIndex = 0;
                }
            });
        }

        private void DeviceEnumerator_OnAudioSourceRemoved(object sender, AudioCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioDevice.Items.Remove(e.DisplayName);
                if (cbAudioDevice.SelectedIndex < 0 && cbAudioDevice.Items.Count > 0)
                {
                    cbAudioDevice.SelectedIndex = 0;
                }
            });
        }

        private void DeviceEnumerator_OnAudioSinkRemoved(object sender, AudioOutputDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbAudioOutputDevice.Items.Remove(e.DisplayName);
                if (cbAudioOutputDevice.SelectedIndex < 0 && cbAudioOutputDevice.Items.Count > 0)
                {
                    cbAudioOutputDevice.SelectedIndex = 0;
                }
            });
        }

        private async void cbVideoDevice_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            cbVideoFormat.Items.Clear();

            var name = cbVideoDevice.SelectedItem as string;
            var device = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(d => d.DisplayName == name);
            if (cbVideoDevice.SelectedItem as string != name)
            {
                // The selection changed again while the list was read; that change fills the formats.
                return;
            }

            _videoDevice = device;
            if (_videoDevice == null)
            {
                return;
            }

            foreach (var format in _videoDevice.VideoFormats)
            {
                cbVideoFormat.Items.Add(format.Name);
            }

            // Start from the HD format the SDK picks instead of the first listed one.
            var hdFormat = _videoDevice.GetHDOrAnyVideoFormatAndFrameRate(out var hdFrameRate);
            var index = hdFormat != null ? cbVideoFormat.Items.IndexOf(hdFormat.Name) : -1;
            cbVideoFormat.SelectedIndex = index >= 0 ? index : (cbVideoFormat.Items.Count > 0 ? 0 : -1);

            if (hdFormat != null)
            {
                var rateIndex = cbVideoFrameRate.Items.IndexOf(hdFrameRate.ToString());
                if (rateIndex >= 0)
                {
                    cbVideoFrameRate.SelectedIndex = rateIndex;
                }
            }
        }

        private void cbVideoFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            cbVideoFrameRate.Items.Clear();

            var format = _videoDevice?.VideoFormats.FirstOrDefault(f => f.Name == cbVideoFormat.SelectedItem as string);
            if (format == null)
            {
                return;
            }

            foreach (var rate in format.GetFrameRateRangeAsStringList())
            {
                cbVideoFrameRate.Items.Add(rate);
            }

            if (cbVideoFrameRate.Items.Count > 0)
            {
                cbVideoFrameRate.SelectedIndex = 0;
            }
        }

        private async void cbAudioDevice_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            cbAudioFormat.Items.Clear();

            var name = cbAudioDevice.SelectedItem as string;
            var device = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(d => d.DisplayName == name);
            if (device == null)
            {
                return;
            }

            foreach (var format in device.Formats)
            {
                cbAudioFormat.Items.Add(format.Name);
            }

            if (cbAudioFormat.Items.Count > 0)
            {
                var index = cbAudioFormat.Items.IndexOf("S16LE 44100 Hz 2 ch.");
                cbAudioFormat.SelectedIndex = index >= 0 ? index : 0;
            }
        }

        private async void btNDIRefresh_Click(object sender, RoutedEventArgs e)
        {
            btNDIRefresh.IsEnabled = false;
            cbNDISource.Items.Clear();

            _ndiSources = await DeviceEnumerator.Shared.NDISourcesAsync();
            foreach (var source in _ndiSources)
            {
                cbNDISource.Items.Add(source.Name);
            }

            if (cbNDISource.Items.Count > 0)
            {
                cbNDISource.SelectedIndex = 0;
            }

            btNDIRefresh.IsEnabled = true;
        }

        private void cbVideoSourceType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (spVideoDevice == null)
            {
                return;
            }

            spVideoDevice.Visibility = cbVideoSourceType.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            spScreen.Visibility = cbVideoSourceType.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            spIPCamera.Visibility = cbVideoSourceType.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            spNDI.Visibility = cbVideoSourceType.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void cbAudioSourceType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (spAudioDevice == null)
            {
                return;
            }

            spAudioDevice.Visibility = cbAudioSourceType.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            dpAudioLoopback.Visibility = cbAudioSourceType.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        #endregion

        #region Sources

        /// <summary>
        /// The video source of the Source page, or null with the reason in the log.
        /// </summary>
        private async Task<IVideoCaptureBaseVideoSourceSettings> CreateVideoSourceAsync()
        {
            switch (cbVideoSourceType.SelectedIndex)
            {
                case 0:
                    {
                        var format = _videoDevice?.VideoFormats.FirstOrDefault(f => f.Name == cbVideoFormat.SelectedItem as string);
                        if (format == null)
                        {
                            Log("Select a video capture device and its format.");
                            return null;
                        }

                        var device = new VideoCaptureDeviceSourceSettings(_videoDevice) { Format = format.ToFormat() };
                        if (cbVideoFrameRate.SelectedItem is string rate)
                        {
                            device.Format.FrameRate = new VideoFrameRate(Convert.ToDouble(rate, CultureInfo.InvariantCulture));
                        }

                        return device;
                    }

                case 1:
                    {
                        if (!double.TryParse(edScreenFrameRate.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var frameRate) || frameRate <= 0)
                        {
                            Log("Invalid screen frame rate.");
                            return null;
                        }

                        var screen = new ScreenCaptureD3D11SourceSettings
                        {
                            API = D3D11ScreenCaptureAPI.DXGI,
                            FrameRate = new VideoFrameRate(frameRate),
                            CaptureCursor = cbScreenCursor.IsChecked == true,
                            MonitorHandle = MonitorHandle(cbScreenDisplay.SelectedIndex)
                        };

                        if (cbScreenFullScreen.IsChecked == true)
                        {
                            // An empty rectangle captures the whole display at its native resolution.
                            screen.Rectangle = new VisioForge.Core.Types.Rect();
                        }
                        else
                        {
                            if (!int.TryParse(edScreenLeft.Text, out var left) || !int.TryParse(edScreenTop.Text, out var top) ||
                                !int.TryParse(edScreenRight.Text, out var right) || !int.TryParse(edScreenBottom.Text, out var bottom))
                            {
                                Log("The screen region must be whole numbers.");
                                return null;
                            }

                            screen.Rectangle = new VisioForge.Core.Types.Rect(left, top, right, bottom);
                        }

                        return screen;
                    }

                case 2:
                    {
                        if (!Uri.TryCreate(edIPUrl.Text, UriKind.Absolute, out var uri))
                        {
                            Log("Invalid camera URL.");
                            return null;
                        }

                        var audio = cbIPAudio.IsChecked == true;
                        switch (cbIPType.SelectedIndex)
                        {
                            case 0:
                                var rtsp = await RTSPSourceSettings.CreateAsync(uri, edIPLogin.Text, edIPPassword.Password, audio);
                                rtsp.LowLatencyMode = cbIPLowLatency.IsChecked == true;
                                return rtsp;
                            case 1:
                                if (!string.IsNullOrEmpty(edIPLogin.Text))
                                {
                                    uri = new UriBuilder(uri) { UserName = edIPLogin.Text, Password = edIPPassword.Password }.Uri;
                                }

                                return await UniversalSourceSettings.CreateAsync(uri, renderAudio: audio);
                            case 2:
                                return await HTTPMJPEGSourceSettings.CreateAsync(uri, edIPLogin.Text, edIPPassword.Password);
                            default:
                                return await SRTSourceSettings.CreateAsync(uri);
                        }
                    }

                default:
                    {
                        if (cbNDISource.SelectedIndex < 0 || cbNDISource.SelectedIndex >= _ndiSources.Length)
                        {
                            Log("Press Refresh and select an NDI source.");
                            return null;
                        }

                        return await NDISourceSettings.CreateAsync(_core.GetContext(), _ndiSources[cbNDISource.SelectedIndex]);
                    }
            }
        }

        /// <summary>
        /// The audio source of the Source page, or null for none. NDI, and an IP camera with its own audio ticked,
        /// carry the sound in the video source.
        /// </summary>
        private async Task<IVideoCaptureBaseAudioSourceSettings> CreateAudioSourceAsync()
        {
            if (cbVideoSourceType.SelectedIndex == 3 || IPCameraAudio)
            {
                return null;
            }

            if (cbAudioSourceType.SelectedIndex == 0)
            {
                var name = cbAudioDevice.SelectedItem as string;
                var device = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(d => d.DisplayName == name);
                var format = device?.Formats.FirstOrDefault(f => f.Name == cbAudioFormat.SelectedItem as string);
                return format != null ? device.CreateSourceSettingsVC(format.ToFormat()) : null;
            }

            if (cbAudioSourceType.SelectedIndex == 1)
            {
                var name = cbAudioLoopbackDevice.SelectedItem as string;
                var output = (await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.WASAPI2)).FirstOrDefault(d => d.Name == name);
                return output != null ? new LoopbackAudioCaptureDeviceSourceSettings(output) : null;
            }

            return null;
        }

        /// <summary>
        /// The IP camera's own audio is used: ticked, and the type carries audio (HTTP MJPEG does not).
        /// </summary>
        private bool IPCameraAudio => cbVideoSourceType.SelectedIndex == 2 && cbIPAudio.IsChecked == true && cbIPType.SelectedIndex != 2;

        /// <summary>
        /// HMONITOR of the display list entry: DXGI's own output order is not the <c>Screen.AllScreens</c> order.
        /// </summary>
        private static IntPtr MonitorHandle(int index)
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            if (index < 0 || index >= screens.Length)
            {
                return IntPtr.Zero;
            }

            var bounds = screens[index].Bounds;
            return MonitorFromPoint(new System.Drawing.Point(bounds.Left + 1, bounds.Top + 1), 2 /* MONITOR_DEFAULTTONEAREST */);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(System.Drawing.Point pt, uint dwFlags);

        #endregion

        #region Start and stop

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;
            _loading = true;
            var started = false;
            try
            {
                mmLog.Clear();

                _core.Debug_Mode = cbDebugMode.IsChecked == true;
                _core.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

                var videoSource = await CreateVideoSourceAsync();
                if (videoSource == null)
                {
                    tcMain.SelectedIndex = tcMain.Items.Count - 1;
                    return;
                }

                _core.Video_Source = videoSource;
                _core.Audio_Source = await CreateAudioSourceAsync();

                var hasAudio = _core.Audio_Source != null || cbVideoSourceType.SelectedIndex == 3 || IPCameraAudio;

                var audioOutput = (await DeviceEnumerator.Shared.AudioOutputsAsync()).FirstOrDefault(d => d.DisplayName == cbAudioOutputDevice.SelectedItem as string);
                _core.Audio_OutputDevice = audioOutput != null ? new AudioRendererSettings(audioOutput) : null;
                _core.Audio_OutputDevice_Volume = tbAudioVolume.Value / 100.0;
                _core.Audio_Record = hasAudio && cbRecordAudio.IsChecked == true;

                // No audio output device: record the sound without playing it.
                _core.Audio_Play = hasAudio && audioOutput != null && cbPlayAudio.IsChecked == true;
                _core.Audio_VU_Meter_Enabled = hasAudio && cbVUMeter.IsChecked == true;
                _core.Snapshot_Grabber_Enabled = true;

                // Outputs autostart, so Preview must not keep the ones a previous Start added.
                _core.Outputs_Clear();

                // The file output is added first: Start capture and Stop capture address it as output 0.
                _fileOutputAdded = rbCapture.IsChecked == true;
                if (_fileOutputAdded)
                {
                    _core.Outputs_Add(CreateFileOutput(FreeFileName()), cbOutputAutostart.IsChecked == true);
                }

                if (cbStreamingEnabled.IsChecked == true)
                {
                    var stream = CreateStreamingOutput();
                    if (stream == null)
                    {
                        tcMain.SelectedIndex = tcMain.Items.Count - 1;
                        return;
                    }

                    _core.Outputs_Add(stream, true);
                }

                await AddVideoEffectsAsync();

                started = await _core.StartAsync();
                if (!started)
                {
                    tcMain.SelectedIndex = tcMain.Items.Count - 1;
                    return;
                }

                if (_core.Audio_VU_Meter_Enabled)
                {
                    volumeMeter1.Start();
                    volumeMeter2.Start();
                }

                _timer.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _loading = false;
                IsEnabled = true;

                // A second Start on a running engine is refused, so Start waits for Stop.
                btStart.IsEnabled = !started;
                btStop.IsEnabled = started;
                if (_closeAfterInit)
                {
                    Close();
                }
            }
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            btStop.IsEnabled = false;

            _timer.Stop();
            await _core.StopAsync();

            volumeMeter1.Stop();
            volumeMeter1.Clear();
            volumeMeter2.Stop();
            volumeMeter2.Clear();

            btStart.IsEnabled = true;
        }

        private async void btPause_Click(object sender, RoutedEventArgs e)
        {
            await _core.PauseAsync();
        }

        private async void btResume_Click(object sender, RoutedEventArgs e)
        {
            await _core.ResumeAsync();
        }

        private async void Timer_Tick(object sender, EventArgs e)
        {
            var duration = await _core.DurationAsync();
            lbDuration.Text = "Duration: " + duration.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        }

        private async void btSaveSnapshot_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { FileName = "snapshot.jpg", Filter = "JPEG|*.jpg" };
            if (dlg.ShowDialog(this) == true && !await _core.Snapshot_SaveAsync(dlg.FileName, SKEncodedImageFormat.Jpeg))
            {
                MessageBox.Show(this, "Unable to save the snapshot. Is the preview running?");
            }
        }

        private void btSaveDiagram_Click(object sender, RoutedEventArgs e)
        {
            using (var image = _core.GetDiagramAsImage())
            {
                if (image == null)
                {
                    MessageBox.Show(this, "No pipeline to draw. Press Start first.");
                    return;
                }

                var dlg = new SaveFileDialog { FileName = "pipeline.png", Filter = "PNG|*.png" };
                if (dlg.ShowDialog(this) != true)
                {
                    return;
                }

                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                using (var stream = File.Create(dlg.FileName))
                {
                    data.SaveTo(stream);
                }
            }
        }

        private void Core_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() => Log(e.Message)));
        }

        private void Core_OnAudioVUMeter(object sender, VUMeterXEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                volumeMeter1.Amplitude = (float)e.MeterData.Peak[0];
                volumeMeter1.Update();

                if (e.MeterData.Peak.Length > 1)
                {
                    volumeMeter2.Amplitude = (float)e.MeterData.Peak[1];
                    volumeMeter2.Update();
                }
            }));
        }

        private void Log(string message)
        {
            mmLog.AppendText(message + Environment.NewLine);
        }

        #endregion

        #region Outputs

        /// <summary>
        /// The file name of the Output page, or name_1, name_2... when taken, so no recording is overwritten.
        /// </summary>
        private string FreeFileName()
        {
            var name = edOutput.Text;
            for (var i = 1; File.Exists(name); i++)
            {
                name = Path.Combine(Path.GetDirectoryName(edOutput.Text), Path.GetFileNameWithoutExtension(edOutput.Text) + "_" + i + Path.GetExtension(edOutput.Text));
            }

            Log("Output file: " + name);
            return name;
        }

        private IVideoCaptureXBaseOutput CreateFileOutput(string filename)
        {
            var dialog = _outputDialogs[cbOutputFormat.SelectedIndex];
            if (dialog != null)
            {
                // The dialog keeps the file name from when it was opened.
                var configured = dialog.GetOutputVC();
                configured.SetFilename(filename);
                return configured;
            }

            return NewFileOutput(filename);
        }

        private IVideoCaptureXBaseOutput NewFileOutput(string filename)
        {
            switch (cbOutputFormat.SelectedIndex)
            {
                case 1:
                    return new AVIOutput(filename);
                case 2:
                    return new WebMOutput(filename);
                case 3:
                    return new MPEGTSOutput(filename);
                case 4:
                    return new MOVOutput(filename);
                default:
                    return new MP4Output(filename);
            }
        }

        private IVideoCaptureXBaseOutput CreateStreamingOutput()
        {
            var target = edStreamingTarget.Text;
            switch (cbStreamingType.SelectedIndex)
            {
                case 0:
                    return new RTMPOutput(target);
                case 1:
                    return new SRTOutput(target);
                case 2:
                    {
                        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri)
                            || !string.Equals(uri.Scheme, "rtsp", StringComparison.OrdinalIgnoreCase)
                            || string.IsNullOrEmpty(uri.Host)
                            || (uri.UserInfo.Length > 0
                                && (uri.UserInfo.IndexOf(':') < 1 || uri.UserInfo.IndexOf(':') == uri.UserInfo.Length - 1)))
                        {
                            Log("Invalid RTSP URL. Use rtsp://host:port/live or rtsp://user:password@host:port/live, for example rtsp://localhost:8554/live.");
                            return null;
                        }

                        return new RTSPServerOutput(new RTSPServerSettings(uri, new OpenH264EncoderSettings(), new AVENCAACEncoderSettings()));
                    }

                case 3:
                    {
                        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri))
                        {
                            Log("Invalid HLS server URL.");
                            return null;
                        }

                        // The playlist and segments are written next to the demo and served over HTTP at the URL.
                        var hls = new HLSSinkSettings
                        {
                            Location = Path.Combine(AppContext.BaseDirectory, "segment_%05d.ts"),
                            PlaylistLocation = Path.Combine(AppContext.BaseDirectory, "playlist.m3u8"),
                            PlaylistRoot = target,
                            MaxFiles = 10,
                            PlaylistLength = 5,
                            TargetDuration = TimeSpan.FromSeconds(5),
                            SendKeyframeRequests = true,
                            Custom_HTTP_Server_Enabled = true,
                            Custom_HTTP_Server_Port = uri.Port
                        };

                        return new HLSOutput(hls);
                    }

                default:
                    return new NDIOutput(target);
            }
        }

        private async void btStartCapture_Click(object sender, RoutedEventArgs e)
        {
            if (_core.State == PlaybackState.Free || !_fileOutputAdded)
            {
                MessageBox.Show(this, "Select 'Preview and capture to a file' on the Output page and press Start.");
                return;
            }

            if (_core.IsCaptureStarted(0))
            {
                MessageBox.Show(this, "Already capturing. Press Stop capture first.");
                return;
            }

            // The reason of a failure is in the log.
            if (!await _core.StartCaptureAsync(0, FreeFileName()))
            {
                tcMain.SelectedIndex = tcMain.Items.Count - 1;
            }
        }

        private async void btStopCapture_Click(object sender, RoutedEventArgs e)
        {
            if (_core.State != PlaybackState.Free && _fileOutputAdded)
            {
                await _core.StopCaptureAsync(0);
            }
        }

        private void btOutputSettings_Click(object sender, RoutedEventArgs e)
        {
            var index = cbOutputFormat.SelectedIndex;
            var output = _outputDialogs[index]?.GetOutput() ?? NewFileOutput(edOutput.Text);
            _outputDialogs[index] = new UniversalOutputDialog(output) { Owner = this };
            _outputDialogs[index].ShowDialog();
        }

        private void btSelectOutput_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { FileName = Path.GetFileName(edOutput.Text), Filter = "Video files|*.mp4;*.avi;*.webm;*.ts;*.mov" };
            if (dlg.ShowDialog(this) == true)
            {
                edOutput.Text = dlg.FileName;

                // The container follows the chosen extension.
                var index = Array.IndexOf(OutputExtensions, Path.GetExtension(dlg.FileName).ToLowerInvariant());
                if (index >= 0)
                {
                    cbOutputFormat.SelectedIndex = index;
                }
            }
        }

        private void cbOutputFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (edOutput == null)
            {
                return;
            }

            edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, OutputExtensions[cbOutputFormat.SelectedIndex]);
        }

        private void cbStreamingType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (edStreamingTarget == null)
            {
                return;
            }

            switch (cbStreamingType.SelectedIndex)
            {
                case 0:
                    lbStreamingTarget.Text = "URL";
                    edStreamingTarget.Text = "rtmp://localhost:1935/live/stream";
                    lbStreamingHint.Text = "Server URL with the stream key at the end.";
                    break;
                case 1:
                    lbStreamingTarget.Text = "URL";
                    edStreamingTarget.Text = "srt://:8888";
                    lbStreamingHint.Text = "srt://:port waits for a player to connect; srt://host:port connects to a server.";
                    break;
                case 2:
                    lbStreamingTarget.Text = "URL";
                    edStreamingTarget.Text = "rtsp://localhost:8554/live";
                    lbStreamingHint.Text = "The demo runs the RTSP server; players open this URL.";
                    break;
                case 3:
                    lbStreamingTarget.Text = "URL";
                    edStreamingTarget.Text = "http://localhost:8088/";
                    lbStreamingHint.Text = "The demo serves the playlist at this URL + playlist.m3u8.";
                    break;
                default:
                    lbStreamingTarget.Text = "Name";
                    edStreamingTarget.Text = "VisioForge Main Demo";
                    lbStreamingHint.Text = "The NDI source name other applications see.";
                    break;
            }
        }

        #endregion

        #region Audio

        private void tbAudioVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_core != null)
            {
                _core.Audio_OutputDevice_Volume = tbAudioVolume.Value / 100.0;
            }
        }

        #endregion

        #region Video effects and overlays

        private async Task AddVideoEffectsAsync()
        {
            // Effects queued while stopped by a box unticked since are not carried into this session.
            _core.Video_Effects_Clear();

            if (cbDeinterlaceEnabled.IsChecked == true)
            {
                await _core.Video_Effects_AddOrUpdateAsync(new DeinterlaceVideoEffect());
            }

            await UpdateColorBalanceAsync();
            await UpdateColorEffectAsync();
            await UpdateGrayscaleAsync();
            await UpdateFlipRotateAsync();
            await UpdateGaussianBlurAsync();
            await UpdateTextOverlayAsync();
            await UpdateImageOverlayAsync();
        }

        private async Task UpdateColorBalanceAsync()
        {
            if (cbVideoBalanceEnabled.IsChecked != true)
            {
                _core.Video_Effects_Remove(VideoBalanceVideoEffect.DefaultName);
                return;
            }

            await _core.Video_Effects_AddOrUpdateAsync(new VideoBalanceVideoEffect
            {
                Brightness = tbVideoBrightness.Value / 100.0,
                Contrast = tbVideoContrast.Value / 100.0,
                Saturation = tbVideoSaturation.Value / 100.0,
                Hue = tbVideoHue.Value / 100.0
            });
        }

        private async Task UpdateColorEffectAsync()
        {
            if (cbColorEffectEnabled.IsChecked != true)
            {
                _core.Video_Effects_Remove(ColorEffectsVideoEffect.DefaultName);
                return;
            }

            await _core.Video_Effects_AddOrUpdateAsync(new ColorEffectsVideoEffect((ColorEffectsPreset)cbColorEffect.SelectedIndex));
        }

        private async Task UpdateGrayscaleAsync()
        {
            if (cbGrayscaleEnabled.IsChecked != true)
            {
                _core.Video_Effects_Remove(GrayscaleVideoEffect.DefaultName);
                return;
            }

            await _core.Video_Effects_AddOrUpdateAsync(new GrayscaleVideoEffect());
        }

        private async Task UpdateFlipRotateAsync()
        {
            if (cbFlipRotateEnabled.IsChecked != true)
            {
                _core.Video_Effects_Remove(FlipRotateVideoEffect.DefaultName);
                return;
            }

            await _core.Video_Effects_AddOrUpdateAsync(new FlipRotateVideoEffect((VideoFlipRotateMethod)cbFlipRotate.SelectedIndex));
        }

        private async Task UpdateGaussianBlurAsync()
        {
            if (cbGaussianBlurEnabled.IsChecked != true)
            {
                _core.Video_Effects_Remove(GaussianBlurVideoEffect.DefaultName);
                return;
            }

            await _core.Video_Effects_AddOrUpdateAsync(new GaussianBlurVideoEffect(tbGaussianBlur.Value / 10.0));
        }

        private async Task UpdateTextOverlayAsync()
        {
            if (cbTextOverlayEnabled.IsChecked != true)
            {
                _core.Video_Effects_Remove(TextOverlayVideoEffect.DefaultName);
                return;
            }

            var size = Convert.ToInt32(((ComboBoxItem)cbTextOverlayFontSize.SelectedItem).Content, CultureInfo.InvariantCulture);
            await _core.Video_Effects_AddOrUpdateAsync(new TextOverlayVideoEffect
            {
                Mode = (TextOverlayMode)cbTextOverlayMode.SelectedIndex,
                Text = edTextOverlayText.Text,
                HorizontalAlignment = (TextOverlayHAlign)cbTextOverlayHAlign.SelectedIndex,
                // The list is Top, Center, Bottom; the enum's values are in another order.
                VerticalAlignment = new[] { TextOverlayVAlign.Top, TextOverlayVAlign.Center, TextOverlayVAlign.Bottom }[cbTextOverlayVAlign.SelectedIndex],
                Color = TextOverlayColors[cbTextOverlayColor.SelectedIndex],
                Font = new FontSettings("Arial", "Normal", size),
                TimeFormat = "%H:%M:%S"
            });
        }

        private async Task UpdateImageOverlayAsync()
        {
            if (cbImageOverlayEnabled.IsChecked != true)
            {
                _core.Video_Effects_Remove(ImageOverlayVideoEffect.DefaultName);
                return;
            }

            // A relative name is next to the demo, where logo.png is copied.
            var filename = Path.Combine(AppContext.BaseDirectory, edImageOverlayFilename.Text);
            if (!File.Exists(filename))
            {
                MessageBox.Show(this, "Image file not found.");
                return;
            }

            if (!int.TryParse(edImageOverlayX.Text, out var x) || !int.TryParse(edImageOverlayY.Text, out var y))
            {
                MessageBox.Show(this, "Left and Top must be whole numbers.");
                return;
            }

            // The overlay needs the image size. OnLoad releases the file once it is read.
            BitmapFrame frame;
            try
            {
                frame = BitmapFrame.Create(new Uri(filename), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Unable to read the image file: " + ex.Message);
                return;
            }

            await _core.Video_Effects_AddOrUpdateAsync(new ImageOverlayVideoEffect(filename)
            {
                Alpha = tbImageOverlayAlpha.Value / 100.0,
                X = x,
                Y = y,
                Width = frame.PixelWidth,
                Height = frame.PixelHeight
            });
        }

        private async void tbVideoBalance_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_core != null)
            {
                await UpdateColorBalanceAsync();
            }
        }

        private async void cbColorEffect_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_core != null)
            {
                await UpdateColorEffectAsync();
            }
        }

        private async void cbFlipRotate_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_core != null)
            {
                await UpdateFlipRotateAsync();
            }
        }

        private async void tbGaussianBlur_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_core != null)
            {
                await UpdateGaussianBlurAsync();
            }
        }

        private async void cbVideoBalanceEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateColorBalanceAsync();
        }

        private async void cbColorEffectEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateColorEffectAsync();
        }

        private async void cbGrayscaleEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateGrayscaleAsync();
        }

        private async void cbFlipRotateEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateFlipRotateAsync();
        }

        private async void cbGaussianBlurEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateGaussianBlurAsync();
        }

        private async void cbTextOverlayEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateTextOverlayAsync();
        }

        private async void btTextOverlayUpdate_Click(object sender, RoutedEventArgs e)
        {
            await UpdateTextOverlayAsync();
        }

        private async void cbImageOverlayEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateImageOverlayAsync();
        }

        private async void btImageOverlayUpdate_Click(object sender, RoutedEventArgs e)
        {
            await UpdateImageOverlayAsync();
        }

        private void btImageOverlayOpen_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*" };
            if (dlg.ShowDialog(this) == true)
            {
                edImageOverlayFilename.Text = dlg.FileName;
            }
        }

        #endregion

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts or Start runs: the window closes once that ends.
            if (_loading)
            {
                e.Cancel = true;
                if (!_closeAfterInit)
                {
                    _closeAfterInit = true;
                    Title += " [CLOSING...]";
                }

                return;
            }

            if (_readyToClose)
            {
                return;
            }

            // The teardown awaits: hold the window open until it ends, then close for real.
            e.Cancel = true;
            if (_closing)
            {
                return;
            }

            _closing = true;
            IsEnabled = false;
            _timer.Stop();

            DeviceEnumerator.Shared.OnVideoSourceAdded -= DeviceEnumerator_OnVideoSourceAdded;
            DeviceEnumerator.Shared.OnAudioSourceAdded -= DeviceEnumerator_OnAudioSourceAdded;
            DeviceEnumerator.Shared.OnAudioSinkAdded -= DeviceEnumerator_OnAudioSinkAdded;
            DeviceEnumerator.Shared.OnVideoSourceRemoved -= DeviceEnumerator_OnVideoSourceRemoved;
            DeviceEnumerator.Shared.OnAudioSourceRemoved -= DeviceEnumerator_OnAudioSourceRemoved;
            DeviceEnumerator.Shared.OnAudioSinkRemoved -= DeviceEnumerator_OnAudioSinkRemoved;

            if (_core != null)
            {
                await _core.StopAsync();
                await _core.DisposeAsync();
            }

            VisioForgeX.DestroySDK();

            _readyToClose = true;
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }
}
