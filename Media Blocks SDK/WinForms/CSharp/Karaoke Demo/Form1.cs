namespace Karaoke_Demo
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Threading.Tasks;
    using System.Windows.Forms;
    using VisioForge.Core;
    using VisioForge.Core.MediaBlocks;
    using VisioForge.Core.MediaBlocks.AudioProcessing;
    using VisioForge.Core.MediaBlocks.AudioRendering;
    using VisioForge.Core.MediaBlocks.Sources;
    using VisioForge.Core.MediaBlocks.Special;
    using VisioForge.Core.MediaBlocks.VideoRendering;
    using VisioForge.Core.Types.Events;
    using VisioForge.Core.Types.X.Output;
    using VisioForge.Core.Types.X.Sources;
    using VisioForge.Core.UI;

    /// <summary>
    /// Karaoke demo main form.
    /// </summary>
    public partial class Form1 : Form
    {
        /// <summary>
        /// The media blocks pipeline.
        /// </summary>
        private MediaBlocksPipeline _pipeline;

        /// <summary>
        /// The CDG source block.
        /// </summary>
        private CDGSourceBlock _cdgSource;

        /// <summary>
        /// The video renderer block.
        /// </summary>
        private VideoRendererBlock _videoRenderer;

        /// <summary>
        /// The secondary video renderer block.
        /// </summary>
        private VideoRendererBlock _secondaryVideoRenderer;

        /// <summary>
        /// The video tee block.
        /// </summary>
        private TeeBlock _videoTee;

        /// <summary>
        /// The audio renderer block.
        /// </summary>
        private AudioRendererBlock _audioRenderer;

        /// <summary>
        /// The pitch shift block.
        /// </summary>
        private PitchBlock _pitch;

        /// <summary>
        /// The duration of the media.
        /// </summary>
        private TimeSpan _duration;

        /// <summary>
        /// The secondary video window.
        /// </summary>
        private SecondaryVideoWindow _secondaryWindow;

        /// <summary>
        /// Initializes a new instance of the <see cref="Form1"/> class.
        /// </summary>
        public Form1()
        {
            InitializeComponent();
        }

        /// <summary>
        /// Handles the form 1 load event.
        /// </summary>
        private async void Form1_Load(object sender, EventArgs e)
        {
            try
            {
                // We have to initialize the engine on start
                Text += "[FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.Enabled = false;
                await VisioForgeX.InitSDKAsync();
                this.Enabled = true;
                Text = Text.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                Text += $" (SDK v{MediaBlocksPipeline.SDK_Version})";

                // Initialize and show secondary window
                _secondaryWindow = new SecondaryVideoWindow();
    #pragma warning disable S6966 // Awaitable method should be used
                _secondaryWindow.Show();
    #pragma warning restore S6966

                // audio output
                foreach (var item in await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.DirectSound))
                {
                    cbAudioOutputDevice.Items.Add(item.DisplayName);
                }

                if (cbAudioOutputDevice.Items.Count > 0)
                {
                    cbAudioOutputDevice.SelectedIndex = 0;
                }

                // Initialize pitch trackbar (range: -12 to +12 semitones)
                tbPitch.Minimum = -12;
                tbPitch.Maximum = 12;
                tbPitch.Value = 0;
                lbPitch.Text = "Pitch: 0";
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the pipeline on start event.
        /// </summary>
        private async void Pipeline_OnStart(object sender, EventArgs e)
        {
            try
            {
                _duration = await _pipeline.DurationAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt select file click event.
        /// </summary>
        private void btSelectFile_Click(object sender, EventArgs e)
        {
            if (rbZipMode.Checked)
            {
                openFileDialog1.Filter = "ZIP archives|*.zip|All files|*.*";
            }
            else
            {
                openFileDialog1.Filter = "CDG files|*.cdg|All files|*.*";
            }
            
            if (openFileDialog1.ShowDialog() == DialogResult.OK)
            {
                edFilename.Text = openFileDialog1.FileName;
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
                await _pipeline.Position_SetAsync(TimeSpan.FromSeconds(tbTimeline.Value));
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, EventArgs e)
        {
            try
            {
                mmError.Clear();
                _duration = TimeSpan.Zero;

                if (string.IsNullOrWhiteSpace(edFilename.Text) || (!rbZipMode.Checked && string.IsNullOrWhiteSpace(edAudioFilename.Text)))
                {
                    MessageBox.Show(this, "Please select the ZIP archive, or the CDG and audio files.");
                    return;
                }

                var audioDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.DirectSound))
                    .FirstOrDefault(x => x.DisplayName == cbAudioOutputDevice.Text);
                if (audioDevice == null)
                {
                    MessageBox.Show(this, "No audio output device found.");
                    return;
                }

                // Create fresh pipeline for each run
                _pipeline = new MediaBlocksPipeline();
                _pipeline.OnError += Pipeline_OnError;
                _pipeline.OnStop += Pipeline_OnStop;
                _pipeline.OnStart += Pipeline_OnStart;
                _pipeline.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

                _audioRenderer = new AudioRendererBlock(audioDevice);
                _videoRenderer = new VideoRendererBlock(_pipeline, VideoView1);

                // Add secondary video renderer with tee
                if (_secondaryWindow != null)
                {
                    _videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                    _secondaryVideoRenderer = new VideoRendererBlock(_pipeline, _secondaryWindow.VideoView);
                }

                // Create pitch block for pitch shifting (-12 to +12 semitones)
                _pitch = new PitchBlock(tbPitch.Value);

                _pipeline.Debug_Mode = cbDebugMode.Checked;

                CDGSourceSettings settings;

                if (rbZipMode.Checked)
                {
                    // ZIP archive containing CDG and audio files
                    var zipFile = edFilename.Text;
                    settings = new CDGSourceSettings(zipFile);
                }
                else
                {
                    // Separate CDG and audio files
                    var cdgFile = edFilename.Text;
                    var audioFile = edAudioFilename.Text;
                    settings = new CDGSourceSettings(cdgFile, audioFile);
                }

                _cdgSource = new CDGSourceBlock(settings);

                // Connect video with or without tee
                if (_videoTee != null)
                {
                    _pipeline.Connect(_cdgSource.VideoOutput, _videoTee.Input);
                    _pipeline.Connect(_videoTee.GetFreeOutputPad(), _videoRenderer.Input);
                    _pipeline.Connect(_videoTee.GetFreeOutputPad(), _secondaryVideoRenderer.Input);
                }
                else
                {
                    _pipeline.Connect(_cdgSource.VideoOutput, _videoRenderer.Input);
                }

                if (_cdgSource.AudioOutput != null)
                {
                    _pipeline.Connect(_cdgSource.AudioOutput, _pitch.Input);
                    _pipeline.Connect(_pitch.Output, _audioRenderer.Input);
                }

                await _pipeline.StartAsync();

                if (_audioRenderer != null)
                {
                    _audioRenderer.Volume = tbVolume1.Value;
                }

                timer1.Enabled = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Handles the bt resume click event.
        /// </summary>
        private async void btResume_Click(object sender, EventArgs e)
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
        /// Handles the bt pause click event.
        /// </summary>
        private async void btPause_Click(object sender, EventArgs e)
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
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, EventArgs e)
        {
            try
            {
                timer1.Enabled = false;

                if (_pipeline != null)
                {
                    await _pipeline.StopAsync(true);

                    // Dispose all blocks to clean up resources
                    _pitch?.Dispose();
                    _pitch = null;

                    _audioRenderer?.Dispose();
                    _audioRenderer = null;

                    _videoRenderer?.Dispose();
                    _videoRenderer = null;

                    _secondaryVideoRenderer?.Dispose();
                    _secondaryVideoRenderer = null;

                    _videoTee?.Dispose();
                    _videoTee = null;

                    // Important: Dispose CDGSourceBlock to clean up temp ZIP files
                    _cdgSource?.Dispose();
                    _cdgSource = null;

                    // Dispose and recreate pipeline for clean state
                    await _pipeline.DisposeAsync();
                    _pipeline = null;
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
        /// Handles the tb volume 1 scroll event.
        /// </summary>
        private void tbVolume1_Scroll(object sender, EventArgs e)
        {
            if (_audioRenderer != null)
            {
                _audioRenderer.Volume = tbVolume1.Value;
            }
        }

        /// <summary>
        /// Handles the tb pitch scroll event.
        /// </summary>
        private void tbPitch_Scroll(object sender, EventArgs e)
        {
            var semitones = tbPitch.Value;
            lbPitch.Text = $"Pitch: {semitones:+#;-#;0}";

            if (_pitch != null)
            {
                _pitch.Semitones = semitones;
            }
        }

        /// <summary>
        /// Handles the rb input mode checked changed event.
        /// </summary>
        private void rbInputMode_CheckedChanged(object sender, EventArgs e)
        {
            if (rbZipMode.Checked)
            {
                // ZIP mode - disable audio file input
                label1.Text = "ZIP File:";
                edAudioFilename.Enabled = false;
                btSelectAudioFile.Enabled = false;
                label2.Enabled = false;
                edFilename.Text = string.Empty;
            }
            else
            {
                // Separate files mode - enable audio file input
                label1.Text = "CDG File:";
                edAudioFilename.Enabled = true;
                btSelectAudioFile.Enabled = true;
                label2.Enabled = true;
                edFilename.Text = string.Empty;
                edAudioFilename.Text = string.Empty;
            }
        }

        /// <summary>
        /// Handles the bt select audio file click event.
        /// </summary>
        private void btSelectAudioFile_Click(object sender, EventArgs e)
        {
            openFileDialog2.Filter = "Audio files|*.mp3;*.wav;*.ogg;*.flac;*.m4a;*.aac|MP3 files|*.mp3|WAV files|*.wav|All files|*.*";
            if (openFileDialog2.ShowDialog() == DialogResult.OK)
            {
                edAudioFilename.Text = openFileDialog2.FileName;
            }
        }

        /// <summary>
        /// Handles the timer 1 tick event.
        /// </summary>
        private async void timer1_Tick(object sender, EventArgs e)
        {
            // Leave the timeline alone while the user holds it: a range change recreates its handle and ends the drag.
            if (tbTimeline.Capture)
            {
                return;
            }

            try
            {

                var position = await _pipeline.Position_GetAsync();

                if (_duration == TimeSpan.Zero)
                {
                    _duration = await _pipeline.DurationAsync();
                }

                // Playback has stopped: keep the reset label.
                if (!timer1.Enabled)
                {
                    return;
                }

                tbTimeline.Maximum = (int)(_duration.TotalSeconds);

                if ((position.TotalSeconds > 0) && (position.TotalSeconds < tbTimeline.Maximum))
                {
                    tbTimeline.Value = (int)(position.TotalSeconds);
                }

                lbTime.Text = position.ToString("hh\\:mm\\:ss") + " | " + _duration.ToString("hh\\:mm\\:ss");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Link label 1 link clicked.
        /// </summary>
        private void linkLabel1_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            var startInfo = new ProcessStartInfo("explorer.exe", HelpLinks.VideoTutorials);
            Process.Start(startInfo);
        }

        /// <summary>
        /// Pipeline on error.
        /// </summary>
        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            Invoke((Action)(() =>
                                   {
                                       mmError.Text = mmError.Text + e.Message + Environment.NewLine;
                                   }));
        }

        /// <summary>
        /// Pipeline on stop.
        /// </summary>
        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Invoke((Action)(() =>
                                   {
                                       timer1.Enabled = false;
                                       tbTimeline.Value = 0;
                                       lbTime.Text = "00:00:00 | " + _duration.ToString("hh\\:mm\\:ss");
                                   }));
        }

        /// <summary>
        /// Form 1 form closing.
        /// </summary>
        private async void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            try
            {
                timer1.Enabled = false;

                if (_pipeline != null)
                {
                    await _pipeline.StopAsync();
                    await _pipeline.DisposeAsync();
                    _pipeline = null;
                }

                _secondaryWindow?.Close();
                _secondaryWindow?.Dispose();

                VisioForgeX.DestroySDK();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }
    }
}
