using Microsoft.Win32;
using SkiaSharp;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks.Nvidia;
using VisioForge.Core.MediaInfoReaderX;
using VisioForge.Core.MediaPlayerX;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.VideoProcessing;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.AudioEffects;
using VisioForge.Core.Types.X.AudioRenderers;
using VisioForge.Core.Types.X.MediaPlayer;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;

namespace Main_Demo_MP_X_WPF
{
    /// <summary>
    /// The Media Player SDK X main demo window: playback of files and network streams with most of the SDK features.
    /// </summary>
    public partial class MainWindow : Window
    {
        private static readonly SKColor[] TextOverlayColors = { SKColors.White, SKColors.Yellow, SKColors.Red, SKColors.Green, SKColors.Blue, SKColors.Black };

        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };

        private MediaPlayerCoreX _player;

        // Set when the user presses Stop, so the OnStop it raises is not reported as the end of the file.
        private bool _stopRequested;

        // The timer is moving the timeline: that is not a seek.
        private bool _timelineUpdating;

        // The teardown is running or done; the second flag lets the final Close() through.
        private bool _closing;

        private bool _readyToClose;

        // The SDK is starting, Start runs (window disabled) or Read info runs (Start and Read info disabled); a close asked for meanwhile waits for it.
        private bool _loading;

        private bool _closeAfterInit;

        /// <summary>
        /// Initializes a new instance of the <see cref="MainWindow"/> class.
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();

