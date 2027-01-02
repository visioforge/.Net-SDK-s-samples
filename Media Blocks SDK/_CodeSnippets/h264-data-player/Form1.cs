using System;
using System.Windows.Forms;

using VisioForge.Core.Types.VideoCapture;
using VisioForge.Core;
using VisioForge.Core.VideoCaptureX;
using VisioForge.Core.Types.X.AudioRenderers;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.Sources;
using System.Linq;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Parsers;
using VisioForge.Core.MediaBlocks.VideoDecoders;
using VisioForge.Core.Types.X.VideoDecoders;
using System.Threading;
using System.Timers;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Diagnostics;

namespace media_player
{
    public partial class Form1 : Form
    {
        private MediaBlocksPipeline _pipeline;

        private PushSourceBlock _source;

        private H264DecoderBlock _decoder;

        private H264ParseBlock _parse;

        private VideoRendererBlock _renderer;

        private Thread _pushThread;

        private System.Timers.Timer _tmPosition;

        private const int CHUNK_SIZE = 4096;

        private volatile bool _stopFlag;

        public Form1()
        {
            InitializeComponent();

            _tmPosition = new System.Timers.Timer(1000);
            _tmPosition.Elapsed += _tmPosition_Elapsed;
        }

        /// <summary>
        /// Tm position elapsed.
        /// </summary>
        private void _tmPosition_Elapsed(object sender, ElapsedEventArgs e)
        {
            Invoke(new Action(async () =>
            {
                if (_pipeline != null)
                {
                    var pos = await _pipeline.Position_GetAsync();
                    lbTimestamp.Text = pos.ToString(@"hh\:mm\:ss");
                }
            }));
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, EventArgs e)
        {
            Stream stream = null;
            HttpClient httpClient = null;
            HttpResponseMessage response = null;

            try
            {
                if (string.IsNullOrEmpty(edFilename.Text))
                {
                    MessageBox.Show("Please select an H264 file.");
                    return;
                }

                // A second Start stops the running session first
                if (_pipeline != null)
                {
                    await StopPipelineAsync();
                }

                _stopFlag = false;
                btStart.Enabled = false;
                btStop.Enabled = false;

                var filename = edFilename.Text;
                var httpSource = filename.Contains("http://") || filename.Contains("https://");

                // Open the input here so a missing file or a failed HTTP request is reported in the message box
                if (httpSource)
                {
                    httpClient = new HttpClient();
                    response = await httpClient.GetAsync(filename, HttpCompletionOption.ResponseHeadersRead);
                    response.EnsureSuccessStatusCode();

                    stream = await response.Content.ReadAsStreamAsync();
                }
                else
                {
                    stream = File.OpenRead(filename);
                }

                btStop.Enabled = true;

                // Create MediaBlocks pipeline
                var pipeline = new MediaBlocksPipeline();
                _pipeline = pipeline;
                pipeline.OnStop += (sender2, args) =>
                {
                    _stopFlag = true;
                    BeginInvoke(new Action(() => btStart.Enabled = true));
                };

                // A failed start raises several errors, the first one names the cause
                var errorShown = false;
                pipeline.OnError += (sender2, args) => BeginInvoke(new Action(async () =>
                {
                    if (!errorShown)
                    {
                        errorShown = true;
                        MessageBox.Show(this, args.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }

                    // A fatal error stops playback
                    if (args.IsFatal)
                    {
                        await StopPipelineAsync(pipeline);
                    }
                }));

                // Add source
                var sourceSettings = new PushDataSourceSettings();
                var caps = new Gst.Caps("video/x-h264");
                caps.SetValue("stream-format", new GLib.Value("byte-stream"));
                sourceSettings.Caps = caps;
                sourceSettings.PushFormat = PushSourceFormat.Time;
                sourceSettings.IsLive = true;
                sourceSettings.PadMediaType = MediaBlockPadMediaType.Video;
                sourceSettings.BlockPushData = true;

                var source = new PushSourceBlock(sourceSettings);
                _source = source;

                // Add decoder and parser
                _decoder = new H264DecoderBlock(new FFMPEGH264DecoderSettings());
                _parse = new H264ParseBlock();

                // Add video renderer
                _renderer = new VideoRendererBlock(pipeline, VideoView1) { IsSync = true };

                // Connect blocks
                pipeline.Connect(_source, _parse);
                pipeline.Connect(_parse, _decoder);
                pipeline.Connect(_decoder, _renderer);

                // Create pipeline and configure elements
                if (!await pipeline.StartAsync(onlyPreload: true))
                {
                    // A Stop pressed during the start makes the start fail without an error
                    if (!errorShown && !_stopFlag)
                    {
                        errorShown = true;
                        MessageBox.Show(this, "Failed to start the pipeline.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }

                    await StopPipelineAsync();

                    stream?.Close();
                    response?.Dispose();
                    httpClient?.Dispose();
                    return;
                }

                // Push data loop
                _pushThread = new Thread(() =>
                {
                    var buffer = new byte[CHUNK_SIZE];
                    int len = 0;

                    try
                    {
                        while ((len = stream.Read(buffer, 0, CHUNK_SIZE)) > 0 && !_stopFlag)
                        {
                            source.PushData(buffer, len);
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!_stopFlag)
                        {
                            BeginInvoke(new Action(() => MessageBox.Show(ex.Message)));
                        }
                    }

                    stream.Close();

                    response?.Dispose();
                    httpClient?.Dispose();

                    source.SendEOS();
                })
                {
                    IsBackground = true
                };

                _pushThread.Start();

                // Start playback
                if (!await pipeline.ResumeAsync())
                {
                    // A Stop pressed during the start makes the start fail without an error
                    if (!errorShown && !_stopFlag)
                    {
                        errorShown = true;
                        MessageBox.Show(this, "Failed to start the pipeline.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }

                    // The push thread may be blocked in Read: closing the input unblocks it, the flag keeps its error quiet
                    await StopPipelineAsync();

                    stream?.Close();
                    response?.Dispose();
                    httpClient?.Dispose();
                    return;
                }

                _tmPosition.Start();
            }
            catch (Exception ex)
            {
                if (!_stopFlag)
                {
                    MessageBox.Show(ex.Message);
                }

                await StopPipelineAsync();
            }
        }

        /// <summary>
        /// Stops and disposes the current pipeline.
        /// </summary>
        private async Task StopPipelineAsync(MediaBlocksPipeline pipeline = null)
        {
            if (pipeline == null)
            {
                pipeline = _pipeline;
            }

            _stopFlag = true;
            _tmPosition.Stop();

            if (pipeline != null)
            {
                try
                {
                    await pipeline.StopAsync();
                    await pipeline.DisposeAsync();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }
            }

            if (_pipeline == pipeline)
            {
                _pipeline = null;
            }

            btStart.Enabled = true;
            btStop.Enabled = true;
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, EventArgs e)
        {
            await StopPipelineAsync();
        }

        /// <summary>
        /// Handles the form 1 load event.
        /// </summary>
        private async void Form1_Load(object sender, EventArgs e)
        {
            try
            {
                // We have to initialize the engine on start
                Text += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.Enabled = false;
                await VisioForgeX.InitSDKAsync();
                this.Enabled = true;
                Text = Text.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Form 1 form closing.
        /// </summary>
        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            _stopFlag = true;
            _tmPosition.Stop();

            if (_pipeline != null)
            {
                _pipeline.Dispose();
                _pipeline = null;
            }

            VisioForgeX.DestroySDK();
        }

        /// <summary>
        /// Handles the bt open file click event.
        /// </summary>
        private void btOpenFile_Click(object sender, EventArgs e)
        {
            if (openFileDialog1.ShowDialog() == DialogResult.OK)
            {
                edFilename.Text = openFileDialog1.FileName;
            }
        }
    }
}
