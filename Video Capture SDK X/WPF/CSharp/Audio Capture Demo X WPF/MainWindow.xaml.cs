using VisioForge.Core.UI;

namespace Audio_Capture_Demo_X_WPF
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Input;
    using VisioForge.Core.Helpers;
    using VisioForge.Core.Types.Events;
    using VisioForge.Core.Types.X.Output;
    using VisioForge.Core.VideoCaptureX;
    using VisioForge.Core.Types.X.Sources;
    using VisioForge.Core.UI.WPF.Dialogs.OutputFormats;
    using VisioForge.Core;
    using VisioForge.Core.MediaBlocks;
    using VisioForge.Core.MediaBlocks.Sources;
    using VisioForge.Core.Types.X.VideoCapture;
    using VisioForge.Core.Types.X.AudioRenderers;

    /// <summary>
    /// Interaction logic for the Audio Capture Demo X WPF's MainWindow.
    /// Demonstrates capturing audio from various sources, including system loopback, using the X-engine.
    /// </summary>
    public partial class MainWindow : Window
    {

        // The teardown is running: the first close is cancelled and re-issued when it ends.
        private bool _closing;

        // The teardown is done and the window closes for real: let that close through.
        private bool _readyToClose;

        private readonly Microsoft.Win32.SaveFileDialog saveFileDialog1 = new Microsoft.Win32.SaveFileDialog();

        private UniversalOutputDialog pcmSettingsDialog;

        private UniversalOutputDialog mp3SettingsDialog;

        private UniversalOutputDialog flacSettingsDialog;

        private UniversalOutputDialog oggVorbisSettingsDialog;

        private UniversalOutputDialog speexSettingsDialog;

        private UniversalOutputDialog m4aSettingsDialog;

        private UniversalOutputDialog wmaSettingsDialog;

        private System.Timers.Timer tmRecording = new System.Timers.Timer(1000);

        private bool disposedValue;

        private VideoCaptureCoreX VideoCapture1;

        public MainWindow()
        {
            InitializeComponent();

            
        }
           
        /// <summary>
        /// Handles the Load event of the Window control.
        /// Initializes the SDK, sets up the video capture core, and enumerates audio devices.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void Form1_Load(object sender, RoutedEventArgs e)
        {
            // We have to initialize the engine on start
            Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
            this.IsEnabled = false;
            await VisioForgeX.InitSDKAsync();
            this.IsEnabled = true;
            Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

            tmRecording.Elapsed += (senderx, args) => { UpdateRecordingTime(); };

            VideoCapture1 = new VideoCaptureCoreX();
            VideoCapture1.OnError += VideoCapture1_OnError;
            VideoCapture1.OnStop += VideoCapture1_OnStop;

            Title += $" (SDK v{VideoCaptureCoreX.SDK_Version})";
            cbMode.SelectedIndex = 0;

            // enumerate audio sources
            var audioSources = await DeviceEnumerator.Shared.AudioSourcesAsync();

            foreach (var source in audioSources)
            {
                cbAudioInputDevice.Items.Add(source.DisplayName);

                if (cbAudioInputDevice.Items.Count == 1)
                {
                    cbAudioInputDevice.SelectedIndex = 0;
                }
            }

            // enumerate audio sinks
            var audioSinks = await DeviceEnumerator.Shared.AudioOutputsAsync();
            foreach (var sink in audioSinks)
            {
                cbAudioOutputDevice.Items.Add(sink.DisplayName);

                if (cbAudioOutputDevice.Items.Count == 1)
                {
                    cbAudioOutputDevice.SelectedIndex = 0;
                }

                if (sink.API == AudioOutputDeviceAPI.WASAPI2)
                {
                    cbAudioLoopbackDevice.Items.Add(sink.Name);

                    if (cbAudioLoopbackDevice.Items.Count == 1)
                    {
                        cbAudioLoopbackDevice.SelectedIndex = 0;
                    }
                }
            }

            edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp3");
        }

        /// <summary>
        /// Handles the SelectedIndexChanged event of the cbAudioInputDevice control.
        /// Populates the available audio input formats for the selected device.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="SelectionChangedEventArgs"/> instance containing the event data.</param>
        private async void cbAudioInputDevice_SelectedIndexChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cbAudioInputDevice.SelectedIndex != -1 && e != null && e.AddedItems.Count > 0)
            {
                cbAudioInputFormat.Items.Clear();

                var deviceItem = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(device => device.DisplayName == e.AddedItems[0].ToString());
                if (deviceItem == null)
                {
                    return;
                }
             
                foreach (var format in deviceItem.Formats)
                {
                    cbAudioInputFormat.Items.Add(format.Name);
                }

                if (cbAudioInputFormat.Items.Count > 0)
                {
                    cbAudioInputFormat.SelectedIndex = 0;
                }
            }
        }

        /// <summary>
        /// Handles the ValueChanged event of the tbAudioVolume control.
        /// Updates the output device volume level.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedPropertyChangedEventArgs{Double}"/> instance containing the event data.</param>
        private void tbAudioVolume_Scroll(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (VideoCapture1 == null)
            {
                return;
            }

            VideoCapture1.Audio_OutputDevice_Volume = tbAudioVolume.Value / 100.0;
        }

        /// <summary>
        /// Handles the Click event of the btSelectOutput control.
        /// Opens a file dialog to select the output audio file path.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private void btSelectOutput_Click(object sender, RoutedEventArgs e)
        {
            if (saveFileDialog1.ShowDialog() == true)
            {
                edOutput.Text = saveFileDialog1.FileName;
            }
        }

        /// <summary>
        /// Handles the Click event of the btStart control.
        /// Configures the engine and starts the audio capture or monitoring.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            mmLog.Clear();

            btStart.IsEnabled = false;

            VideoCapture1.Debug_Mode = cbDebugMode.IsChecked == true;
            VideoCapture1.Debug_Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "VisioForge");

            // audio output
            var audioOutputDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync()).FirstOrDefault(device => device.DisplayName == cbAudioOutputDevice.Text);
            if (audioOutputDevice != null)
            {
                VideoCapture1.Audio_OutputDevice = new AudioRendererSettings(audioOutputDevice);
            }
            else if (cbMode.SelectedIndex == 0)
            {
                MessageBox.Show(this, "No audio output device found.");
                btStart.IsEnabled = true;
                return;
            }

            // audio input
            IVideoCaptureBaseAudioSourceSettings audioSource = null;
            var echo = false;
            if (rbSystemAudio.IsChecked == true)
            {
                var deviceItem = (await DeviceEnumerator.Shared.AudioSourcesAsync()).FirstOrDefault(device => device.DisplayName == cbAudioInputDevice.Text);
                if (deviceItem == null)
                {
                    btStart.IsEnabled = true;
                    return;
                }

                AudioCaptureDeviceFormat format = null;
                var formats = deviceItem.Formats.Where(fmt => fmt.Name == cbAudioInputFormat.Text).ToList();
                if (formats.Count > 0)
                {
                    format = formats[0].ToFormat();
                }

                audioSource = deviceItem.CreateSourceSettingsVC(format);
            }
            else
            {
                var deviceItem = (await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.WASAPI2)).FirstOrDefault(device => device.Name == cbAudioLoopbackDevice.Text);
                if (deviceItem == null)
                {
                    btStart.IsEnabled = true;
                    return;
                }

                audioSource = new LoopbackAudioCaptureDeviceSourceSettings(deviceItem);

                // Loopback played back into the same device (or a default alias of it) is captured again: an echo.
                echo = audioOutputDevice != null && (deviceItem.Name == audioOutputDevice.Name || deviceItem.IsDefault || audioOutputDevice.IsDefault);
            }

            VideoCapture1.Audio_Source = audioSource;

            VideoCapture1.Audio_Play = cbPlayAudio.IsChecked == true && !echo && audioOutputDevice != null;
            VideoCapture1.Audio_Record = false;

            VideoCapture1.Outputs_Clear();

            if (cbMode.SelectedIndex == 0)
            {
            }
            else
            {
                VideoCapture1.Audio_Record = true;

                switch (cbOutputFormat.SelectedIndex)
                {
                    case 0:
                        {
                            if (pcmSettingsDialog == null)
                            {
                                VideoCapture1.Outputs_Add(new WAVOutput(edOutput.Text), true);
                            }
                            else
                            {
                                VideoCapture1.Outputs_Add(pcmSettingsDialog.GetOutputVC(), true);
                            }

                            break;
                        }
                    case 1:
                        {
                            if (mp3SettingsDialog == null)
                            {
                                VideoCapture1.Outputs_Add(new MP3Output(edOutput.Text), true);
                            }
                            else
                            {
                                VideoCapture1.Outputs_Add(mp3SettingsDialog.GetOutputVC(), true);
                            }

                            break;
                        }
                    case 2:
                        {
                            if (wmaSettingsDialog == null)
                            {
                                VideoCapture1.Outputs_Add(new WMAOutput(edOutput.Text), true);
                            }
                            else
                            {
                                VideoCapture1.Outputs_Add(wmaSettingsDialog.GetOutputVC(), true);
                            }

                            break;
                        }
                    case 3:
                        {
                            if (oggVorbisSettingsDialog == null)
                            {
                                VideoCapture1.Outputs_Add(new OGGVorbisOutput(edOutput.Text), true);
                            }
                            else
                            {
                                VideoCapture1.Outputs_Add(oggVorbisSettingsDialog.GetOutputVC(), true);
                            }

                            break;
                        }
                    case 4:
                        {
                            if (flacSettingsDialog == null)
                            {
                                VideoCapture1.Outputs_Add(new FLACOutput(edOutput.Text), true);
                            }
                            else
                            {
                                VideoCapture1.Outputs_Add(flacSettingsDialog.GetOutputVC(), true);
                            }

                            break;
                        }
                    case 5:
                        {
                            if (speexSettingsDialog == null)
                            {
                                VideoCapture1.Outputs_Add(new SpeexOutput(edOutput.Text), true);
                            }
                            else
                            {
                                VideoCapture1.Outputs_Add(speexSettingsDialog.GetOutputVC(), true);
                            }

                            break;
                        }
                    case 6:
                        {
                            if (m4aSettingsDialog == null)
                            {
                                VideoCapture1.Outputs_Add(new M4AOutput(edOutput.Text), true);
                            }
                            else
                            {
                                VideoCapture1.Outputs_Add(m4aSettingsDialog.GetOutputVC(), true);
                            }

                            break;
                        }
                }
            }

            // StartAsync returns false (not throws) when a block fails to build, e.g. a model that cannot load.
            if (!await VideoCapture1.StartAsync())
            {
                Log("Failed to start the pipeline.");
                try { await VideoCapture1.StopAsync(); } catch (Exception ex) { Debug.WriteLine(ex); }
                btStart.IsEnabled = true; btStop.IsEnabled = false;
                return;
            }

            tmRecording.Start();
            btStop.IsEnabled = true;
        }

        /// <summary>
        /// Handles the Click event of the btStop control.
        /// Stops the audio capture engine and resets the recording timer.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            btStop.IsEnabled = false;

            tmRecording.Stop();

            await VideoCapture1.StopAsync();

            btStart.IsEnabled = true;
        }

        /// <summary>
        /// Updates the recorded time display in the UI.
        /// </summary>
        private void UpdateRecordingTime()
        {
            var ts = VideoCapture1.Duration();

            if (Math.Abs(ts.TotalMilliseconds) < 0.01)
            {
                return;
            }

            Dispatcher.BeginInvoke((Action)(() =>
            {
                lbTimestamp.Text = "Recording time: " + ts.ToString(@"hh\:mm\:ss");
            }));
        }

        /// <summary>
        /// Handles the MouseDown event of the llVideoTutorials label.
        /// Opens the video tutorials link in the default browser.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="MouseButtonEventArgs"/> instance containing the event data.</param>
        private void llVideoTutorials_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var startInfo = new ProcessStartInfo("explorer.exe", HelpLinks.VideoTutorials);
            Process.Start(startInfo);
        }

        /// <summary>
        /// Log.
        /// </summary>
        private void Log(string txt)
        {
            Dispatcher.Invoke((Action)(() => { mmLog.Text = mmLog.Text + txt + Environment.NewLine; }));
        }

        /// <summary>
        /// Handles the OnError event of the VideoCapture1 control.
        /// Logs error messages to the UI.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="ErrorsEventArgs"/> instance containing the error information.</param>
        private void VideoCapture1_OnError(object sender, ErrorsEventArgs e)
        {
            Log(e.Message);
        }

        /// <summary>
        /// Handles the Click event of the btOutputConfigure control.
        /// Opens the configuration dialog for the selected audio output format.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="RoutedEventArgs"/> instance containing the event data.</param>
        private void btOutputConfigure_Click(object sender, RoutedEventArgs e)
        {
            switch (cbOutputFormat.SelectedIndex)
            {
                case 0:
                    {
                        WAVOutput wav;
                        if (pcmSettingsDialog == null)
                        {
                            wav = new WAVOutput(edOutput.Text);
                        }
                        else
                        {
                            wav = (WAVOutput)pcmSettingsDialog.GetOutput();
                        }

                        pcmSettingsDialog = new UniversalOutputDialog(wav);
                        pcmSettingsDialog.ShowDialog();

                        break;
                    }
                case 1:
                    {
                        MP3Output mp3;
                        if (mp3SettingsDialog == null)
                        {
                            mp3 = new MP3Output(edOutput.Text);
                        }
                        else
                        {
                            mp3 = (MP3Output)mp3SettingsDialog.GetOutput();
                        }

                        mp3SettingsDialog = new UniversalOutputDialog(mp3);
                        mp3SettingsDialog.ShowDialog();

                        break;
                    }
                case 2:
                    {
                        WMAOutput wma1;
                        if (wmaSettingsDialog == null)
                        {
                            wma1 = new WMAOutput(edOutput.Text);
                        }
                        else
                        {
                            wma1 = (WMAOutput)wmaSettingsDialog.GetOutput();
                        }

                        wmaSettingsDialog = new UniversalOutputDialog(wma1);
                        wmaSettingsDialog.ShowDialog();

                        break;
                    }
                case 3:
                    {
                        OGGVorbisOutput vorbis;
                        if (oggVorbisSettingsDialog == null)
                        {
                            vorbis = new OGGVorbisOutput(edOutput.Text);
                        }
                        else
                        {
                            vorbis = (OGGVorbisOutput)oggVorbisSettingsDialog.GetOutput();
                        }

                        oggVorbisSettingsDialog = new UniversalOutputDialog(vorbis);
                        oggVorbisSettingsDialog.ShowDialog();

                        break;
                    }
                case 4:
                    {
                        FLACOutput flac;
                        if (flacSettingsDialog == null)
                        {
                            flac = new FLACOutput(edOutput.Text);
                        }
                        else
                        {
                            flac = (FLACOutput)flacSettingsDialog.GetOutput();
                        }

                        flacSettingsDialog = new UniversalOutputDialog(flac);
                        flacSettingsDialog.ShowDialog();

                        break;
                    }
                case 5:
                    {
                        SpeexOutput speex;
                        if (speexSettingsDialog == null)
                        {
                            speex = new SpeexOutput(edOutput.Text);
                        }
                        else
                        {
                            speex = (SpeexOutput)speexSettingsDialog.GetOutput();
                        }

                        speexSettingsDialog = new UniversalOutputDialog(speex);
                        speexSettingsDialog.ShowDialog();

                        break;
                    }
                case 6:
                    {
                        M4AOutput m4a;
                        if (m4aSettingsDialog == null)
                        {
                            m4a = new M4AOutput(edOutput.Text);
                        }
                        else
                        {
                            m4a = (M4AOutput)m4aSettingsDialog.GetOutput();
                        }

                        m4aSettingsDialog = new UniversalOutputDialog(m4a);
                        m4aSettingsDialog.ShowDialog();

                        break;
                    }
            }
        }

        /// <summary>
        /// Handles the SelectionChanged event of the cbOutputFormat control.
        /// Updates the output file extension based on the selected format.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="SelectionChangedEventArgs"/> instance containing the event data.</param>
        private void cbOutputFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (edOutput == null)
            {
                return;
            }

            switch (cbOutputFormat.SelectedIndex)
            {
                case 0:
                    {
                        edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".wav");
                        break;
                    }
                case 1:
                    {
                        edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".mp3");
                        break;
                    }
                case 2:
                    {
                        edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".wma");
                        break;
                    }
                case 3:
                    {
                        edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".ogg"); //-V3139
                        break;
                    }
                case 4:
                    {
                        edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".flac");
                        break;
                    }
                case 5:
                    {
                        edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".ogg");
                        break;
                    }
                case 6:
                    {
                        edOutput.Text = FilenameHelper.ChangeFileExt(edOutput.Text, ".m4a");
                        break;
                    }
            }
        }

        /// <summary>
        /// Handles the OnStop event of the VideoCapture1 control.
        /// Resets the timestamp display.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
        private void VideoCapture1_OnStop(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                lbTimestamp.Text = "Recording time: 00:00:00";
            }));
        }

        /// <summary>
        /// Handles the Closing event of the Window control.
        /// Stops the engine and releases SDK resources.
        /// </summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">The <see cref="System.ComponentModel.CancelEventArgs"/> instance containing the event data.</param>
        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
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
                if (VideoCapture1 != null)
                {
                    await VideoCapture1.DisposeAsync();
                    VideoCapture1 = null;
                }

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
    }
}

