using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

using VisioForge.Core;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.Types;
using VisioForge.Core.MediaBlocks.VideoDecoders;
using VisioForge.Core.Types.X.VideoDecoders;

using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace h264_capture_webcam
{
    public partial class Form1 : Form
    {
        private MediaBlocksPipeline _pipeline;

        private List<VideoCaptureDeviceInfo> _videoSources;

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
                Text += " [FIRST TIME LOAD, BUILDING THE REGISTRY...]";
                this.Enabled = false;
                await VisioForgeX.InitSDKAsync();
                this.Enabled = true;
                Text = Text.Replace("[FIRST TIME LOAD, BUILDING THE REGISTRY...]", "");

                edOutputFile.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp4");

                await AddVideoSourcesAsync();

                Text += $" (SDK v{MediaBlocksPipeline.SDK_Version})";
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Add video sources async.
        /// </summary>
        private async Task AddVideoSourcesAsync()
        {
            _videoSources = (await DeviceEnumerator.Shared.VideoSourcesAsync()).Where(x => x.API == VideoCaptureDeviceAPI.KS).ToList();
            foreach (var source in _videoSources)
            {
                    cbVideoInputDevice.Items.Add(source.Name);                
            }

            if (cbVideoInputDevice.Items.Count > 0)
            {
                cbVideoInputDevice.SelectedIndex = 0;
            }
        }

        /// <summary>
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, EventArgs e)
        {
            try
            {
                // Create the pipeline
                var pipeline = new MediaBlocksPipeline();
                _pipeline = pipeline;

                // A failed start raises several errors, the first one names the cause
                var errorShown = false;
                pipeline.OnError += (sender2, args) => BeginInvoke(new Action(async () =>
                {
                    if (!errorShown)
                    {
                        errorShown = true;
                        MessageBox.Show(this, args.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }

                    // A fatal error stops the pipeline, so a recording is finalized
                    if (args.IsFatal)
                    {
                        await StopPipelineAsync(pipeline);
                    }
                }));

                // video source
                VideoCaptureDeviceSourceSettings videoSourceSettings = null;

                var deviceName = cbVideoInputDevice.Text;
                var format = cbVideoInputFormat.Text;
                if (!string.IsNullOrEmpty(deviceName) && !string.IsNullOrEmpty(format))
                {
                    var device = _videoSources.Find(x => x.Name == deviceName);
                    if (device != null)
                    {
                        var formatItem = device.VideoFormats.ToList().Find(x => x.Name == format);
                        if (formatItem != null)
                        {
                            videoSourceSettings = new VideoCaptureDeviceSourceSettings(device)
                            {
                                Format = formatItem.ToFormat()
                            };

                            if (!string.IsNullOrEmpty(cbVideoInputFrameRate.Text))
                            {
                                videoSourceSettings.Format.FrameRate = new VideoFrameRate(Convert.ToDouble(cbVideoInputFrameRate.Text));
                            }

                            // Disable H264 decoder, because if we are capturing H264, we don't need to decode it.
                            videoSourceSettings.DisableH264Decoder = true;
                        }
                    }
                }

                if (videoSourceSettings == null)
                {
                    MessageBox.Show("Please select video source and format.");
                    return;
                }

                var videoSource = new SystemVideoSourceBlock(videoSourceSettings);

                // Add video renderer and specify VideoView control
                var videoRenderer = new VideoRendererBlock(pipeline, videoView: VideoView1);

                // Add video tee
                var videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);

                // Add H264 decoder
                var h264Decoder = new H264DecoderBlock(new FFMPEGH264DecoderSettings());

                // Add MP4 sink
                var mp4sink = new MP4SinkBlock(edOutputFile.Text);

                // Connect everything
                pipeline.Connect(videoSource, videoTee);
                pipeline.Connect(videoTee, h264Decoder);
                pipeline.Connect(h264Decoder, videoRenderer);
                pipeline.Connect(videoTee.Outputs[1], mp4sink.CreateNewInput(MediaBlockPadMediaType.Video));

                // Start MP4 recording
                if (!await pipeline.StartAsync())
                {
                    if (!errorShown)
                    {
                        MessageBox.Show(this, "Failed to start the pipeline.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }

                    await StopPipelineAsync(pipeline);
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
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

            if (pipeline == null)
            {
                return;
            }

            try
            {
                await pipeline.StopAsync();
                await pipeline.DisposeAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }

            if (_pipeline == pipeline)
            {
                _pipeline = null;
            }
        }

        /// <summary>
        /// Handles the bt stop click event.
        /// </summary>
        private async void btStop_Click(object sender, EventArgs e)
        {
            await StopPipelineAsync();
        }

        /// <summary>
        /// Form 1 form closing.
        /// </summary>
        private async void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_pipeline == null)
            {
                return;
            }

            e.Cancel = true;
            await StopPipelineAsync();
            Close();

            VisioForgeX.DestroySDK();
        }

        /// <summary>
        /// Handles the cb video input device selected index changed event.
        /// </summary>
        private void cbVideoInputDevice_SelectedIndexChanged(object sender, EventArgs e)
        {
            cbVideoInputFormat.Items.Clear();

            var deviceItem = _videoSources.Find(device => device.Name == cbVideoInputDevice.Text);
            if (deviceItem == null)
            {
                return;
            }

            foreach (var format in deviceItem.VideoFormats)
            {
                if (!format.Name.Contains("H264"))
                {
                    continue;
                }

                cbVideoInputFormat.Items.Add(format.Name);
            }

            if (cbVideoInputFormat.Items.Count > 0)
            {
                cbVideoInputFormat.SelectedIndex = 0;
                cbVideoInputFormat_SelectedIndexChanged(null, null);
            }
        }

        /// <summary>
        /// Handles the cb video input format selected index changed event.
        /// </summary>
        private void cbVideoInputFormat_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(cbVideoInputFormat.Text))
            {
                return;
            }

            cbVideoInputFrameRate.Items.Clear();

            if (string.IsNullOrEmpty(cbVideoInputFormat.Text) || string.IsNullOrEmpty(cbVideoInputDevice.Text))
            {
                return;
            }

            if (cbVideoInputDevice.SelectedIndex != -1)
            {
                var deviceItem = _videoSources.Find(device => device.Name == cbVideoInputDevice.Text);
                if (deviceItem == null)
                {
                    return;
                }

                var videoFormat = deviceItem.VideoFormats.Find(format => format.Name == cbVideoInputFormat.Text);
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
        /// Handles the bt select output file click event.
        /// </summary>
        private void btSelectOutputFile_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Filter = "MP4 files|*.mp4";
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    edOutputFile.Text = dialog.FileName;
                }
            }
        }
    }
}
