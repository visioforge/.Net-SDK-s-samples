using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;


namespace MediaBlocks_SMPTE_Effects_Demo_WPF
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK: the init and the device enumeration after it.
        private bool _loading;

        private bool _closeAfterInit;

        private System.Timers.Timer _timer;

        private volatile bool _timerFlag;

        /// <summary>
        /// The duration of the current file, shown in the time label after playback stops.
        /// </summary>
        private TimeSpan _duration;

        private MediaBlocksPipeline _pipeline;

        private VideoRendererBlock _videoRenderer;

        private AudioRendererBlock _audioRenderer;

        private UniversalSourceBlock _fileSource;

        private bool _isPlaying = false;

        public MainWindow()
        {
            InitializeComponent();
        }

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

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                // Populate transition type combo box
                PopulateTransitionTypes();

                UpdateUI();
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

        private void PopulateTransitionTypes()
        {
            comboTransitionType.Items.Clear();
            foreach (SMPTETransitionType transitionType in Enum.GetValues(typeof(SMPTETransitionType)))
            {
                comboTransitionType.Items.Add(new { Value = transitionType, Display = GetTransitionTypeDisplayName(transitionType) });
            }
            comboTransitionType.DisplayMemberPath = "Display";
            comboTransitionType.SelectedValuePath = "Value";
            comboTransitionType.SelectedIndex = 0; // Select first item (LeftToRight)
        }

        private string GetTransitionTypeDisplayName(SMPTETransitionType type)
        {
            switch (type)
            {
                case SMPTETransitionType.BarWipeLeftToRight: return "Bar Wipe Left to Right";
                case SMPTETransitionType.BarWipeTopToBottom: return "Bar Wipe Top to Bottom";
                case SMPTETransitionType.BoxWipeTopLeft: return "Box Wipe from Top-Left";
                case SMPTETransitionType.BoxWipeTopRight: return "Box Wipe from Top-Right";
                case SMPTETransitionType.BoxWipeBottomRight: return "Box Wipe from Bottom-Right";
                case SMPTETransitionType.BoxWipeBottomLeft: return "Box Wipe from Bottom-Left";
                case SMPTETransitionType.FourBoxWipeCornerIn: return "Four Box Wipe (Corner In)";
                case SMPTETransitionType.FourBoxWipeCornerOut: return "Four Box Wipe (Corner Out)";
                case SMPTETransitionType.BarnDoorVertical: return "Barn Door Vertical";
                case SMPTETransitionType.BarnDoorHorizontal: return "Barn Door Horizontal";
                case SMPTETransitionType.BoxWipeTopCenter: return "Box Wipe from Top Center";
                case SMPTETransitionType.BoxWipeRightCenter: return "Box Wipe from Right Center";
                case SMPTETransitionType.BoxWipeBottomCenter: return "Box Wipe from Bottom Center";
                case SMPTETransitionType.BoxWipeLeftCenter: return "Box Wipe from Left Center";
                case SMPTETransitionType.DiagonalTopLeft: return "Diagonal Top-Left";
                case SMPTETransitionType.DiagonalTopRight: return "Diagonal Top-Right";
                case SMPTETransitionType.BowtieVertical: return "Bowtie Vertical";
                case SMPTETransitionType.BowtieHorizontal: return "Bowtie Horizontal";
                case SMPTETransitionType.BarnDoorDiagonalBottomLeft: return "Barn Door Diagonal Bottom-Left";
                case SMPTETransitionType.BarnDoorDiagonalTopLeft: return "Barn Door Diagonal Top-Left";
                case SMPTETransitionType.MiscDiagonalDoubleBarnDoor: return "Diagonal Double Barn Door";
                case SMPTETransitionType.MiscDiagonalDiamond: return "Diagonal Diamond";
                case SMPTETransitionType.VeeDown: return "V-Shape Down";
                case SMPTETransitionType.VeeLeft: return "V-Shape Left";
                case SMPTETransitionType.VeeUp: return "V-Shape Up";
                case SMPTETransitionType.VeeRight: return "V-Shape Right";
                case SMPTETransitionType.BarnVeeDown: return "Barn V-Shape Down";
                case SMPTETransitionType.BarnVeeLeft: return "Barn V-Shape Left";
                case SMPTETransitionType.BarnVeeUp: return "Barn V-Shape Up";
                case SMPTETransitionType.BarnVeeRight: return "Barn V-Shape Right";
                case SMPTETransitionType.IrisRectangular: return "Iris Rectangular";
                case SMPTETransitionType.ClockwiseFrom12: return "Clock from 12 o'clock";
                case SMPTETransitionType.ClockwiseFrom3: return "Clock from 3 o'clock";
                case SMPTETransitionType.ClockwiseFrom6: return "Clock from 6 o'clock";
                case SMPTETransitionType.ClockwiseFrom9: return "Clock from 9 o'clock";
                case SMPTETransitionType.PinwheelTopBottomVertical: return "Pinwheel Top-Bottom Vertical";
                case SMPTETransitionType.PinwheelTopBottomHorizontal: return "Pinwheel Top-Bottom Horizontal";
                case SMPTETransitionType.PinwheelFourBlade: return "Pinwheel Four Blade";
                case SMPTETransitionType.FanCenterTop: return "Fan Center Top";
                case SMPTETransitionType.FanCenterRight: return "Fan Center Right";
                case SMPTETransitionType.DoubleFanFoldOutVertical: return "Double Fan Fold Out Vertical";
                case SMPTETransitionType.DoubleFanFoldOutHorizontal: return "Double Fan Fold Out Horizontal";
                case SMPTETransitionType.SingleSweepClockwiseTop: return "Single Sweep Clockwise Top";
                case SMPTETransitionType.SingleSweepClockwiseRight: return "Single Sweep Clockwise Right";
                case SMPTETransitionType.SingleSweepClockwiseBottom: return "Single Sweep Clockwise Bottom";
                case SMPTETransitionType.SingleSweepClockwiseLeft: return "Single Sweep Clockwise Left";
                case SMPTETransitionType.DoubleSweepParallelVertical: return "Double Sweep Parallel Vertical";
                case SMPTETransitionType.DoubleSweepParallelDiagonal: return "Double Sweep Parallel Diagonal";
                case SMPTETransitionType.DoubleSweepOppositeVertical: return "Double Sweep Opposite Vertical";
                case SMPTETransitionType.DoubleSweepOppositeHorizontal: return "Double Sweep Opposite Horizontal";
                case SMPTETransitionType.FanTop: return "Fan Top";
                case SMPTETransitionType.FanRight: return "Fan Right";
                case SMPTETransitionType.FanBottom: return "Fan Bottom";
                case SMPTETransitionType.FanLeft: return "Fan Left";
                case SMPTETransitionType.DoubleFanFoldInVertical: return "Double Fan Fold In Vertical";
                case SMPTETransitionType.DoubleFanFoldInHorizontal: return "Double Fan Fold In Horizontal";
                case SMPTETransitionType.SingleSweepClockwiseTopLeft: return "Single Sweep Clockwise Top-Left";
                case SMPTETransitionType.SingleSweepCounterClockwiseBottomLeft: return "Single Sweep Counter-Clockwise Bottom-Left";
                case SMPTETransitionType.SingleSweepClockwiseBottomRight: return "Single Sweep Clockwise Bottom-Right";
                case SMPTETransitionType.SingleSweepCounterClockwiseTopRight: return "Single Sweep Counter-Clockwise Top-Right";
                default: return type.ToString();
            }
        }

        private void UpdateUI()
        {
            btStart.IsEnabled = !_isPlaying;
            btStop.IsEnabled = _isPlaying;
            btPause.IsEnabled = _isPlaying;
            btResume.IsEnabled = _isPlaying;

            // Effect settings apply on Start.
            gbSettings.IsEnabled = !_isPlaying;
        }

        private void AddToLog(string txt)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                edLog.Text = edLog.Text + txt + Environment.NewLine;

                edLog.ScrollToEnd();
            }));
        }

        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            AddToLog($"Error: {e.Message}");
        }

        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            _isPlaying = false;

            Dispatcher.Invoke((Action)(() =>
            {
                _timer.Stop();
                tbTimeline.Value = 0;
                lbTime.Text = "00:00:00 | " + _duration.ToString("hh\\:mm\\:ss");
                UpdateUI();
            }));
        }

        private async Task<bool> CreateEngineAsync()
        {
            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;
            _pipeline.Debug_Mode = cbDebugMode.IsChecked == true;
            _pipeline.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

            // No audio output device: play the video only.
            _audioRenderer = null;
            var audioOutputDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.DirectSound)).FirstOrDefault();

            // The media info reader leaves out the output pads of streams the file does not have.
            _fileSource = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text), renderAudio: audioOutputDevice != null));
            if (_fileSource.VideoOutput == null)
            {
                AddToLog("The file has no video stream.");
                return false;
            }

            _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1);

            var transitionType = (SMPTETransitionType)comboTransitionType.SelectedValue;

            if (cbEnableSMPTE.IsChecked == true && cbUseSMPTEAlpha.IsChecked == true)
            {
                // SMPTE Alpha writes the transition mask at a fixed position into the alpha channel of one stream.
                var smpteAlpha = new SMPTEAlphaBlock(new SMPTEAlphaVideoEffect()
                {
                    Type = transitionType,
                    Border = (int)sliderBorder.Value,
                    Position = sliderPosition.Value,
                    Invert = cbInvert.IsChecked == true
                });

                _pipeline.Connect(_fileSource.VideoOutput, smpteAlpha.Input);
                _pipeline.Connect(smpteAlpha.Output, _videoRenderer.Input);
            }
            else if (cbEnableSMPTE.IsChecked == true)
            {
                // SMPTE wipes from its first input to its second over Duration. Both inputs need the same
                // video format, so the second one is the same video in grayscale, split off with a tee.
                var smpte = new SMPTEBlock(new SMPTEVideoEffect()
                {
                    Type = transitionType,
                    Border = (int)sliderBorder.Value,
                    Depth = sliderDepth.Value,
                    Duration = TimeSpan.FromSeconds(sliderDuration.Value),
                    Invert = cbInvert.IsChecked == true
                });

                var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                var grayscale = new GrayscaleBlock();

                _pipeline.Connect(_fileSource.VideoOutput, tee.Input);
                _pipeline.Connect(tee.Outputs[0], smpte.Input);
                _pipeline.Connect(tee.Outputs[1], grayscale.Input);
                _pipeline.Connect(grayscale.Output, smpte.Input2);
                _pipeline.Connect(smpte.Output, _videoRenderer.Input);
            }
            else
            {
                _pipeline.Connect(_fileSource.VideoOutput, _videoRenderer.Input);
            }

            if (_fileSource.AudioOutput != null)
            {
                _audioRenderer = new AudioRendererBlock(audioOutputDevice);
                _audioRenderer.Volume = tbVolume.Value / 100.0;
                _pipeline.Connect(_fileSource.AudioOutput, _audioRenderer.Input);
            }

            return true;
        }

        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            if (_timerFlag || _pipeline == null) return;

            _timerFlag = true;

            try
            {
                var position = await _pipeline.Position_GetAsync();
                var duration = await _pipeline.DurationAsync();

                Dispatcher.Invoke((Action)(() =>
                {
                    // Playback has stopped: keep the reset label.
                    if (!_timer.Enabled)
                    {
                        return;
                    }

                    // At the end of the file the pipeline may already report 0: keep the last real duration.
                    if (duration > TimeSpan.Zero)
                    {
                        _duration = duration;
                    }

                    tbTimeline.Maximum = (int)duration.TotalSeconds;

                    lbTime.Text = position.ToString("hh\\:mm\\:ss") + " | " + duration.ToString("hh\\:mm\\:ss");

                    if (tbTimeline.Maximum >= position.TotalSeconds)
                    {
                        tbTimeline.Value = (int)position.TotalSeconds;
                    }
                }));
            }
            catch (Exception ex)
            {
                AddToLog($"Timer error: {ex.Message}");
            }

            _timerFlag = false;
        }

        private async Task StopEngineAsync()
        {
            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                await _pipeline.StopAsync(true);
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }
        }

        private void DestroyEngine()
        {
            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                _pipeline.Stop(true);
                _pipeline.Dispose();
                _pipeline = null;
            }
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(edFilename.Text) || (!edFilename.Text.Contains("://") && !File.Exists(edFilename.Text)))
            {
                MessageBox.Show("Please select a file or enter a URL.");
                return;
            }

            edLog.Text = "";

            await StopEngineAsync();

            if (!await CreateEngineAsync())
            {
                return;
            }

            // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
            if (!await _pipeline.StartAsync())
            {
                AddToLog("Failed to start the pipeline.");
                try { await _pipeline.StopAsync(); _pipeline.ClearBlocks(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                await StopEngineAsync();
                _isPlaying = false;
                UpdateUI();
                return;
            }

            _isPlaying = true;
            _duration = TimeSpan.Zero;
            _timer.Start();

            UpdateUI();
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopEngineAsync();

            _isPlaying = false;
            _timer.Stop();
            tbTimeline.Value = 0;
            lbTime.Text = "00:00:00 | " + _duration.ToString("hh\\:mm\\:ss");

            UpdateUI();
        }

        private async void btPause_Click(object sender, RoutedEventArgs e)
        {
            if (_pipeline != null)
            {
                await _pipeline.PauseAsync();
            }
        }

        private async void btResume_Click(object sender, RoutedEventArgs e)
        {
            if (_pipeline != null)
            {
                await _pipeline.ResumeAsync();
            }
        }

        private async void tbTimeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_timerFlag || _pipeline == null) return;

            await _pipeline.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
        }

        private void tbVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_audioRenderer != null)
            {
                _audioRenderer.Volume = tbVolume.Value / 100.0;
            }
        }

        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog();
            dlg.Filter = "Video files|*.avi;*.mp4;*.wmv;*.mov;*.mkv;*.webm|All files|*.*";

            if (dlg.ShowDialog() == true)
            {
                edFilename.Text = dlg.FileName;
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            _timer?.Stop();

            DestroyEngine();

            VisioForgeX.DestroySDK();
        }
    }
}