using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.Sources;
using System.Diagnostics;

namespace MediaBlocks_DataMatrix_Detection_Demo_WPF
{
    /// <summary>
    /// Represents the DataMatrix information.
    /// </summary>
    public class DataMatrixInfo : INotifyPropertyChanged
    {
        private string _value;

        private string _timestamp;

        private long _frameNumber;

        private int _rows;

        private int _cols;

        private string _topLeft;

        private string _topRight;

        private string _bottomLeft;

        private string _bottomRight;

        /// <summary>
        /// Gets or sets the value.
        /// </summary>
        public string Value
        {
            get => _value;
            set
            {
                _value = value;
                OnPropertyChanged(nameof(Value));
            }
        }

        /// <summary>
        /// Gets or sets the timestamp.
        /// </summary>
        public string Timestamp
        {
            get => _timestamp;
            set
            {
                _timestamp = value;
                OnPropertyChanged(nameof(Timestamp));
            }
        }

        /// <summary>
        /// Gets or sets the frame number.
        /// </summary>
        public long FrameNumber
        {
            get => _frameNumber;
            set
            {
                _frameNumber = value;
                OnPropertyChanged(nameof(FrameNumber));
            }
        }

        /// <summary>
        /// Gets or sets the rows.
        /// </summary>
        public int Rows
        {
            get => _rows;
            set
            {
                _rows = value;
                OnPropertyChanged(nameof(Rows));
            }
        }

        /// <summary>
        /// Gets or sets the columns.
        /// </summary>
        public int Cols
        {
            get => _cols;
            set
            {
                _cols = value;
                OnPropertyChanged(nameof(Cols));
            }
        }

        /// <summary>
        /// Gets or sets the top left corner.
        /// </summary>
        public string TopLeft
        {
            get => _topLeft;
            set
            {
                _topLeft = value;
                OnPropertyChanged(nameof(TopLeft));
            }
        }

        /// <summary>
        /// Gets or sets the top right corner.
        /// </summary>
        public string TopRight
        {
            get => _topRight;
            set
            {
                _topRight = value;
                OnPropertyChanged(nameof(TopRight));
            }
        }

        /// <summary>
        /// Gets or sets the bottom left corner.
        /// </summary>
        public string BottomLeft
        {
            get => _bottomLeft;
            set
            {
                _bottomLeft = value;
                OnPropertyChanged(nameof(BottomLeft));
            }
        }

        /// <summary>
        /// Gets or sets the bottom right corner.
        /// </summary>
        public string BottomRight
        {
            get => _bottomRight;
            set
            {
                _bottomRight = value;
                OnPropertyChanged(nameof(BottomRight));
            }
        }

        /// <summary>
        /// Occurs when a property value changes.
        /// </summary>
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>
        /// On property changed.
        /// </summary>
        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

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

        /// <summary>
        /// The pipeline.
        /// </summary>
        private MediaBlocksPipeline _pipeline;

        /// <summary>
        /// The video renderer.
        /// </summary>
        private VideoRendererBlock _videoRenderer;

        /// <summary>
        /// The video source.
        /// </summary>
        private SystemVideoSourceBlock _videoSource;

        /// <summary>
        /// The DataMatrix decoder.
        /// </summary>
        private DataMatrixDecoderBlock _dataMatrixDecoder;

        /// <summary>
        /// The timer.
        /// </summary>
        private System.Timers.Timer _timer;

        /// <summary>
        /// The DataMatrix codes collection.
        /// </summary>
        private ObservableCollection<DataMatrixInfo> _dataMatrixCodes = new ObservableCollection<DataMatrixInfo>();

        /// <summary>
        /// The detection count.
        /// </summary>
        private int _detectionCount = 0;

        /// <summary>
        /// Initializes a new instance of the <see cref="MainWindow"/> class.
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();
            lbDataMatrixCodes.ItemsSource = _dataMatrixCodes;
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
                // Check if DataMatrix detection is available
                //if (!DataMatrixDecoderBlock.IsAvailable())
                //{
                //    MessageBox.Show(this, "DataMatrix detection is not available. Please ensure LibDMTX is installed.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                //    Close();
                //    return;
                //}

