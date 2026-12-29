using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.SimplePlayerX;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using System.Diagnostics;

namespace MediaBlocks_Simple_Player_Core_Demo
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
        /// The timer.
        /// </summary>
        private System.Timers.Timer _timer;

        /// <summary>
        /// The timer flag.
        /// </summary>
        private volatile bool _timerFlag;

        /// <summary>
        /// The duration of the current file, shown in the time label after playback stops.
        /// </summary>
        private TimeSpan _duration;

        /// <summary>
        /// The simple player core.
        /// </summary>
        private SimplePlayerCoreX _simplePlayer;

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
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                this.IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                _timer = new System.Timers.Timer(500);
                _timer.Elapsed += _timer_Elapsed;

                Title += $" (SDK v{MediaBlocksPipeline.SDK_Version})";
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
        /// Player on error.
        /// </summary>
        private void Player_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                edLog.Text = edLog.Text + e.Message + Environment.NewLine;
            }));
        }

        /// <summary>
        /// Pipeline on stop.
        /// </summary>
        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                _timer.Stop();
                tbTimeline.Value = 0;
                lbTime.Text = "00:00:00 | " + _duration.ToString("hh\\:mm\\:ss");
            }));
        }

        /// <summary>
        /// Timer elapsed.
        /// </summary>
        private async void _timer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            try
            {
                _timerFlag = true;

                var position = await _simplePlayer.Position_GetAsync();
                var duration = await _simplePlayer.DurationAsync();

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

                _timerFlag = false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Destroy engine async.
        /// </summary>
        private async Task DestroyEngineAsync()
        {
            if (_simplePlayer != null)
            {
                _simplePlayer.OnError -= Player_OnError;
                _simplePlayer.OnStop -= Pipeline_OnStop;
                await _simplePlayer.StopAsync();
                await _simplePlayer.DisposeAsync();
                _simplePlayer = null;
            }
        }

        /// <summary>
        /// Handles the bt select file click event.
        /// </summary>
        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog();
            if (dialog.ShowDialog() == true)
            {
                edFilename.Text = dialog.FileName;
            }
        }

        /// <summary>
        /// Tb timeline value changed.
        /// </summary>
        private async void tbTimeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            try
            {
                if (!_timerFlag && _simplePlayer != null)
                {
                    await _simplePlayer.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
                }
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
                if (string.IsNullOrWhiteSpace(edFilename.Text) || (!edFilename.Text.Contains("://") && !File.Exists(edFilename.Text)))
                {
                    MessageBox.Show("Please select a file or enter a URL.");
                    return;
                }

                btStart.IsEnabled = false;

                _timer.Stop();

                edLog.Clear();

                await DestroyEngineAsync();

                VideoView1.SetNativeRendering(true);

                _simplePlayer = new SimplePlayerCoreX(VideoView1);
                _simplePlayer.Audio_Streams_MixAll = cbPlayAllAudioStreams.IsChecked == true;

                _simplePlayer.OnStreamsInfoAvailable += _simplePlayer_OnStreamsInfoAvailable;
                _simplePlayer.OnError += Player_OnError;
                _simplePlayer.OnStop += Pipeline_OnStop;

                // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
                if (!await _simplePlayer.StartAsync(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text))))
                {
                    edLog.Text += "Failed to start the pipeline." + Environment.NewLine;
                    try { await _simplePlayer.StopAsync(); } catch (Exception ex) { Debug.WriteLine(ex); }
                    await DestroyEngineAsync();

                    // The previous session's timer stops too.
                    _timer.Stop();
                    tbTimeline.Value = 0;
                    lbTime.Text = "00:00:00 | 00:00:00";
                    return;
                }

                _duration = TimeSpan.Zero;
                _timer.Start();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
            finally
            {
                btStart.IsEnabled = true;
            }
        }

        /// <summary>
        /// Handles the simple player on streams info available event.
        /// </summary>
        private void _simplePlayer_OnStreamsInfoAvailable(object sender, EventArgs e)
        {
            Dispatcher.Invoke((Action)(() =>
            {
                cbAudioStream.Items.Clear();
                cbVideoStream.Items.Clear();

                foreach (var stream in _simplePlayer.Video_Streams)
                {
                    cbVideoStream.Items.Add(stream);
                }

                foreach (var stream in _simplePlayer.Audio_Streams)
                {
                    cbAudioStream.Items.Add(stream);
                }

                if (cbAudioStream.Items.Count > 0)
                {
                    cbAudioStream.SelectedIndex = 0;
                }

                if (cbVideoStream.Items.Count > 0)
                {
                    cbVideoStream.SelectedIndex = 0;
                }
            }));
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _timer.Stop();

                if (_simplePlayer != null)
                {
                    //_simplePlayer.Debug_SavePipeline("before-stop");
                    await _simplePlayer.StopAsync();
                    await DestroyEngineAsync();

                    _simplePlayer = null;
                }            

                tbTimeline.Value = 0;
                lbTime.Text = "00:00:00 | " + _duration.ToString("hh\\:mm\\:ss");
            }
            catch (Exception ex)
            {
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
                await _simplePlayer.PauseAsync();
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
                await _simplePlayer.ResumeAsync();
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

                await DestroyEngineAsync(); 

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
        /// Tb volume value changed.
        /// </summary>
        private void tbVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_simplePlayer == null)
            {
                return;
            }

            _simplePlayer.Audio_Volume = tbVolume.Value / 100.0;
        }

        /// <summary>
        /// Handles the bt select video stream click event.
        /// </summary>
        private void btSelectVideoStream_Click(object sender, RoutedEventArgs e)
        {
            if (_simplePlayer == null || cbVideoStream.SelectedIndex == -1 || _simplePlayer.State != VisioForge.Core.Types.PlaybackState.Play)
            {
                return;
            }

            _simplePlayer.Video_Stream_Select(_simplePlayer.Video_Streams[cbVideoStream.SelectedIndex]);
        }

        /// <summary>
        /// Handles the bt select audio stream click event.
        /// </summary>
        private void btSelectAudioStream_Click(object sender, RoutedEventArgs e)
        {
            if (_simplePlayer == null || cbAudioStream.SelectedIndex == -1 || _simplePlayer.State != VisioForge.Core.Types.PlaybackState.Play)
            {
                return;
            }

            _simplePlayer.Audio_Stream_Select(_simplePlayer.Audio_Streams[cbAudioStream.SelectedIndex]);
        }
    }
}
