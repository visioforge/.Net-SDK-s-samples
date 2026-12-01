

using System.Linq;

namespace Main_Demo
{
    using System;
    using System.Drawing;
    using System.Drawing.Imaging;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;
    using VisioForge.Core.MediaInfoReaderX;
    using VisioForge.Core.MediaPlayerX;
    using VisioForge.Core.Types;
    using VisioForge.Core.Types.Events;
    using VisioForge.Core.Types.X;
    using VisioForge.Core.Types.X.AudioEffects;
    using VisioForge.Core.Types.X.VideoEffects;
    using VisioForge.Core.Types.VideoProcessing;
    using FontStyle = VisioForge.Core.Types.X.VideoEffects.FontStyle;
    using VisioForge.Core.Helpers;
    using VisioForge.Core.Types.X.MediaPlayer;
    using VisioForge.Core.Types.X.Sources;
    using VisioForge.Core.Types.X.Output;
    using System.Threading.Tasks;
    using VisioForge.Core;
    using VisioForge.Core.Types.X.AudioRenderers;

    /// <summary>
    /// The main demo form class.
    /// </summary>
    public partial class Form1 : Form
    {
        /// <summary>
        /// The media player instance.
        /// </summary>
        private MediaPlayerCoreX _player;

        /// <summary>
        /// Flag to indicate if the form is closing.
        /// </summary>
        private volatile bool _closing;

        /// <summary>
        /// Set when the user presses Stop, so the OnStop it raises is not reported as the end of the file.
        /// </summary>
        private bool _stopRequested;

        /// <summary>
        /// Initializes a new instance of the <see cref="Form1"/> class.
        /// </summary>
        public Form1()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Audio effect update amplify.
        /// </summary>
        private void AudioEffectUpdateAmplify()
        {
            if (cbAudAmplifyEnabled.Checked)
            {
                var amplify = new AmplifyAudioEffect(tbAudAmplifyAmp.Value / 100.0);
                _player.Audio_Effects_AddOrUpdate(amplify);
            }
        }

        /// <summary>
        /// Audio effect update balance.
        /// </summary>
        private void AudioEffectUpdateBalance()
        {
            if (cbAudBalanceEnabled.Checked)
            {
                var balance = new BalanceAudioEffect(tbAudBalanceLevel.Value / 10.0);
                _player.Audio_Effects_AddOrUpdate(balance);
            }
        }

        /// <summary>
        /// Audio effect update echo.
        /// </summary>
        private void AudioEffectUpdateEcho()
        {
            if (cbAudEchoEnabled.Checked)
            {
                var echo = new EchoAudioEffect(TimeSpan.FromMilliseconds(tbAudEchoDelay.Value))
                {
                    Intensity = this.tbAudEchoIntensity.Value / 100.0f,
                    Feedback = this.tbAudEchoFeedback.Value / 100.0f
                };

                _player.Audio_Effects_AddOrUpdate(echo);
            }
        }

        /// <summary>
        /// Audio effect update equalizer.
        /// </summary>
        private void AudioEffectUpdateEqualizer()
        {
            if (cbAudEqualizerEnabled.Checked)
            {
                var levels = new double[10];
                levels[0] = tbAudEq0.Value;
                levels[1] = tbAudEq1.Value;
                levels[2] = tbAudEq2.Value;
                levels[3] = tbAudEq3.Value;
                levels[4] = tbAudEq4.Value;
                levels[5] = tbAudEq5.Value;
                levels[6] = tbAudEq6.Value;
                levels[7] = tbAudEq7.Value;
                levels[8] = tbAudEq8.Value;
                levels[9] = tbAudEq9.Value;

                var eq = new Equalizer10AudioEffect(levels);
                _player.Audio_Effects_AddOrUpdate(eq);
            }
        }

        /// <summary>
        /// Add audio effects.
        /// </summary>
        private void AddAudioEffects()
        {
            _player.Audio_Effects_Clear();

            AudioEffectUpdateAmplify();
            AudioEffectUpdateBalance();
            AudioEffectUpdateEcho();
            AudioEffectUpdateEqualizer();
        }

