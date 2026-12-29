using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;

using VisioForge.Core.MediaBlocks;
using VisioForge.Core.Types.Events;
using Microsoft.Win32;
using VisioForge.Core.Types.X.VideoEffects;
using VisioForge.Core;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.VideoCaptureX;
using System.Linq;
using System.Windows.Controls;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X.Output;

namespace Overlay_Manager_Demo
{
    /// <summary>
    /// Interaction logic for the Overlay Manager Demo WPF demo's MainWindow.
    /// Demonstrates how to use the overlay manager to add dynamic graphics (images, text, shapes) onto the video stream.
    /// </summary>
    public partial class MainWindow : Window
    {
        private bool _closeAfterInit;

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private System.Timers.Timer _timer;

        private volatile bool _timerFlag;

        // Stands in for a real sensor reading. Written by the timer, read by the overlay's
        // TextProvider on the streaming thread - float so the read is atomic without a lock.
        private volatile float _sensorValue;

        private VideoCaptureCoreX _videoCapture;

        // The overlays shown in lbOverlays, in the same order, for re-adding after Stop.
        private readonly List<IOverlayManagerElement> _overlays = new List<IOverlayManagerElement>();

        public MainWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Handles the OnVideoSourceAdded event of the DeviceEnumerator.
        /// Adds newly discovered video sources to the selection list.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="VideoCaptureDeviceInfo"/> instance containing the device information.</param>
        private void DeviceEnumerator_OnVideoSourceAdded(object sender, VideoCaptureDeviceInfo e)
        {
            Dispatcher.Invoke(() =>
            {
                cbVideoInputDevice.Items.Add(e.DisplayName);

                if (cbVideoInputDevice.Items.Count == 1)
                {
                    cbVideoInputDevice.SelectedIndex = 0;
                }
            });
        }

