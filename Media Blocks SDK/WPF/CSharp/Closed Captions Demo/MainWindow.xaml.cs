using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.ClosedCaptions;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.ClosedCaptions;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEncoders;

namespace MediaBlocks_Closed_Captions_Demo_WPF
{
    /// <summary>
    /// Plays a video file with CEA-608 closed captions, lists the text of one channel as it is read, draws the
    /// captions on the video and saves them to an SRT file. Writes a copy of the video with the captions of an SCC or
    /// SRT file.
    /// </summary>
    public partial class MainWindow : Window
    {
        // Window_Loaded is still starting the SDK.
        private bool _loading;

        private bool _closeAfterInit;

        private MediaBlocksPipeline _pipeline;

        // The captioned copy being written, or null while playing.
        private string _writing;

        public MainWindow()
        {
            InitializeComponent();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _loading = true;
            try
            {
                Title += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                IsEnabled = false;
                await VisioForgeX.InitSDKAsync();
                if (_closeAfterInit) return;

                IsEnabled = true;
                Title = Title.Replace(" [FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                cbChannel.ItemsSource = Enum.GetValues(typeof(ClosedCaptionChannel));
                cbChannel.SelectedItem = ClosedCaptionChannel.CC1;
                edOutput.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "captions.srt");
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

        private void UpdateUI(bool running)
        {
            btStart.IsEnabled = !running;
            btStop.IsEnabled = running;
            pnSettings.IsEnabled = !running;
        }

        private void AddToLog(string text)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                edLog.AppendText(text + Environment.NewLine);
                edLog.ScrollToEnd();
            }));
        }

        private void Pipeline_OnError(object sender, ErrorsEventArgs e)
        {
            AddToLog($"Error: {e.Message}");
        }

        private void Pipeline_OnStop(object sender, StopEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                if (_writing != null)
                {
                    AddToLog($"Written: {_writing}. Press Start to play it.");
                    edFilename.Text = _writing;
                    _writing = null;
                }
                else if (lbCaptions.Items.Count == 0)
                {
                    AddToLog($"No captions found in channel {cbChannel.SelectedItem}.");
                }

                UpdateUI(false);
            }));
        }

        // Raised on a streaming thread when a caption leaves the screen, with the time it was shown.
        private void Decoder_OnClosedCaptionDecoded(object sender, ClosedCaptionEventArgs e)
        {
            Dispatcher.BeginInvoke((Action)(() =>
            {
                lbCaptions.Items.Add($"{e.StartTime:hh\\:mm\\:ss\\.fff} - {e.EndTime:hh\\:mm\\:ss\\.fff}{Environment.NewLine}{e.Text}");
                lbCaptions.ScrollIntoView(lbCaptions.Items[lbCaptions.Items.Count - 1]);
            }));
        }

        private async void btStart_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(edFilename.Text))
            {
                MessageBox.Show(this, "Select a video file.");
                return;
            }

            UpdateUI(true);
            btStop.IsEnabled = false;
            edLog.Clear();
            lbCaptions.Items.Clear();
            await StopEngineAsync();

            UniversalSourceBlock source;
            try
            {
                source = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text), renderAudio: false));
            }
            catch (IOException ex)
            {
                // Not a media file.
                AddToLog(ex.Message);
                UpdateUI(false);
                return;
            }

            if (source.VideoOutput == null)
            {
                AddToLog("The file has no video stream.");
                UpdateUI(false);
                return;
            }

            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;

            var channel = (ClosedCaptionChannel)cbChannel.SelectedItem;

            // The extractor passes the video on and gives the captions on a second output.
            var extractor = new CCExtractorBlock();
            _pipeline.Connect(source.VideoOutput, extractor.Input);

            // The decoder turns the captions into text, and into an SRT file when a path is set.
            var decoder = new ClosedCaptionDecoderBlock(new ClosedCaptionDecoderSettings
            {
                Channel = channel,
                OutputSrtPath = cbSaveSrt.IsChecked == true ? edOutput.Text : null,
            });
            decoder.OnClosedCaptionDecoded += Decoder_OnClosedCaptionDecoded;
            _pipeline.Connect(extractor.CaptionOutput, decoder.Input);

            var renderer = new VideoRendererBlock(_pipeline, VideoView1);
            if (cbDraw.IsChecked == true)
            {
                var overlay = new ClosedCaptionOverlayBlock(new ClosedCaptionOverlaySettings { Channel = channel });
                _pipeline.Connect(extractor.Output, overlay.Input);
                _pipeline.Connect(overlay.Output, renderer.Input);
            }
            else
            {
                _pipeline.Connect(extractor.Output, renderer.Input);
            }

            btStop.IsEnabled = true;
            if (!await _pipeline.StartAsync())
            {
                AddToLog("The pipeline did not start.");
                await StopEngineAsync();
                UpdateUI(false);
            }
        }

        private async void btWrite_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(edFilename.Text) || !File.Exists(edCaptionFile.Text))
            {
                MessageBox.Show(this, "Select a video file and a caption file.");
                return;
            }

            UpdateUI(true);
            btStop.IsEnabled = false;
            edLog.Clear();
            lbCaptions.Items.Clear();
            await StopEngineAsync();

            UniversalSourceBlock source;
            try
            {
                source = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(new Uri(edFilename.Text)));
            }
            catch (IOException ex)
            {
                AddToLog(ex.Message);
                UpdateUI(false);
                return;
            }

            if (source.VideoOutput == null)
            {
                AddToLog("The file has no video stream.");
                UpdateUI(false);
                return;
            }

            var output = Path.Combine(Path.GetDirectoryName(edFilename.Text), Path.GetFileNameWithoutExtension(edFilename.Text) + "_captioned.mp4");
            _writing = output;

            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += Pipeline_OnError;
            _pipeline.OnStop += Pipeline_OnStop;

            // Encoder, combiner, inserter, muxer. OpenH264 does not write the captions the decoder found, so those of
            // the source are replaced; NVENC, Quick Sync and Direct3D 12 write them unless their CCInsertMode is Disabled.
            var encoder = new H264EncoderBlock(new OpenH264EncoderSettings());
            var combiner = new CCCombinerBlock();
            var inserter = new H264CCInserterBlock();
            var sink = new MP4SinkBlock(new MP4SinkSettings(output));
            _pipeline.Connect(source.VideoOutput, encoder.Input);
            _pipeline.Connect(encoder.Output, combiner.Input);
            _pipeline.Connect(combiner.Output, inserter.Input);
            _pipeline.Connect(inserter.Output, sink.CreateNewInput(MediaBlockPadMediaType.Video));

            // An SCC file already holds CEA-608 captions; the text of an SRT file is turned into them.
            if (Path.GetExtension(edCaptionFile.Text).Equals(".scc", StringComparison.OrdinalIgnoreCase))
            {
                var scc = new SCCSourceBlock(new SCCSourceSettings(edCaptionFile.Text));
                _pipeline.Connect(scc.Output, combiner.CaptionInput);
            }
            else
            {
                var subtitles = new SubtitleSourceBlock(new SubtitleSourceSettings(edCaptionFile.Text));
                var text = new TextToCaptionBlock();
                _pipeline.Connect(subtitles.Output, text.Input);
                _pipeline.Connect(text.Output, combiner.CaptionInput);
            }

            if (source.AudioOutput != null)
            {
                var aac = new AACEncoderBlock();
                _pipeline.Connect(source.AudioOutput, aac.Input);
                _pipeline.Connect(aac.Output, sink.CreateNewInput(MediaBlockPadMediaType.Audio));
            }

            btStop.IsEnabled = true;
            if (!await _pipeline.StartAsync())
            {
                AddToLog("The pipeline did not start.");
                _writing = null;
                await StopEngineAsync();
                UpdateUI(false);
            }
        }

        private void btSelectCaptionFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Caption files|*.scc;*.srt;*.vtt|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                edCaptionFile.Text = dlg.FileName;
            }
        }

        private async void btStop_Click(object sender, RoutedEventArgs e)
        {
            await StopEngineAsync();
            UpdateUI(false);
        }

        private void btSelectFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Video files|*.mp4;*.mov;*.ts;*.mkv|All files|*.*" };
            if (dlg.ShowDialog() == true)
            {
                edFilename.Text = dlg.FileName;
            }
        }

        private async Task StopEngineAsync()
        {
            if (_pipeline != null)
            {
                _pipeline.OnError -= Pipeline_OnError;
                _pipeline.OnStop -= Pipeline_OnStop;
                if (_writing != null)
                {
                    AddToLog($"Stopped before the end: {_writing} is incomplete.");
                    _writing = null;
                }

                await _pipeline.StopAsync();
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }
        }

        private async void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // Closed while the SDK starts: close once it is up, the Loaded handler does it.
            if (_loading)
            {
                e.Cancel = true;
                _closeAfterInit = true;
                return;
            }

            if (_pipeline != null)
            {
                // Finish the stop first, so the SRT file is closed properly, then close again.
                e.Cancel = true;
                await StopEngineAsync();
                _ = Dispatcher.BeginInvoke(new Action(Close));
                return;
            }

            VisioForgeX.DestroySDK();
        }
    }
}