        /// <summary>
        /// Add video effects async.
        /// </summary>
        private async Task AddVideoEffectsAsync()
        {
            if (cbResizeEnabled.Checked)
            {
                if (!int.TryParse(edResizeWidth.Text, out int width) || !int.TryParse(edResizeHeight.Text, out int height))
                {
                    mmLog.Text += "Invalid resize dimensions" + Environment.NewLine;
                }
                else
                {
                    var resize = new ResizeVideoEffect(width, height)
                    {
                        Letterbox = cbResizeLetterbox.Checked,
                        Method = (VideoScaleMethod)cbResizeMethod.SelectedIndex
                    };

                    await _player.Video_Effects_AddOrUpdateAsync(resize);
                }
            }

            if (cbDeinterlaceEnabled.Checked)
            {
                await UpdateDeinterlaceAsync();
            }

            if (cbVideoBalanceEnabled.Checked)
            {
                await UpdateColorBalanceAsync();
            }

            if (cbColorEffectEnabled.Checked)
            {
                await UpdateColorEffectAsync();
            }

            if (cbFlipRotateEnabled.Checked)
            {
                await UpdateFlipRotateAsync();
            }

            if (cbGaussianBlurEnabled.Checked)
            {
                await UpdateGaussianBlurAsync();
            }

            if (cbLUT.Checked)
            {
                var lut = new LUTVideoEffect(edLUTFilename.Text);
                await _player.Video_Effects_AddOrUpdateAsync(lut);
            }

            if (cbTextOverlayEnabled.Checked)
            {
                await UpdateTextOverlayAsync();
            }

            if (cbImageOverlayEnabled.Checked)
            {
                await UpdateImageOverlayAsync();
            }
        }

        /// <summary>
        /// Update image overlay async.
        /// </summary>
        private async Task UpdateImageOverlayAsync()
        {
            if (cbImageOverlayEnabled.Checked)
            {
                var filename = edImageOverlayFilename.Text;
                if (!File.Exists(filename))
                {
                    MessageBox.Show(this, "Image logo file not found.");
                    return;
                }

                var imageOverlay = new ImageOverlayVideoEffect(filename)
                {
                    Alpha = tbImageOverlayAlpha.Value / 100.0,
                    X = Convert.ToInt32(edImageOverlayX.Text),
                    Y = Convert.ToInt32(edImageOverlayY.Text)
                };

                // Use FileStream with validateImageData: false to read dimensions without loading full image
                using (var fs = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var img = Image.FromStream(fs, false, false))
                {
                    imageOverlay.Width = img.Width;
                    imageOverlay.Height = img.Height;
                }

                await _player.Video_Effects_AddOrUpdateAsync(imageOverlay);
            }
            else
            {
                await _player.Video_Effects_RemoveAsync(ImageOverlayVideoEffect.DefaultName);
            }
        }

        /// <summary>
        /// Update gaussian blur async.
        /// </summary>
        private async Task UpdateGaussianBlurAsync()
        {
            if (cbGaussianBlurEnabled.Checked)
            {
                var blur = new GaussianBlurVideoEffect(tbGaussianBlur.Value / 10.0);
                await _player.Video_Effects_AddOrUpdateAsync(blur);
            }
        }