                // We have to initialize the engine on start
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                DeviceEnumerator.Shared.OnVideoSourceAdded += DeviceEnumerator_OnVideoSourceAdded;

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                _pipeline = new MediaBlocksPipeline();
                _pipeline.OnError += Pipeline_OnError;

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                await DeviceEnumerator.Shared.StartVideoSourceMonitorAsync();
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
                                videoSourceSettings.Format.FrameRate = new VideoFrameRate(Convert.ToDouble(cbVideoFrameRate.Text));
                            }
                        }
                    }
                }

                _videoSource = new SystemVideoSourceBlock(videoSourceSettings);

                // video renderer
                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1) { IsSync = false };

                // DataMatrix decoder with passthrough for video preview
                _dataMatrixDecoder = new DataMatrixDecoderBlock(true, VideoFormatX.RGBA);

                // Configure DataMatrix decoder settings
                _dataMatrixDecoder.FrameSkip = (int)slFrameSkip.Value;
                _dataMatrixDecoder.DecodeTimeoutMs = (int)slTimeout.Value;
                _dataMatrixDecoder.MaxCodes = (int)slMaxCodes.Value;
                _dataMatrixDecoder.EnableDebugLogging = cbDebugLogging.IsChecked == true;

                // Subscribe to DataMatrix detection events
                _dataMatrixDecoder.OnDataMatrixDetected += DataMatrixDecoder_OnDataMatrixDetected;

                // connect pipeline
                _pipeline.Connect(_videoSource.Output, _dataMatrixDecoder.Input);
                _pipeline.Connect(_dataMatrixDecoder.Output, _videoRenderer.Input);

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
        /// Data matrix decoder on data matrix detected.
        /// </summary>
        private void DataMatrixDecoder_OnDataMatrixDetected(object sender, DataMatrixDecoderEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                var dataMatrixInfo = new DataMatrixInfo
                {
                    Value = e.DecodedText,
                    Timestamp = e.Timestamp.ToString(@"hh\:mm\:ss\.fff"),
                    FrameNumber = e.FrameNumber,
                    Rows = e.SymbolInfo?.Rows ?? 0,
                    Cols = e.SymbolInfo?.Cols ?? 0
                };

                // Corners go counter-clockwise from the symbol's bottom-left: Corner0 bottom-left,
                // Corner1 bottom-right, Corner2 top-right, Corner3 top-left.
                if (e.Corners != null)
                {
                    if (e.Corners.Corner3 != null)
                        dataMatrixInfo.TopLeft = $"{e.Corners.Corner3.X:F0},{e.Corners.Corner3.Y:F0}";
                    if (e.Corners.Corner2 != null)
                        dataMatrixInfo.TopRight = $"{e.Corners.Corner2.X:F0},{e.Corners.Corner2.Y:F0}";
                    if (e.Corners.Corner0 != null)
                        dataMatrixInfo.BottomLeft = $"{e.Corners.Corner0.X:F0},{e.Corners.Corner0.Y:F0}";
                    if (e.Corners.Corner1 != null)
                        dataMatrixInfo.BottomRight = $"{e.Corners.Corner1.X:F0},{e.Corners.Corner1.Y:F0}";
                }

                _dataMatrixCodes.Insert(0, dataMatrixInfo);

                // Keep only last 100 DataMatrix codes
                if (_dataMatrixCodes.Count > 100)
                {
                    _dataMatrixCodes.RemoveAt(_dataMatrixCodes.Count - 1);
                }

                _detectionCount++;
                lbDetectionCount.Text = $"DataMatrix codes detected: {_detectionCount}";
                
                // Display last detection with proper length check
                var displayValue = dataMatrixInfo.Value ?? string.Empty;
                if (displayValue.Length > 50)
                {
                    lbLastDetection.Text = $"Last: {displayValue.Substring(0, 50)}...";
                }
                else
                {
                    lbLastDetection.Text = $"Last: {displayValue}";
                }

                mmLog.Text = mmLog.Text + $"[{dataMatrixInfo.Timestamp}] DataMatrix ({dataMatrixInfo.Rows}x{dataMatrixInfo.Cols}): {e.DecodedText}" + Environment.NewLine;
            });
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

                if (_dataMatrixDecoder != null)
                {
                    _dataMatrixDecoder.OnDataMatrixDetected -= DataMatrixDecoder_OnDataMatrixDetected;
                }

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

                    if (_dataMatrixDecoder != null)
                    {
                        _dataMatrixDecoder.OnDataMatrixDetected -= DataMatrixDecoder_OnDataMatrixDetected;
                    }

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
                    var deviceName = cbVideoInput.SelectedValue?.ToString();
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
        /// Handles the bt clear data matrix click event.
        /// </summary>
        private void btClearDataMatrix_Click(object sender, RoutedEventArgs e)
        {
            _dataMatrixCodes.Clear();
            _detectionCount = 0;
            lbDetectionCount.Text = "DataMatrix codes detected: 0";
            lbLastDetection.Text = "";
        }

        /// <summary>
        /// Sl frame skip value changed.
        /// </summary>
        private void slFrameSkip_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (lbFrameSkipValue != null)
            {
                lbFrameSkipValue.Content = ((int)e.NewValue).ToString();
                
                if (_dataMatrixDecoder != null)
                {
                    _dataMatrixDecoder.FrameSkip = (int)e.NewValue;
                }
            }
        }

        /// <summary>
        /// Sl timeout value changed.
        /// </summary>
        private void slTimeout_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (lbTimeoutValue != null)
            {
                lbTimeoutValue.Content = ((int)e.NewValue).ToString();
                
                if (_dataMatrixDecoder != null)
                {
                    _dataMatrixDecoder.DecodeTimeoutMs = (int)e.NewValue;
                }
            }
        }

        /// <summary>
        /// Sl max codes value changed.
        /// </summary>
        private void slMaxCodes_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (lbMaxCodesValue != null)
            {
                lbMaxCodesValue.Content = ((int)e.NewValue).ToString();
                
                if (_dataMatrixDecoder != null)
                {
                    _dataMatrixDecoder.MaxCodes = (int)e.NewValue;
                }
            }
        }
    }
}