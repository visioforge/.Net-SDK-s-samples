using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using VisioForge.Core;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.Types.X.AudioRenderers;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using System.Diagnostics;

namespace video_preview_webcam_frame_capture
{
    public partial class Form1 : Form
    {
        private MediaBlocksPipeline _pipeline;

        private VideoSampleGrabberBlock _videoSampleGrabber;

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
            btStart.Enabled = false;

            try
            {
                // A second Start stops the running preview first
                await StopPipelineAsync();

                // Create MediaBlocksPipeline object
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

                    // A fatal error stops the pipeline
                    if (args.IsFatal)
                    {
                        await StopPipelineAsync(pipeline);
                    }
                }));

                // Add default video and audio sources
                var videoSources = (await DeviceEnumerator.Shared.VideoSourcesAsync()).ToList();
                if (videoSources.Count == 0)
                {
                    MessageBox.Show("No video sources found.");
                    return;
                }

                var videoSource = new SystemVideoSourceBlock(new VideoCaptureDeviceSourceSettings(videoSources[0]));

                // Add video renderer
                var videoRenderer = new VideoRendererBlock(pipeline, videoView: VideoView1);

                // Add audio source and renderer; no audio output device or input device: preview the video only
                var audioOutputDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync()).FirstOrDefault();
                if (audioOutputDevice != null)
                {
                    var audioSources = (await DeviceEnumerator.Shared.AudioSourcesAsync()).ToList();
                    if (audioSources.Count > 0)
                    {
                        var audioSource = new SystemAudioSourceBlock(audioSources[0].CreateSourceSettings());
                        pipeline.Connect(audioSource, new AudioRendererBlock(new AudioRendererSettings(audioOutputDevice)));
                    }
                }

                // add sample grabber
                _videoSampleGrabber = new VideoSampleGrabberBlock(VisioForge.Core.Types.X.VideoFormatX.RGB);
                _videoSampleGrabber.SaveLastFrame = true;

                // Connect everything
                pipeline.Connect(videoSource, _videoSampleGrabber);
                pipeline.Connect(_videoSampleGrabber, videoRenderer);

                // Start preview
                if (!await pipeline.StartAsync())
                {
                    // A stop or a fatal error already released this pipeline
                    if (_pipeline == pipeline)
                    {
                        if (!errorShown)
                        {
                            MessageBox.Show(this, "Failed to start the pipeline.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }

                        await StopPipelineAsync(pipeline);
                    }

                    return;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                btStart.Enabled = true;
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

            if (_pipeline == pipeline)
            {
                _pipeline = null;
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
            await StopPipelineAsync();

            VisioForgeX.DestroySDK();
        }

        /// <summary>
        /// Handles the bt save frame click event.
        /// </summary>
        private void btSaveFrame_Click(object sender, EventArgs e)
        {
            var frame = _videoSampleGrabber?.GetLastFrameAsBitmap();
            if (frame == null)
            {
                MessageBox.Show("Start the preview first.");
                return;
            }

            frame.Save(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "frame.jpg"), ImageFormat.Jpeg);
            frame.Dispose();
        }
    }
}