        /// <summary>
        /// Update color balance async.
        /// </summary>
        private async Task UpdateColorBalanceAsync()
        {
            if (cbVideoBalanceEnabled.Checked)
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

        /// <summary>
        /// Update color effect async.
        /// </summary>
        private async Task UpdateColorEffectAsync()
        {
            if (cbColorEffectEnabled.Checked)
            {
                var colorEffect = new ColorEffectsVideoEffect((ColorEffectsPreset)cbColorEffect.SelectedIndex);
                await _player.Video_Effects_AddOrUpdateAsync(colorEffect);
            }
        }

        /// <summary>
        /// Update flip rotate async.
        /// </summary>
        private async Task UpdateFlipRotateAsync()
        {
            if (cbFlipRotateEnabled.Checked)
            {
                var flipRotate = new FlipRotateVideoEffect((VideoFlipRotateMethod)cbFlipRotate.SelectedIndex);
                await _player.Video_Effects_AddOrUpdateAsync(flipRotate);
            }
        }

        /// <summary>
        /// Update deinterlace async.
        /// </summary>
        private async Task UpdateDeinterlaceAsync()
        {
            if (cbDeinterlaceEnabled.Checked)
            {
                var deinterlace = new DeinterlaceVideoEffect
                {
                    DropOrphans = cbDeinterlaceDropOrphans.Checked,
                    IgnoreObscure = cbDeinterlaceIgnoreObscure.Checked,
                    FieldLayout = (DeinterlaceFieldLayout)cbDeinterlaceFieldLayout.SelectedIndex,
                    Fields = (DeinterlaceFields)cbDeinterlaceFields.SelectedIndex,
                    Locking = (DeinterlaceLocking)cbDeinterlaceLocking.SelectedIndex,
                    Method = (DeinterlaceMethods)cbDeinterlaceMethod.SelectedIndex,
                    Mode = (DeinterlaceMode)cbDeinterlaceMode.SelectedIndex
                };

                await _player.Video_Effects_AddOrUpdateAsync(deinterlace);
            }
        }

        /// <summary>
        /// Update text overlay async.
        /// </summary>
        private async Task UpdateTextOverlayAsync()
        {
            if (cbTextOverlayEnabled.Checked)
            {
                var textOverlay = new TextOverlayVideoEffect
                {
                    Mode = (TextOverlayMode)cbTextOverlayMode.SelectedIndex,
                    Text = edTextOverlayText.Text,
                    VerticalAlignment = (TextOverlayVAlign)cbTextOverlayVAlign.SelectedIndex,
                    LineAignment = (TextOverlayLineAlign)cbTextOverlayLineAlign.SelectedIndex,
                    WrapMode = (TextOverlayWrapMode)(cbTextOverlayFontWrapMode.SelectedIndex - 1),
                    AutoAjustSize = cbTextOverlayAutosize.Checked,
                    Color = pnTextOverlayColor.BackColor.ToSKColor(),
                    XPos = tbTextOverlayX.Value / 100.0,
                    YPos = tbTextOverlayY.Value / 100.0
                };

                textOverlay.Font = new FontSettings(cbTextOverlayFontName.Text, cbTextOverlayFontFace.Text, Convert.ToInt32(cbTextOverlayFontSize.Text));

                switch (cbTextOverlayHAlign.SelectedIndex)
                {
                    case 0:
                    case 1:
                    case 2:
                        textOverlay.HorizontalAlignment = (TextOverlayHAlign)cbTextOverlayHAlign.SelectedIndex;
                        break;
                    default:
                        textOverlay.HorizontalAlignment = TextOverlayHAlign.Custom;
                        break;
                }

                textOverlay.TimeFormat = "%H:%M";

                await _player.Video_Effects_AddOrUpdateAsync(textOverlay);
            }
            else
            {
                await _player.Video_Effects_RemoveAsync(TextOverlayVideoEffect.DefaultName);
            }
        }

        /// <summary>
        /// Add motion detection.
        /// </summary>
        private void AddMotionDetection()
        {
            _player.OnMotionDetection -= _player_OnMotionDetection;

            if (cbMotionDetection.Checked)
            {
                _player.OnMotionDetection += _player_OnMotionDetection;

                _player.Motion_Detection = new MotionDetectionExSettings
                {
                    ProcessorType = (MotionProcessorType)rbMotionDetectionProcessor.SelectedIndex,
                    DetectorType = (MotionDetectorType)rbMotionDetectionDetector.SelectedIndex
                };
            }
            else
            {
                _player.Motion_Detection = null;
            }
        }

        /// <summary>
        /// Add barcode reader.
        /// </summary>
        private void AddBarcodeReader()
        {
            _player.OnBarcodeDetected -= _player_OnBarcodeDetected;

            if (cbBarcodeDetectionEnabled.Checked)
            {
                _player.Barcode_Reader = new BarcodeReaderSettings
                {
                    Enabled = cbBarcodeDetectionEnabled.Checked,
                    Type = (BarcodeType)cbBarcodeType.SelectedIndex
                };

                _player.OnBarcodeDetected += _player_OnBarcodeDetected;
            }
            else
            {
                _player.Barcode_Reader = null;
            }
        }

        /// <summary>
        /// Player on motion detection.
        /// </summary>
        private void _player_OnMotionDetection(object sender, MotionDetectionExEventArgs e)
        {
            Invoke((Action)(() =>
            {
                pbAFMotionLevel.Value = (int)(e.Level * 100);
            }));
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, EventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(edFilenameOrURL.Text))
                {
                    MessageBox.Show("Please select a file or enter a URL.");
                    return;
                }

                mmLog.Text = "";

                // A Start on a playing player stops it first; that stop is not the end of the file.
                _stopRequested = true;
                await _player.StopAsync();
                _stopRequested = false;

                tbSpeed.Value = 10;
                _player.Debug_Mode = cbDebugMode.Checked;
                _player.Debug_Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");
                var audioOutputDevice = (await _player.Audio_OutputDevicesAsync(AudioOutputDeviceAPI.DirectSound)).FirstOrDefault(device => device.Name == cbAudioOutputDevice.Text);

                // No audio output device: play the video only.
                _player.Audio_Play = cbPlayAudio.Checked && audioOutputDevice != null;
                _player.Audio_OutputDevice = audioOutputDevice != null ? new AudioRendererSettings(audioOutputDevice) : null;
                _player.Subtitles_Enabled = cbSubtitlesEnabled.Checked;
                _player.Snapshot_Grabber_Enabled = true;

                AddAudioEffects();
                await AddVideoEffectsAsync();
                AddMotionDetection();
                AddBarcodeReader();

                string source = edFilenameOrURL.Text;
                if (source.IndexOf("rtsp://", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var rtspSource = await RTSPSourceSettings.CreateAsync(new Uri(source), edRTSPUserName.Text, edRTSPPassword.Text, true);
                    rtspSource.Latency = TimeSpan.FromMilliseconds(tbRTSPLatency.Value);
                    rtspSource.RTPBlockSize = tbRTSPRTPBlockSize.Value * 1024;
                    rtspSource.UDPBufferSize = tbRTSPUDPBufferSize.Value * 1024;

                    switch (cbRTSPProtocol.SelectedIndex)
                    {
                        case 0: break;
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

                    await _player.OpenAsync(rtspSource);
                }
                else
                {
                    var uniSource = await UniversalSourceSettings.CreateAsync(new Uri(source));
                    await _player.OpenAsync(uniSource);
                }

                await _player.PlayAsync();

                tmPosition.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Handles the form 1 shown event.
        /// </summary>
        private async void Form1_Shown(object sender, EventArgs e)
        {
            if (_player == null)
            {
                _player = new MediaPlayerCoreX(videoView1);
                _player.OnStop += _player_OnStop;
                _player.OnAudioVUMeter += _player_OnAudioVUMeter;
                _player.OnError += _player_OnError;
                _player.OnStreamsInfoAvailable += _player_OnStreamsInfoAvailable;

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
            }
        }

        /// <summary>
        /// Player on barcode detected.
        /// </summary>
        private void _player_OnBarcodeDetected(object sender, BarcodeEventArgs e)
        {
            e.DetectorEnabled = false;

            Invoke((Action)(() =>
            {
                edBarcode.Text = e.Value;
                edBarcodeMetadata.Text = string.Empty;
                foreach (var o in e.Metadata)
                {
                    edBarcodeMetadata.Text += o.Key + ": " + o.Value + Environment.NewLine;
                }
            }));
        }

        /// <summary>
        /// Handles the player on streams info available event.
        /// </summary>
        private void _player_OnStreamsInfoAvailable(object sender, EventArgs e)
        {
            Invoke(
                (Action)(() =>
                {
                    cbAudioStream.Items.Clear();
                    foreach (var item in _player.Audio_Streams)
                    {
                        cbAudioStream.Items.Add(item);
                    }

                    if (cbAudioStream.Items.Count > 0)
                    {
                        cbAudioStream.Tag = 1;
                        cbAudioStream.SelectedIndex = 0;
                        cbAudioStream.Tag = null;
                    }
                }
                ));
        }

        /// <summary>
        /// Player on audio vu meter.
        /// </summary>
        private void _player_OnAudioVUMeter(object sender, VUMeterXEventArgs e)
        {
            Invoke((Action)(() =>
            {
                volumeMeter1.Amplitude = (float)e.MeterData.Peak[0];

                if (e.MeterData.ChannelsCount > 1)
                {
                    volumeMeter2.Amplitude = (float)e.MeterData.Peak[1];
                }
            }));
        }

        /// <summary>
        /// Player on error.
        /// </summary>
        private void _player_OnError(object sender, ErrorsEventArgs e)
        {
            BeginInvoke((Action)(() =>
           {
               mmLog.Text += e.Message + Environment.NewLine;
           }));
        }

        /// <summary>
        /// Player on stop.
        /// </summary>
        private void _player_OnStop(object sender, StopEventArgs e)
        {
            tmPosition.Stop();

            // OnStop also reports a stop the user asked for; only the end of the file is "playback complete".
            if (_closing || _stopRequested)
            {
                _stopRequested = false;
                return;
            }

            videoView1.Invalidate();

            Invoke((Action)(() =>
            {
                MessageBox.Show(this, "Playback complete.");
            }));
        }

        /// <summary>
        /// Handles the bt pause click event.
        /// </summary>
        private async void btPause_Click(object sender, EventArgs e)
        {
            await _player.PauseAsync();
        }

        /// <summary>
        /// Handles the bt resume click event.
        /// </summary>
        private async void btResume_Click(object sender, EventArgs e)
        {
            await _player.ResumeAsync();
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, EventArgs e)
        {
            tmPosition.Stop();

            _stopRequested = true;

            await _player.StopAsync();

            _player.Video_Effects_Clear();

            videoView1.Invalidate();

            volumeMeter1.Clear();
            volumeMeter2.Clear();
        }

        /// <summary>
        /// Handles the tm position tick event.
        /// </summary>
        private async void tmPosition_Tick(object sender, EventArgs e)
        {
            // Leave the timeline alone while the user holds it: a range change recreates its handle and ends the drag.
            if (tbTimeline.Capture)
            {
                return;
            }

            var position = await _player.Position_GetAsync();
            var duration = await _player.DurationAsync();

            tbTimeline.Maximum = (int)duration.TotalSeconds;

            lbTimeline.Text = position.ToString("hh\\:mm\\:ss") + " | " + duration.ToString("hh\\:mm\\:ss");

            if (tbTimeline.Maximum >= position.TotalSeconds)
            {
                tbTimeline.Value = (int)position.TotalSeconds;
            }
        }

        private const int TbmGetChannelRect = 0x041A;
        private const int TbmGetThumbRect = 0x0419;

        private bool _timelineThumbDrag;

        private bool _timelinePageStep;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref RECT lParam);

        /// <summary>
        /// The channel and thumb rectangles of a track bar, in client coordinates.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        /// <summary>
        /// Moves the thumb to the clicked point.
        /// </summary>
        private void ClickToPosition(MouseEventArgs e)
        {
            var thumb = new RECT();
            SendMessage(tbTimeline.Handle, TbmGetThumbRect, IntPtr.Zero, ref thumb);

            var channel = new RECT();
            SendMessage(tbTimeline.Handle, TbmGetChannelRect, IntPtr.Zero, ref channel);

            // The thumb centre travels from the channel's left edge to its right edge minus the thumb.
            var thumbWidth = thumb.Right - thumb.Left;
            var value = tbTimeline.Minimum + (int)Math.Round((e.X - (channel.Left + thumbWidth / 2.0)) * (tbTimeline.Maximum - tbTimeline.Minimum) / (channel.Right - channel.Left - thumbWidth));
            tbTimeline.Value = Math.Max(tbTimeline.Minimum, Math.Min(tbTimeline.Maximum, value));
        }

        /// <summary>
        /// A click on the track seeks to the clicked point; a press on the thumb is a drag.
        /// </summary>
        private async void tbTimeline_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || tbTimeline.Maximum <= tbTimeline.Minimum)
            {
                return;
            }

            // A page step means the native control took the press on the channel: a click.
            if (!_timelinePageStep)
            {
                var thumb = new RECT();
                SendMessage(tbTimeline.Handle, TbmGetThumbRect, IntPtr.Zero, ref thumb);

                if (e.X >= thumb.Left && e.X < thumb.Right)
                {
                    _timelineThumbDrag = true;
                    return;
                }
            }

            _timelinePageStep = false;
            ClickToPosition(e);

            await SeekToTimelineAsync();
        }