        /// <summary>
        /// Handles the Loaded event of the Window control.
        /// Initializes the SDK and starts monitoring for video sources.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            // We have to initialize the engine on start
            Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
            this.IsEnabled = false;
            try
            {
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;
                CreateEngine();
                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");
                DeviceEnumerator.Shared.OnVideoSourceAdded += DeviceEnumerator_OnVideoSourceAdded;
                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;
                Title += $" (SDK v{VideoCaptureCoreX.SDK_Version})";
                // video input
                await DeviceEnumerator.Shared.StartVideoSourceMonitorAsync();
            }
            catch (Exception ex)
            {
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
        /// Handles the OnError event of the video capture engine.
        /// Logs error messages to the UI.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="ErrorsEventArgs"/> instance containing the error information.</param>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                edLog.Text = edLog.Text + e.Message + Environment.NewLine;
            }));
        }

        /// <summary>
        /// Handles the OnStop event of the video capture engine.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="StopEventArgs"/> instance containing the event data.</param>
        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                // Stop gives the engine a new overlay manager; add the listed overlays back to it.
                foreach (var overlay in _overlays)
                {
                    _videoCapture.Video_Overlay_Add(overlay);
                }
            }));
        }

        /// <summary>
        /// Creates a new instance of the video capture engine and configures event handlers.
        /// </summary>
        private void CreateEngine()
        {
            _videoCapture = new VideoCaptureCoreX(VideoView1);
            _videoCapture.OnError += Pipeline_OnError;
            _videoCapture.OnStop += Pipeline_OnStop;
            _videoCapture.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");
            _videoCapture.Debug_Mode = cbDebugMode.IsChecked == true;
        }

        /// <summary>
        /// Handles the Elapsed event of the _timer control.
        /// Updates the current capture duration in the UI.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="System.Timers.ElapsedEventArgs"/> instance containing the event data.</param>
        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            _timerFlag = true;

            _sensorValue = 20f + (Environment.TickCount % 1000) / 100f;

            var duration = await _videoCapture.DurationAsync();

            Dispatcher.Invoke((Action)(() =>
            {
                lbTime.Text = duration.ToString("hh\\:mm\\:ss");
            }));

            _timerFlag = false;
        }

        /// <summary>
        /// Asynchronously disposes of the video capture engine and unsubscribes from events.
        /// </summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        private async Task DestroyEngineAsync()
        {
            if (_videoCapture != null)
            {
                _videoCapture.OnError -= Pipeline_OnError;
                _videoCapture.OnStop -= Pipeline_OnStop;
                await _videoCapture.DisposeAsync();
                _videoCapture = null;
            }
        }

        /// <summary>
        /// Handles the SelectionChanged event of the cbVideoInputDevice control.
        /// Populates available video formats for the selected device.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="SelectionChangedEventArgs"/> instance containing the event data.</param>
        private async void cbVideoInputDevice_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cbVideoInputDevice.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
            {
                cbVideoInputFormat.Items.Clear();

                var deviceItem =
                    (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(device => device.DisplayName == e.AddedItems[0].ToString());
                if (deviceItem == null)
                {
                    return;
                }

                foreach (var format in deviceItem.VideoFormats)
                {
                    cbVideoInputFormat.Items.Add(format.Name);
                }

                if (cbVideoInputFormat.Items.Count > 0)
                {
                    cbVideoInputFormat.SelectedIndex = 0;
                    cbVideoInputFormat_SelectionChanged(null, null);
                }
            }
        }

        /// <summary>
        /// Handles the SelectionChanged event of the cbVideoInputFormat control.
        /// Populates available frame rates for the selected video format.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="SelectionChangedEventArgs"/> instance containing the event data.</param>
        private async void cbVideoInputFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            cbVideoInputFrameRate.Items.Clear();

            if (string.IsNullOrEmpty(cbVideoInputFormat.SelectedValue?.ToString()) || string.IsNullOrEmpty(cbVideoInputDevice.SelectedValue.ToString()))
            {
                return;
            }

            if (cbVideoInputDevice.SelectedIndex != -1)
            {
                var deviceItem = (await DeviceEnumerator.Shared.VideoSourcesAsync()).FirstOrDefault(device => device.DisplayName == cbVideoInputDevice.SelectedValue.ToString());
                if (deviceItem == null)
                {
                    return;
                }

                var videoFormat = deviceItem.VideoFormats.FirstOrDefault(format => format.Name == cbVideoInputFormat.SelectedValue.ToString());
                if (videoFormat == null)
                {
                    return;
                }

                // build int range from tuple (min, max)    
                var frameRateList = videoFormat.GetFrameRateRangeAsStringList();
                foreach (var item in frameRateList)
                {
                    cbVideoInputFrameRate.Items.Add(item);
                }

                if (cbVideoInputFrameRate.Items.Count > 0)
                {
                    cbVideoInputFrameRate.SelectedIndex = 0;
                }
            }
        }

        /// <summary>
        /// Handles the Click event of the btStart control.
        /// Configures the engine with selected capture device settings and starts the stream.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            // Keep Start down while the start runs; Stop or a failed start re-enables it.
            btStart.IsEnabled = false;
            var started = false;

            try
            {
                edLog.Clear();

                // video source
                VideoCaptureDeviceSourceSettings videoSourceSettings = null;

                var deviceName = cbVideoInputDevice.Text;
                var format = cbVideoInputFormat.Text;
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

                            if (!string.IsNullOrEmpty(cbVideoInputFrameRate.Text))
                            {
                                videoSourceSettings.Format.FrameRate = new VideoFrameRate(Convert.ToDouble(cbVideoInputFrameRate.Text.Replace(',', '.'), CultureInfo.InvariantCulture));
                            }
                        }
                    }
                }

                _videoCapture.Video_Source = videoSourceSettings;

                // enable overlay manager
                _videoCapture.Video_Overlay_Enabled = true;
                _videoCapture.Debug_Mode = cbDebugMode.IsChecked == true;

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _videoCapture.StartAsync())
                {
                    // The window is closing: its teardown owns the engine, don't rebuild it after the SDK shuts down.
                    if (_closing)
                    {
                        return;
                    }

                    edLog.Text += "Failed to start the pipeline." + Environment.NewLine;

                    // A failed start disposes the overlay block wired into the pipeline: rebuild the engine
                    // with the listed overlays so the next Start works.
                    await DestroyEngineAsync();
                    CreateEngine();
                    foreach (var overlay in _overlays)
                    {
                        _videoCapture.Video_Overlay_Add(overlay);
                    }

                    return;
                }

                started = true;
                _timer.Start();
            }
            finally
            {
                if (!started)
                {
                    btStart.IsEnabled = true;
                }
            }
        }

        /// <summary>
        /// Handles the Click event of the btStop control.
        /// Stops the video capture engine.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            _timer.Stop();

            if (_videoCapture != null)
            {
                await _videoCapture.StopAsync();
            }

            btStart.IsEnabled = true;
        }

        /// <summary>
        /// Handles the Closing event of the Window control.
        /// Stops the engine and releases SDK resources.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="System.ComponentModel.CancelEventArgs"/> instance containing the event data.</param>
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

                if (_videoCapture != null)
                {
                    await _videoCapture.StopAsync();
                }

                await DestroyEngineAsync();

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
        /// Handles the Click event of the btAddImage control.
        /// Opens a file dialog to select an image or animated GIF and adds it to the overlay list.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private void btAddImage_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog();
            if (dlg.ShowDialog() == true)
            {
                if (dlg.FileName.ToLowerInvariant().EndsWith(".gif"))
                {
                    
                    var gif = new OverlayManagerGIF(dlg.FileName, new SkiaSharp.SKPoint(150, 150));
                    _videoCapture.Video_Overlay_Add(gif);
                    _overlays.Add(gif);
                    lbOverlays.Items.Add($"[GIF] {dlg.FileName}");
                }
                else
                {
                    var image = new OverlayManagerImage(dlg.FileName, 100, 100);
                    _videoCapture.Video_Overlay_Add(image);
                    _overlays.Add(image);
                    lbOverlays.Items.Add($"[Image] {dlg.FileName}");
                }
            }
        }

        /// <summary>
        /// Handles the Click event of the btAddText control.
        /// Adds a sample text overlay to the video stream.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private void btAddText_Click(object sender, RoutedEventArgs e)
        {
            var text = new OverlayManagerText("Hello world!", 100, 100);
            text.Color = SkiaSharp.SKColors.Red;
            text.Font.Size = 32;
            _videoCapture.Video_Overlay_Add(text);
            _overlays.Add(text);
            lbOverlays.Items.Add($"[Text] {text.Text}");
        }

        /// <summary>
        /// Handles the Click event of the btAddDynamicText control.
        /// Adds a text overlay whose content is rebuilt on every frame, the way a live readout of
        /// sensor values, the clock and the frame number is usually needed.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private void btAddDynamicText_Click(object sender, RoutedEventArgs e)
        {
            var text = new OverlayManagerText(string.Empty, 40, 40);
            text.Color = SkiaSharp.SKColors.Yellow;
            text.Font.Size = 28;

            // Called once per frame on the streaming thread, so keep it short and non-blocking.
            // Returning an unchanged string is cheap - the text layout is only re-measured when it differs.
            text.TextProvider = ts => "Camera 1\nOperator: demo\nREC\n"
                + $"Sensor {_sensorValue:F1}   {DateTime.Now:HH:mm:ss}   {ts:hh\\:mm\\:ss}";

            _videoCapture.Video_Overlay_Add(text);
            _overlays.Add(text);
            lbOverlays.Items.Add("[Text] dynamic");
        }

        /// <summary>
        /// Handles the Click event of the btAddLine control.
        /// Adds a sample line overlay to the video stream.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private void btAddLine_Click(object sender, RoutedEventArgs e)
        {
            var line = new OverlayManagerLine(new SkiaSharp.SKPoint(100, 100), new SkiaSharp.SKPoint(200, 200));
            line.Color = SkiaSharp.SKColors.Red;
            _videoCapture.Video_Overlay_Add(line);
            _overlays.Add(line);
            lbOverlays.Items.Add($"[Line] {line.Start.X}x{line.Start.Y} - {line.End.X}x{line.End.Y}");
        }

        /// <summary>
        /// Handles the Click event of the btAddRectangle control.
        /// Adds a sample rectangle overlay to the video stream.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private void btAddRectangle_Click(object sender, RoutedEventArgs e)
        {
            var rect = new OverlayManagerRectangle(new SkiaSharp.SKRect(100, 100, 200, 200));
            rect.Color = SkiaSharp.SKColors.Red;
            _videoCapture.Video_Overlay_Add(rect);
            _overlays.Add(rect);
            lbOverlays.Items.Add($"[Rectangle] {rect.Rectangle.Left}x{rect.Rectangle.Top} - {rect.Rectangle.Right}x{rect.Rectangle.Bottom}");
        }

        /// <summary>
        /// Handles the Click event of the btAddCircle control.
        /// Adds a sample circle overlay to the video stream.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private void btAddCircle_Click(object sender, RoutedEventArgs e)
        {
            var circle = new OverlayManagerCircle(new SkiaSharp.SKPoint(150, 150), 50);
            circle.Color = SkiaSharp.SKColors.Red;
            _videoCapture.Video_Overlay_Add(circle);
            _overlays.Add(circle);
            lbOverlays.Items.Add($"[Circle] {circle.Center.X}x{circle.Center.Y} - {circle.Radius}");
        }

        /// <summary>
        /// Handles the Click event of the btRemove control.
        /// Removes the selected overlay from the video stream and the UI list.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private void btRemove_Click(object sender, RoutedEventArgs e)
        {
            if (lbOverlays.SelectedIndex != -1)
            {
                _videoCapture.Video_Overlay_RemoveAt(lbOverlays.SelectedIndex);
                _overlays.RemoveAt(lbOverlays.SelectedIndex);
                lbOverlays.Items.RemoveAt(lbOverlays.SelectedIndex);
            }
        }
    }
}
