using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

using VisioForge.Core;
using VisioForge.Core.VideoCaptureX;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.Output;
using VisioForge.Core.Types.X.AudioRenderers;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.MediaBlocks;
using System.Threading.Tasks;
using System.Diagnostics;

namespace video_capture_webcam_mp4
{
    public partial class Form1 : Form
    {
        private MediaBlocksPipeline _pipeline;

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

                // Add video and audio sources
                var videoSources = (await DeviceEnumerator.Shared.VideoSourcesAsync()).ToList();
                var videoSource = new SystemVideoSourceBlock(new VideoCaptureDeviceSourceSettings(videoSources[0]));

                var audioSources = (await DeviceEnumerator.Shared.AudioSourcesAsync()).ToList();
                var audioSource = new SystemAudioSourceBlock(audioSources[0].CreateSourceSettings());

                // Add video renderer and specify VideoView control
                var videoRenderer = new VideoRendererBlock(pipeline, videoView: VideoView1);

                // Audio output device
                var audioOutputDevice = (await DeviceEnumerator.Shared.AudioOutputsAsync()).FirstOrDefault();

                // Configure MP4 output
                var output = new MP4OutputBlock(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.mp4"));

                // Add video and audio tees
                var videoTee = new TeeBlock(2, MediaBlockPadMediaType.Video);
                var audioTee = new TeeBlock(2, MediaBlockPadMediaType.Audio);

                // Connect everything
                pipeline.Connect(videoSource, videoTee);
                pipeline.Connect(audioSource, audioTee);

                pipeline.Connect(videoTee, videoRenderer);

                // No audio output device: record the sound without playing it.
                if (audioOutputDevice != null)
                {
                    pipeline.Connect(audioTee, new AudioRendererBlock(new AudioRendererSettings(audioOutputDevice)));
                }

                pipeline.Connect(videoTee, output);
                pipeline.Connect(audioTee, output);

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
    }
}