        /// <summary>
        /// Ends a thumb drag.
        /// </summary>
        private void tbTimeline_MouseUp(object sender, MouseEventArgs e)
        {
            _timelinePageStep = false;
            _timelineThumbDrag = false;
        }

        /// <summary>
        /// Handles the Scroll event of the tbTimeline control.
        /// </summary>
        private async void tbTimeline_Scroll(object sender, EventArgs e)
        {
            // The page step of a click arrives before MouseDown, which reads it to tell a click from a thumb press.
            if (MouseButtons == MouseButtons.Left && !_timelineThumbDrag)
            {
                _timelinePageStep = true;
                return;
            }

            await SeekToTimelineAsync();
        }

        /// <summary>
        /// Seeks to the timeline value.
        /// </summary>
        private async Task SeekToTimelineAsync()
        {
            try
            {
                await _player.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt select file click event.
        /// </summary>
        private void btSelectFile_Click(object sender, EventArgs e)
        {
            if (openFileDialog1.ShowDialog() == DialogResult.OK)
            {
                edFilenameOrURL.Text = openFileDialog1.FileName;
            }
        }

        /// <summary>
        /// Handles the tb speed scroll event.
        /// </summary>
        private void tbSpeed_Scroll(object sender, EventArgs e)
        {
            var speed = tbSpeed.Value / 10.0;
            if (_player.Rate_Set(speed))
            {
                lbSpeed.Text = $"Speed: {speed:F1}";
            }
        }

        /// <summary>
        /// Handles the bt next frame click event.
        /// </summary>
        private void btNextFrame_Click(object sender, EventArgs e)
        {
            _player.NextFrame();

            tbSpeed.Value = (int)(_player.Rate_Get() * 10);
            var speed = tbSpeed.Value / 10.0;
            lbSpeed.Text = $"Speed: {speed:F1}";
        }

        /// <summary>
        /// Handles the tb volume 1 scroll event.
        /// </summary>
        private void tbVolume1_Scroll(object sender, EventArgs e)
        {
            _player.Audio_OutputDevice_Volume = tbVolume1.Value / 100.0;
        }

        /// <summary>
        /// Handles the tb aud amplify amp scroll event.
        /// </summary>
        private void tbAudAmplifyAmp_Scroll(object sender, EventArgs e)
        {
            AudioEffectUpdateAmplify();
        }

        /// <summary>
        /// Handles the tb aud balance level scroll event.
        /// </summary>
        private void tbAudBalanceLevel_Scroll(object sender, EventArgs e)
        {
            AudioEffectUpdateBalance();
        }

        /// <summary>
        /// Handles the tb aud echo delay scroll event.
        /// </summary>
        private void tbAudEchoDelay_Scroll(object sender, EventArgs e)
        {
            lbAudEchoDelay.Text = tbAudEchoDelay.Value.ToString();
            AudioEffectUpdateEcho();
        }

        /// <summary>
        /// Handles the tb aud echo intensity scroll event.
        /// </summary>
        private void tbAudEchoIntensity_Scroll(object sender, EventArgs e)
        {
            lbAudEchoIntensity.Text = (tbAudEchoIntensity.Value / 100.0).ToString("F2");
            AudioEffectUpdateEcho();
        }

        /// <summary>
        /// Handles the tb aud echo feedback scroll event.
        /// </summary>
        private void tbAudEchoFeedback_Scroll(object sender, EventArgs e)
        {
            lbAudEchoFeedback.Text = (tbAudEchoFeedback.Value / 100.0).ToString("F2");
            AudioEffectUpdateEcho();
        }

        /// <summary>
        /// Handles the bt aud eq update click event.
        /// </summary>
        private void btAudEqUpdate_Click(object sender, EventArgs e)
        {
            AudioEffectUpdateEqualizer();
        }

        /// <summary>
        /// Handles the tb video brightness scroll event.
        /// </summary>
        private async void tbVideoBrightness_Scroll(object sender, EventArgs e)
        {
            await UpdateColorBalanceAsync();
        }

        /// <summary>
        /// Handles the tb video saturation scroll event.
        /// </summary>
        private async void tbVideoSaturation_Scroll(object sender, EventArgs e)
        {
            await UpdateColorBalanceAsync();
        }

        /// <summary>
        /// Handles the tb video contrast scroll event.
        /// </summary>
        private async void tbVideoContrast_Scroll(object sender, EventArgs e)
        {
            await UpdateColorBalanceAsync();
        }

        /// <summary>
        /// Handles the tb video hue scroll event.
        /// </summary>
        private async void tbVideoHue_Scroll(object sender, EventArgs e)
        {
            await UpdateColorBalanceAsync();
        }

        /// <summary>
        /// Handles the cb color effect selected index changed event.
        /// </summary>
        private async void cbColorEffect_SelectedIndexChanged(object sender, EventArgs e)
        {
            await UpdateColorEffectAsync();
        }

        /// <summary>
        /// Handles the cb flip rotate selected index changed event.
        /// </summary>
        private async void cbFlipRotate_SelectedIndexChanged(object sender, EventArgs e)
        {
            await UpdateFlipRotateAsync();
        }

        /// <summary>
        /// Handles the tb gaussian blur scroll event.
        /// </summary>
        private async void tbGaussianBlur_Scroll(object sender, EventArgs e)
        {
            await UpdateGaussianBlurAsync();
        }

        /// <summary>
        /// Handles the bt text overlay update click event.
        /// </summary>
        private async void btTextOverlayUpdate_Click(object sender, EventArgs e)
        {
            await UpdateTextOverlayAsync();
        }

        /// <summary>
        /// Handles the form 1 load event.
        /// </summary>
        private async void Form1_Load(object sender, EventArgs e)
        {
            // We have to initialize the engine on start
            Text += "[FIRST TIME LOAD, BUILDING THE REGISTRY...]";
            this.Enabled = false;
            await VisioForgeX.InitSDKAsync();
            this.Enabled = true;
            Text = Text.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

            cbBarcodeType.SelectedIndex = 0;
            cbResizeMethod.SelectedIndex = 0;
            cbColorEffect.SelectedIndex = 0;
            cbFlipRotate.SelectedIndex = 0;

            cbDeinterlaceLocking.SelectedIndex = 0;
            cbDeinterlaceMode.SelectedIndex = 0;
            cbDeinterlaceFieldLayout.SelectedIndex = 0;
            cbDeinterlaceFields.SelectedIndex = 3;
            cbDeinterlaceMethod.SelectedIndex = 4;

            cbTextOverlayFontWrapMode.SelectedIndex = 0;
            cbTextOverlayFontFace.SelectedIndex = 0;
            cbTextOverlayHAlign.SelectedIndex = 0;
            cbTextOverlayVAlign.SelectedIndex = 0;
            cbTextOverlayLineAlign.SelectedIndex = 0;
            cbTextOverlayMode.SelectedIndex = 0;
            cbTextOverlayFontSize.SelectedIndex = 14;

            cbRTSPProtocol.SelectedIndex = 0;
            rbMotionDetectionProcessor.SelectedIndex = 1;
            rbMotionDetectionDetector.SelectedIndex = 1;
        }

        /// <summary>
        /// Handles the pn text overlay color click event.
        /// </summary>
        private void pnTextOverlayColor_Click(object sender, EventArgs e)
        {
            if (colorDialog1.ShowDialog() == DialogResult.OK)
            {
                pnTextOverlayColor.BackColor = colorDialog1.Color;
            }
        }

        /// <summary>
        /// Handles the tb rtsprtp block size scroll event.
        /// </summary>
        private void tbRTSPRTPBlockSize_Scroll(object sender, EventArgs e)
        {
            lbRTSPRTPBlockSize.Text = tbRTSPRTPBlockSize.Value.ToString();
        }

        /// <summary>
        /// Handles the tb rtspudp buffer size scroll event.
        /// </summary>
        private void tbRTSPUDPBufferSize_Scroll(object sender, EventArgs e)
        {
            lbRTSPUDPBufferSize.Text = tbRTSPUDPBufferSize.Value.ToString();
        }

        /// <summary>
        /// Handles the tb rtsp latency scroll event.
        /// </summary>
        private void tbRTSPLatency_Scroll(object sender, EventArgs e)
        {
            lbRTSPLatency.Text = tbRTSPLatency.Value.ToString();
        }

        /// <summary>
        /// Handles the bt read tags click event.
        /// </summary>
        private void btReadTags_Click(object sender, EventArgs e)
        {
            var tags = _player.Tags_Read(edFilenameOrURL.Text);

            mmInfo.Text = tags?.ToString();
        }

        /// <summary>
        /// Handles the bt read info click event.
        /// </summary>
        private async void btReadInfo_Click(object sender, EventArgs e)
        {
            mmInfo.Clear();

            var input = edFilenameOrURL.Text;
            if (string.IsNullOrWhiteSpace(input))
            {
                mmInfo.Text += "Please enter a filename or URL" + Environment.NewLine;
                return;
            }

            // Try to create URI - handle both file paths and URLs
            if (!Uri.TryCreate(input, UriKind.Absolute, out var uri))
            {
                // If not a valid absolute URI, try as file path
                if (File.Exists(input))
                {
                    uri = new Uri(Path.GetFullPath(input));
                }
                else
                {
                    mmInfo.Text += "Invalid filename or URL" + Environment.NewLine;
                    return;
                }
            }

            // Keeps a second click during the read from filling the box twice.
            btReadInfo.Enabled = false;

            try
            {
                var infoReader = new MediaInfoReaderX(_player);
                if (!await infoReader.OpenAsync(uri))
                {
                    mmInfo.Text += "Unable to read media info." + Environment.NewLine;
                    return;
                }

                if (infoReader.Info.VideoStreams.Count > 0)
                {
                    mmInfo.Text += "Video streams" + Environment.NewLine;
                    foreach (var video in infoReader.Info.VideoStreams)
                    {
                        mmInfo.Text += $"{CodecPrefix(video.Codec)}{video.Width}x{video.Height}, {video.FrameRate:F2} fps, Duration: {video.Duration.ToString()}" + Environment.NewLine;
                    }
                }

                if (infoReader.Info.AudioStreams.Any())
                {
                    mmInfo.Text += "Audio streams" + Environment.NewLine;
                    foreach (var audio in infoReader.Info.AudioStreams)
                    {
                        mmInfo.Text += $"{CodecPrefix(audio.Codec)}{audio.SampleRate} Hz, {audio.Channels} channels, Duration: {audio.Duration.ToString()}" + Environment.NewLine;
                    }
                }
            }
            finally
            {
                btReadInfo.Enabled = true;
            }
        }

        /// <summary>
        /// The codec name to start a stream line with, empty when the reader has none.
        /// </summary>
        private static string CodecPrefix(string codec)
        {
            return string.IsNullOrEmpty(codec) ? string.Empty : codec + ", ";
        }

        /// <summary>
        /// Handles the bt save snapshot click event.
        /// </summary>
        private async void btSaveSnapshot_Click(object sender, EventArgs e)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.FileName = "snap.jpg";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    await _player.Snapshot_SaveAsync(dlg.FileName, SkiaSharp.SKEncodedImageFormat.Jpeg);
                }
            }
        }