            _timer.Tick += Timer_Tick;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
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

            Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "") + $" (SDK v{MediaPlayerCoreX.SDK_Version})";

            _player = new MediaPlayerCoreX(videoView1);
            _player.OnStop += Player_OnStop;
            _player.OnAudioVUMeter += Player_OnAudioVUMeter;
            _player.OnError += Player_OnError;
            _player.OnStreamsInfoAvailable += Player_OnStreamsInfoAvailable;

            foreach (var font in _player.Fonts)
            {
                cbTextOverlayFontName.Items.Add(font.Name);
            }

            if (cbTextOverlayFontName.Items.Count > 0)
            {
                cbTextOverlayFontName.SelectedIndex = 0;
            }

            foreach (var item in await _player.Audio_OutputDevicesAsync(AudioOutputDeviceAPI.DirectSound))
            {
                cbAudioOutputDevice.Items.Add(item.Name);
            }

            if (cbAudioOutputDevice.Items.Count > 0)
            {
                cbAudioOutputDevice.SelectedIndex = 0;
            }

            _loading = false;
            if (_closeAfterInit)
            {
                Close();
                return;
            }

            IsEnabled = true;
        }

        #region Playback

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            IsEnabled = false;
            _loading = true;
            try
            {
                if (string.IsNullOrWhiteSpace(edFilenameOrURL.Text))
                {
                    MessageBox.Show(this, "Please select a file or enter a URL.");
                    return;
                }

                mmLog.Clear();

                // A Start on a playing player stops it first; that stop is not the end of the file.
                _stopRequested = true;
                await _player.StopAsync();
                _stopRequested = false;

                ShowRate(1.0);
                _player.Debug_Mode = cbDebugMode.IsChecked == true;
                _player.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");
                var audioOutputDevice = (await _player.Audio_OutputDevicesAsync(AudioOutputDeviceAPI.DirectSound)).FirstOrDefault(device => device.Name == cbAudioOutputDevice.Text);

                // No audio output device: play the video only.
                _player.Audio_Play = cbPlayAudio.IsChecked == true && audioOutputDevice != null;
                _player.Audio_OutputDevice = audioOutputDevice != null ? new AudioRendererSettings(audioOutputDevice) : null;
                _player.Audio_OutputDevice_Volume = tbVolume1.Value / 100.0;
                _player.Subtitles_Enabled = cbSubtitlesEnabled.IsChecked == true;
                _player.Snapshot_Grabber_Enabled = true;

                AddAudioEffects();
                await AddVideoEffectsAsync();
                AddMotionDetection();
                AddBarcodeReader();

                bool opened;
                string source = edFilenameOrURL.Text;
                if (source.StartsWith("rtsp://", StringComparison.OrdinalIgnoreCase))
                {
                    var rtspSource = await RTSPSourceSettings.CreateAsync(new Uri(source), edRTSPUserName.Text, edRTSPPassword.Text, true);
                    rtspSource.Latency = TimeSpan.FromMilliseconds(tbRTSPLatency.Value);
                    rtspSource.RTPBlockSize = (int)tbRTSPRTPBlockSize.Value * 1024;
                    rtspSource.UDPBufferSize = (int)tbRTSPUDPBufferSize.Value * 1024;

                    switch (cbRTSPProtocol.SelectedIndex)
                    {
                        case 1:
                            rtspSource.AllowedProtocols = RTSPSourceProtocol.TCP;
                            break;
                        case 2:
                            rtspSource.AllowedProtocols = RTSPSourceProtocol.UDP;
                            break;
                        case 3:
                            rtspSource.AllowedProtocols = RTSPSourceProtocol.HTTP;
                            break;
                    }

                    opened = await _player.OpenAsync(rtspSource);
                }
                else
                {
                    var uri = ToUri(source);
                    if (uri == null)
                    {
                        MessageBox.Show(this, "Invalid filename or URL.");
                        return;
                    }

                    var uniSource = await UniversalSourceSettings.CreateAsync(uri);
                    opened = await _player.OpenAsync(uniSource);
                }

                if (!opened || !await _player.PlayAsync())
                {
                    MessageBox.Show(this, "Unable to open or play the source. The Log tab has the details.");
                    return;
                }

                volumeMeter1.Start();
                volumeMeter2.Start();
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
                if (_closeAfterInit)
                {
                    Close();
                }
            }
        }

        private async void btPause_Click(object sender, RoutedEventArgs e)
        {
            await _player.PauseAsync();
        }

        private async void btResume_Click(object sender, RoutedEventArgs e)
        {
            await _player.ResumeAsync();
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            _timer.Stop();

            _stopRequested = true;
            await _player.StopAsync();

            _player.Video_Effects_Clear();
        }

        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog();
            if (dlg.ShowDialog(this) == true)
            {
                edFilenameOrURL.Text = dlg.FileName;
            }
        }

        private async void Timer_Tick(object sender, EventArgs e)
        {
            // Leave the timeline alone while the user drags it.
            if (tbTimeline.IsMouseCaptureWithin)
            {
                return;
            }

            var position = await _player.Position_GetAsync();
            var duration = await _player.DurationAsync();

            _timelineUpdating = true;
            tbTimeline.Maximum = (int)duration.TotalSeconds;
            if (tbTimeline.Maximum >= position.TotalSeconds)
            {
                tbTimeline.Value = (int)position.TotalSeconds;
            }

            _timelineUpdating = false;

            lbTimeline.Text = position.ToString("hh\\:mm\\:ss") + " | " + duration.ToString("hh\\:mm\\:ss");
        }

        private async void tbTimeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_timelineUpdating || _player == null)
            {
                return;
            }

            try
            {
                await _player.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private void tbSpeed_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_player == null)
            {
                return;
            }

            // Rate 0 is not a playback rate: the slider passes over it. A rate the player rejects moves the slider back.
            var speed = tbSpeed.Value / 10.0;
            if (speed == 0)
            {
                return;
            }

            if (_player.Rate_Set(speed))
            {
                lbSpeed.Text = FormattableString.Invariant($"Speed: {speed:F1}");
            }
            else
            {
                ShowRate(_player.Rate_Get());
            }
        }

        private void btNextFrame_Click(object sender, RoutedEventArgs e)
        {
            _player.NextFrame();
            ShowRate(_player.Rate_Get());
        }

        private void btPrevFrame_Click(object sender, RoutedEventArgs e)
        {
            _player.PrevFrame();
            ShowRate(_player.Rate_Get());
        }

        /// <summary>
        /// Shows a rate the player already has, without setting it again.
        /// </summary>
        private void ShowRate(double rate)
        {
            tbSpeed.ValueChanged -= tbSpeed_ValueChanged;
            tbSpeed.Value = rate * 10;
            tbSpeed.ValueChanged += tbSpeed_ValueChanged;

            lbSpeed.Text = FormattableString.Invariant($"Speed: {rate:F1}");
        }

        private async void btSaveSnapshot_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { FileName = "snap.jpg" };
            if (dlg.ShowDialog(this) == true)
            {
                if (!await _player.Snapshot_SaveAsync(dlg.FileName, SKEncodedImageFormat.Jpeg))
                {
                    MessageBox.Show(this, "Unable to save the snapshot. Is a video playing?");
                }
            }
        }

        private void Player_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                _timer.Stop();

                volumeMeter1.Stop();
                volumeMeter1.Clear();
                volumeMeter2.Stop();
                volumeMeter2.Clear();

                // OnStop also reports a stop the user asked for; only the end of the file is "playback complete".
                if (_closing || _stopRequested)
                {
                    _stopRequested = false;
                    return;
                }

                MessageBox.Show(this, "Playback complete.");
            }));
        }

        private void Player_OnError(object sender, ErrorsEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                mmLog.AppendText(e.Message + Environment.NewLine);
            }));
        }

        private void Player_OnStreamsInfoAvailable(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                cbAudioStream.SelectionChanged -= cbAudioStream_SelectionChanged;
                cbAudioStream.Items.Clear();
                foreach (var item in _player.Audio_Streams)
                {
                    cbAudioStream.Items.Add(item);
                }

                if (cbAudioStream.Items.Count > 0)
                {
                    cbAudioStream.SelectedIndex = 0;
                }

                cbAudioStream.SelectionChanged += cbAudioStream_SelectionChanged;
            }));
        }

        private void Player_OnAudioVUMeter(object sender, VUMeterXEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                volumeMeter1.Amplitude = (float)e.MeterData.Peak[0];
                volumeMeter1.Update();

                if (e.MeterData.ChannelsCount > 1)
                {
                    volumeMeter2.Amplitude = (float)e.MeterData.Peak[1];
                    volumeMeter2.Update();
                }
            }));
        }

        #endregion

        #region Source settings, media info, audio output

        private void cbSubtitlesEnabled_Click(object sender, RoutedEventArgs e)
        {
            _player.Subtitles_Settings.Visible = cbSubtitlesEnabled.IsChecked == true;
            _player.Subtitles_Settings_Update();
        }

        private void cbSubtitlesCustomSettings_Click(object sender, RoutedEventArgs e)
        {
            _player.Subtitles_Settings.Font = cbSubtitlesCustomSettings.IsChecked == true
                ? new FontSettings(cbTextOverlayFontName.Text, cbTextOverlayFontFace.Text, Convert.ToInt32(cbTextOverlayFontSize.Text))
                : new FontSettings();
            _player.Subtitles_Settings_Update();
        }

        /// <summary>
        /// A URL as it is, a file path as a file URI; null for neither.
        /// </summary>
        private static Uri ToUri(string input)
        {
            if (Uri.TryCreate(input, UriKind.Absolute, out var uri))
            {
                return uri;
            }

            return File.Exists(input) ? new Uri(Path.GetFullPath(input)) : null;
        }

        private void btReadTags_Click(object sender, RoutedEventArgs e)
        {
            var tags = _player.Tags_Read(edFilenameOrURL.Text);

            mmInfo.Text = tags?.ToString() ?? "No tags read.";
        }

        private async void btReadInfo_Click(object sender, RoutedEventArgs e)
        {
            mmInfo.Clear();

            var input = edFilenameOrURL.Text;
            if (string.IsNullOrWhiteSpace(input))
            {
                mmInfo.AppendText("Please enter a filename or URL" + Environment.NewLine);
                return;
            }

            var uri = ToUri(input);
            if (uri == null)
            {
                mmInfo.AppendText("Invalid filename or URL" + Environment.NewLine);
                return;
            }

            btStart.IsEnabled = btReadInfo.IsEnabled = false;
            _loading = true;

            try
            {
                var infoReader = new MediaInfoReaderX(_player);
                if (!await infoReader.OpenAsync(uri))
                {
                    mmInfo.AppendText("Unable to read media info." + Environment.NewLine);
                    return;
                }

                if (infoReader.Info.VideoStreams.Count > 0)
                {
                    mmInfo.AppendText("Video streams" + Environment.NewLine);
                    foreach (var video in infoReader.Info.VideoStreams)
                    {
                        mmInfo.AppendText($"{CodecPrefix(video.Codec)}{video.Width}x{video.Height}, {video.FrameRate:F2} fps, Duration: {video.Duration}" + Environment.NewLine);
                    }
                }

                if (infoReader.Info.AudioStreams.Any())
                {
                    mmInfo.AppendText("Audio streams" + Environment.NewLine);
                    foreach (var audio in infoReader.Info.AudioStreams)
                    {
                        mmInfo.AppendText($"{CodecPrefix(audio.Codec)}{audio.SampleRate} Hz, {audio.Channels} channels, Duration: {audio.Duration}" + Environment.NewLine);
                    }
                }
            }
            catch (Exception ex)
            {
                mmInfo.AppendText(ex.Message + Environment.NewLine);
            }
            finally
            {
                _loading = false;
                btStart.IsEnabled = btReadInfo.IsEnabled = true;
                if (_closeAfterInit)
                {
                    Close();
                }
            }
        }

        /// <summary>
        /// The codec name to start a stream line with, empty when the reader has none.
        /// </summary>
        private static string CodecPrefix(string codec)
        {
            return string.IsNullOrEmpty(codec) ? string.Empty : codec + ", ";
        }

        private void tbVolume1_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_player != null)
            {
                _player.Audio_OutputDevice_Volume = tbVolume1.Value / 100.0;
            }
        }

        private void cbAudioStream_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_player.State == PlaybackState.Play && cbAudioStream.SelectedIndex >= 0)
            {
                _player.Audio_Stream_Select(_player.Audio_Streams[cbAudioStream.SelectedIndex]);
            }
        }

        #endregion

        #region Audio effects

        private void AddAudioEffects()
        {
            _player.Audio_Effects_Clear();

            AudioEffectUpdateAmplify();
            AudioEffectUpdateBalance();
            AudioEffectUpdateEcho();
            AudioEffectUpdateEqualizer();
        }

        private void AudioEffectUpdateAmplify()
        {
            if (_player == null)
            {
                return;
            }

            // Effects are found by name, so a new instance removes the one playing.
            if (cbAudAmplifyEnabled.IsChecked == true)
            {
                _player.Audio_Effects_AddOrUpdate(new AmplifyAudioEffect(tbAudAmplifyAmp.Value / 100.0));
            }
            else
            {
                _player.Audio_Effects_Remove(new AmplifyAudioEffect(tbAudAmplifyAmp.Value / 100.0));
            }
        }

        private void AudioEffectUpdateBalance()
        {
            if (_player == null)
            {
                return;
            }

            // Effects are found by name, so a new instance removes the one playing.
            if (cbAudBalanceEnabled.IsChecked == true)
            {
                _player.Audio_Effects_AddOrUpdate(new BalanceAudioEffect(tbAudBalanceLevel.Value / 10.0));
            }
            else
            {
                _player.Audio_Effects_Remove(new BalanceAudioEffect(tbAudBalanceLevel.Value / 10.0));
            }
        }

        private void AudioEffectUpdateEcho()
        {
            if (_player == null)
            {
                return;
            }

            var echo = new EchoAudioEffect(TimeSpan.FromMilliseconds(tbAudEchoDelay.Value))
            {
                Intensity = (float)(tbAudEchoIntensity.Value / 100.0),
                Feedback = (float)(tbAudEchoFeedback.Value / 100.0)
            };

            if (cbAudEchoEnabled.IsChecked == true)
            {
                _player.Audio_Effects_AddOrUpdate(echo);
            }
            else
            {
                _player.Audio_Effects_Remove(echo);
            }
        }

        private void AudioEffectUpdateEqualizer()
        {
            if (_player == null)
            {
                return;
            }

            var levels = new[] { tbAudEq0, tbAudEq1, tbAudEq2, tbAudEq3, tbAudEq4, tbAudEq5, tbAudEq6, tbAudEq7, tbAudEq8, tbAudEq9 }
                .Select(slider => Math.Round(slider.Value))
                .ToArray();

            if (cbAudEqualizerEnabled.IsChecked == true)
            {
                _player.Audio_Effects_AddOrUpdate(new Equalizer10AudioEffect(levels));
            }
            else
            {
                _player.Audio_Effects_Remove(new Equalizer10AudioEffect(levels));
            }
        }

        private void tbAudAmplifyAmp_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            AudioEffectUpdateAmplify();
        }

        private void tbAudBalanceLevel_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            AudioEffectUpdateBalance();
        }

        private void tbAudEcho_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            AudioEffectUpdateEcho();
        }

        private void btAudEqUpdate_Click(object sender, RoutedEventArgs e)
        {
            AudioEffectUpdateEqualizer();
        }

        private void cbAudAmplifyEnabled_Click(object sender, RoutedEventArgs e)
        {
            AudioEffectUpdateAmplify();
        }

        private void cbAudEqualizerEnabled_Click(object sender, RoutedEventArgs e)
        {
            AudioEffectUpdateEqualizer();
        }

        private void cbAudBalanceEnabled_Click(object sender, RoutedEventArgs e)
        {
            AudioEffectUpdateBalance();
        }

        private void cbAudEchoEnabled_Click(object sender, RoutedEventArgs e)
        {
            AudioEffectUpdateEcho();
        }

        #endregion

        #region Video effects

        private async Task AddNvidiaVsrAsync()
        {
            var modes = new[]
            {
                NvidiaVideoSuperResolutionMode.High,
                NvidiaVideoSuperResolutionMode.Ultra,
                NvidiaVideoSuperResolutionMode.DenoiseHigh,
                NvidiaVideoSuperResolutionMode.DeblurHigh,
            };

            var settings = new NvidiaVideoSuperResolutionSettings { Mode = modes[cbNvidiaVsrMode.SelectedIndex] };
            if (!NvidiaVideoSuperResolutionSettings.KeepsInputSize(settings.Mode))
            {
                if (!int.TryParse(edNvidiaVsrWidth.Text, out int width) || !int.TryParse(edNvidiaVsrHeight.Text, out int height))
                {
                    mmLog.AppendText("Invalid NVIDIA VSR size" + Environment.NewLine);
                    return;
                }

                settings.Width = width;
                settings.Height = height;
            }

            // Tells a missing runtime, a missing model and an unsupported GPU apart before playback.
            var availability = NvidiaVideoSuperResolutionBlock.CheckAvailability(settings);
            if (!availability.IsAvailable)
            {
                mmLog.AppendText($"NVIDIA VSR: {availability}" + Environment.NewLine);
                return;
            }

            await _player.Video_Effects_AddOrUpdateAsync(new NvidiaVideoSuperResolutionVideoEffect(settings));
        }

        private async Task AddNvidiaVfgAsync()
        {
            var settings = new NvidiaVideoFrameGenerationSettings
            {
                Multiplier = cbNvidiaVfgMultiplier.SelectedIndex == 1 ? NvidiaVideoFrameGenerationMultiplier.X4 : NvidiaVideoFrameGenerationMultiplier.X2,
            };

            // Tells a missing runtime, a missing model and an unsupported GPU apart before playback.
            var availability = NvidiaVideoFrameGenerationBlock.CheckAvailability(settings);
            if (!availability.IsAvailable)
            {
                mmLog.AppendText($"NVIDIA Video Frame Generation: {availability}" + Environment.NewLine);
                return;
            }

            await _player.Video_Effects_AddOrUpdateAsync(new NvidiaVideoFrameGenerationVideoEffect(settings));
        }

        private async Task AddNvidiaTrueHdrAsync()
        {
            if (!int.TryParse(edNvidiaTrueHdrPeak.Text, out int peak) || peak < 400 || peak > 2000)
            {
                mmLog.AppendText("NVIDIA TrueHDR: the peak luminance is 400 to 2000 nits." + Environment.NewLine);
                return;
            }

            var settings = new NvidiaTrueHdrSettings { PeakLuminance = peak };

            // Tells a missing runtime, a missing feature and an unsupported GPU apart before playback.
            var availability = NvidiaTrueHdrBlock.CheckAvailability(settings);
            if (!availability.IsAvailable)
            {
                mmLog.AppendText($"NVIDIA TrueHDR: {availability}" + Environment.NewLine);
                return;
            }

            // The video becomes HDR10: HDR on a display with HDR turned on in Windows, tone-mapped to SDR otherwise.
            await _player.Video_Effects_AddOrUpdateAsync(new NvidiaTrueHdrVideoEffect(settings));
        }

        private async Task AddVideoEffectsAsync()
        {
            // Effects queued while stopped by a box unticked since are not carried into this session.
            _player.Video_Effects_Clear();

            if (cbResizeEnabled.IsChecked == true)
            {
                if (!int.TryParse(edResizeWidth.Text, out int width) || !int.TryParse(edResizeHeight.Text, out int height))
                {
                    mmLog.AppendText("Invalid resize dimensions" + Environment.NewLine);
                }
                else
                {
                    var resize = new ResizeVideoEffect(width, height)
                    {
                        Letterbox = cbResizeLetterbox.IsChecked == true,
                        Method = (VideoScaleMethod)cbResizeMethod.SelectedIndex
                    };

                    await _player.Video_Effects_AddOrUpdateAsync(resize);
                }
            }

            if (cbNvidiaVsrEnabled.IsChecked == true)
            {
                await AddNvidiaVsrAsync();
            }

            if (cbNvidiaVfgEnabled.IsChecked == true)
            {
                await AddNvidiaVfgAsync();
            }

            if (cbNvidiaTrueHdrEnabled.IsChecked == true)
            {
                await AddNvidiaTrueHdrAsync();
            }

            if (cbDeinterlaceEnabled.IsChecked == true)
            {
                var deinterlace = new DeinterlaceVideoEffect
                {
                    DropOrphans = cbDeinterlaceDropOrphans.IsChecked == true,
                    IgnoreObscure = cbDeinterlaceIgnoreObscure.IsChecked == true,
                    FieldLayout = (DeinterlaceFieldLayout)cbDeinterlaceFieldLayout.SelectedIndex,
                    Fields = (DeinterlaceFields)cbDeinterlaceFields.SelectedIndex,
                    Locking = (DeinterlaceLocking)cbDeinterlaceLocking.SelectedIndex,
                    Method = (DeinterlaceMethods)cbDeinterlaceMethod.SelectedIndex,
                    Mode = (DeinterlaceMode)cbDeinterlaceMode.SelectedIndex
                };

                await _player.Video_Effects_AddOrUpdateAsync(deinterlace);
            }

            await UpdateColorBalanceAsync();
            await UpdateColorEffectAsync();
            await UpdateFlipRotateAsync();
            await UpdateGaussianBlurAsync();

            if (cbLUT.IsChecked == true)
            {
                await _player.Video_Effects_AddOrUpdateAsync(new LUTVideoEffect(edLUTFilename.Text));
            }

            if (cbTextOverlayEnabled.IsChecked == true)
            {
                await UpdateTextOverlayAsync();
            }

            if (cbImageOverlayEnabled.IsChecked == true)
            {
                await UpdateImageOverlayAsync();
            }
        }

        private async Task UpdateColorBalanceAsync()
        {
            if (_player == null)
            {
                return;
            }

            if (cbVideoBalanceEnabled.IsChecked != true)
            {
                await _player.Video_Effects_RemoveAsync(VideoBalanceVideoEffect.DefaultName);
            }
            else
            {
                var colorBalance = new VideoBalanceVideoEffect
                {
                    Brightness = tbVideoBrightness.Value / 100.0,
                    Contrast = tbVideoContrast.Value / 100.0,
                    Saturation = tbVideoSaturation.Value / 100.0,
                    Hue = tbVideoHue.Value / 100.0
                };

                await _player.Video_Effects_AddOrUpdateAsync(colorBalance);
            }
        }

        private async Task UpdateColorEffectAsync()
        {
            if (_player == null)
            {
                return;
            }

            if (cbColorEffectEnabled.IsChecked != true)
            {
                await _player.Video_Effects_RemoveAsync(ColorEffectsVideoEffect.DefaultName);
            }
            else
            {
                await _player.Video_Effects_AddOrUpdateAsync(new ColorEffectsVideoEffect((ColorEffectsPreset)cbColorEffect.SelectedIndex));
            }
        }

        private async Task UpdateFlipRotateAsync()
        {
            if (_player == null)
            {
                return;
            }

            if (cbFlipRotateEnabled.IsChecked != true)
            {
                await _player.Video_Effects_RemoveAsync(FlipRotateVideoEffect.DefaultName);
            }
            else
            {
                await _player.Video_Effects_AddOrUpdateAsync(new FlipRotateVideoEffect((VideoFlipRotateMethod)cbFlipRotate.SelectedIndex));
            }
        }

        private async Task UpdateGaussianBlurAsync()
        {
            if (_player == null)
            {
                return;
            }

            if (cbGaussianBlurEnabled.IsChecked != true)
            {
                await _player.Video_Effects_RemoveAsync(GaussianBlurVideoEffect.DefaultName);
            }
            else
            {
                await _player.Video_Effects_AddOrUpdateAsync(new GaussianBlurVideoEffect(tbGaussianBlur.Value / 10.0));
            }
        }

        private async Task UpdateTextOverlayAsync()
        {
            if (cbTextOverlayEnabled.IsChecked != true)
            {
                await _player.Video_Effects_RemoveAsync(TextOverlayVideoEffect.DefaultName);
                return;
            }

            var textOverlay = new TextOverlayVideoEffect
            {
                Mode = (TextOverlayMode)cbTextOverlayMode.SelectedIndex,
                Text = edTextOverlayText.Text,
                // The list ends with "Custom", which is 4 in TextOverlayHAlign.
                HorizontalAlignment = cbTextOverlayHAlign.SelectedIndex < 3 ? (TextOverlayHAlign)cbTextOverlayHAlign.SelectedIndex : TextOverlayHAlign.Custom,
                VerticalAlignment = (TextOverlayVAlign)cbTextOverlayVAlign.SelectedIndex,
                LineAignment = (TextOverlayLineAlign)cbTextOverlayLineAlign.SelectedIndex,

                // The list starts with "None", which is -1 in TextOverlayWrapMode.
                WrapMode = (TextOverlayWrapMode)(cbTextOverlayFontWrapMode.SelectedIndex - 1),
                AutoAjustSize = cbTextOverlayAutosize.IsChecked == true,
                Color = TextOverlayColors[cbTextOverlayColor.SelectedIndex],
                XPos = tbTextOverlayX.Value / 100.0,
                YPos = tbTextOverlayY.Value / 100.0,
                Font = new FontSettings(cbTextOverlayFontName.Text, cbTextOverlayFontFace.Text, Convert.ToInt32(cbTextOverlayFontSize.Text)),
                TimeFormat = "%H:%M"
            };

            await _player.Video_Effects_AddOrUpdateAsync(textOverlay);
        }

        private async Task UpdateImageOverlayAsync()
        {
            if (cbImageOverlayEnabled.IsChecked != true)
            {
                await _player.Video_Effects_RemoveAsync(ImageOverlayVideoEffect.DefaultName);
                return;
            }

            var filename = edImageOverlayFilename.Text;
            if (!File.Exists(filename))
            {
                MessageBox.Show(this, "Image logo file not found.");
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
                frame = BitmapFrame.Create(new Uri(Path.GetFullPath(filename)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Unable to read the logo file: " + ex.Message);
                return;
            }

            var imageOverlay = new ImageOverlayVideoEffect(filename)
            {
                Alpha = tbImageOverlayAlpha.Value / 100.0,
                X = x,
                Y = y,
                Width = frame.PixelWidth,
                Height = frame.PixelHeight
            };

            await _player.Video_Effects_AddOrUpdateAsync(imageOverlay);
        }

        private async void tbVideoBalance_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            await UpdateColorBalanceAsync();
        }

        private async void cbColorEffect_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            await UpdateColorEffectAsync();
        }

        private async void cbFlipRotate_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            await UpdateFlipRotateAsync();
        }

        private async void tbGaussianBlur_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            await UpdateGaussianBlurAsync();
        }

        private async void btTextOverlayUpdate_Click(object sender, RoutedEventArgs e)
        {
            await UpdateTextOverlayAsync();
        }

        private async void cbVideoBalanceEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateColorBalanceAsync();
        }

        private async void cbColorEffectEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateColorEffectAsync();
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

        private async void cbImageOverlayEnabled_Click(object sender, RoutedEventArgs e)
        {
            await UpdateImageOverlayAsync();
        }

        private void cbTextOverlayFontName_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var font = _player.Fonts.FirstOrDefault(f => f.Name == (string)cbTextOverlayFontName.SelectedItem);
            if (font == null)
            {
                return;
            }

            cbTextOverlayFontFace.Items.Clear();
            foreach (var face in font.Faces)
            {
                cbTextOverlayFontFace.Items.Add(face);
            }

            if (cbTextOverlayFontFace.Items.Count > 0)
            {
                cbTextOverlayFontFace.SelectedIndex = 0;
            }
        }

        private void btImageOverlayOpen_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*" };
            if (dlg.ShowDialog(this) == true)
            {
                edImageOverlayFilename.Text = dlg.FileName;
            }
        }

        private void btSelectLUTFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "LUT files|*.3dl;*.cube;*.dat;*.m3d;*.csp|All files|*.*" };
            if (dlg.ShowDialog(this) == true)
            {
                edLUTFilename.Text = dlg.FileName;
            }
        }

        #endregion

        #region Motion detection and barcode reader

        private void AddMotionDetection()
        {
            _player.OnMotionDetection -= Player_OnMotionDetection;

            if (cbMotionDetection.IsChecked == true)
            {
                _player.OnMotionDetection += Player_OnMotionDetection;

                _player.Motion_Detection = new MotionDetectionExSettings
                {
                    ProcessorType = (MotionProcessorType)cbMotionDetectionProcessor.SelectedIndex,
                    DetectorType = (MotionDetectorType)cbMotionDetectionDetector.SelectedIndex
                };
            }
            else
            {
                _player.Motion_Detection = null;
            }
        }

        private void AddBarcodeReader()
        {
            _player.OnBarcodeDetected -= Player_OnBarcodeDetected;

            if (cbBarcodeDetectionEnabled.IsChecked == true)
            {
                _player.Barcode_Reader = new BarcodeReaderSettings
                {
                    Enabled = true,
                    Type = (BarcodeType)cbBarcodeType.SelectedIndex
                };

                _player.OnBarcodeDetected += Player_OnBarcodeDetected;
            }
            else
            {
                _player.Barcode_Reader = null;
            }
        }

        private void Player_OnMotionDetection(object sender, MotionDetectionExEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                pbMotionLevel.Value = e.Level * 100;
            }));
        }

        private void Player_OnBarcodeDetected(object sender, BarcodeEventArgs e)
        {
            // Report the first barcode only.
            e.DetectorEnabled = false;

            var metadata = string.Join(Environment.NewLine, e.Metadata.Select(o => o.Key + ": " + o.Value));
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edBarcode.Text = e.Value;
                edBarcodeMetadata.Text = metadata;
            }));
        }

        #endregion

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts, Start opens a source or Read info reads: the window closes once they end.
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

            if (_player != null)
            {
                await _player.StopAsync();
                await _player.DisposeAsync();
            }

            VisioForgeX.DestroySDK();

            _readyToClose = true;
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }
}