        /// <summary>
        /// Handles the cb audio stream selected index changed event.
        /// </summary>
        private void cbAudioStream_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_player.State == PlaybackState.Play && cbAudioStream.Tag == null)
            {
                _player.Audio_Stream_Select(_player.Audio_Streams[cbAudioStream.SelectedIndex]);
            }
        }

        /// <summary>
        /// Handles the cb subtitles custom settings checked changed event.
        /// </summary>
        private void cbSubtitlesCustomSettings_CheckedChanged(object sender, EventArgs e)
        {
            var fontSize = Convert.ToInt32(cbTextOverlayFontSize.Text);
            var fontFace = cbTextOverlayFontFace.Text;
            var fontName = cbTextOverlayFontName.Text;
            _player.Subtitles_Settings.Font = new FontSettings(fontName, fontFace, fontSize);

            _player.Subtitles_Settings_Update();
        }

        /// <summary>
        /// Handles the cb subtitles enabled checked changed event.
        /// </summary>
        private void cbSubtitlesEnabled_CheckedChanged(object sender, EventArgs e)
        {
            _player.Subtitles_Settings.Visible = cbSubtitlesEnabled.Checked;

            _player.Subtitles_Settings_Update();
        }

        /// <summary>
        /// Handles the bt image overlay open click event.
        /// </summary>
        private void btImageOverlayOpen_Click(object sender, EventArgs e)
        {
            if (dlgOpenImage.ShowDialog(this) == DialogResult.OK)
            {
                edImageOverlayFilename.Text = dlgOpenImage.FileName;
            }
        }

        /// <summary>
        /// Handles the bt prev frame click event.
        /// </summary>
        private void btPrevFrame_Click(object sender, EventArgs e)
        {
            _player.PrevFrame();

            tbSpeed.Value = (int)(_player.Rate_Get() * 10);
            var speed = tbSpeed.Value / 10.0;
            lbSpeed.Text = $"Speed: {speed:F1}";
        }

        /// <summary>
        /// Handles the cb image overlay enabled click event.
        /// </summary>
        private async void cbImageOverlayEnabled_Click(object sender, EventArgs e)
        {
            await UpdateImageOverlayAsync();
        }

        /// <summary>
        /// Form 1 form closing.
        /// </summary>
        private async void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            _closing = true;

            await _player.StopAsync();
            await _player.DisposeAsync();

            VisioForgeX.DestroySDK();
        }

        /// <summary>
        /// Handles the cb text overlay font name selected index changed event.
        /// </summary>
        private void cbTextOverlayFontName_SelectedIndexChanged(object sender, EventArgs e)
        {
            var font = _player.Fonts.FirstOrDefault(f => f.Name == cbTextOverlayFontName.Text);
            if (font != null)
            {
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
        }

        /// <summary>
        /// Handles the bt select lut file click event.
        /// </summary>
        private void btSelectLUTFile_Click(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    edLUTFilename.Text = dlg.FileName;
                }
            }
        }
    }
}
