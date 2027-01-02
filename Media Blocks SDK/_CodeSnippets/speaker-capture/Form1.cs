using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;



namespace speaker_capture
{
    using VisioForge.Core.VideoCaptureX;
    using VisioForge.Core;
    using VisioForge.Core.Types.X.Output;
    using VisioForge.Core.Types.X.AudioRenderers;
    using VisioForge.Core.Types.X.Sources;
    using VisioForge.Core.Types.X.VideoCapture;
    using System.IO;
    using VisioForge.Core.MediaBlocks;
    using VisioForge.Core.MediaBlocks.Sources;
    using VisioForge.Core.MediaBlocks.Sinks;
using System.Diagnostics;

    public partial class Form1 : Form
    {
        private MediaBlocksPipeline _pipeline;

        public Form1()
        {
            InitializeComponent();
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
                MessageBox.Show(this, ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
        /// Handles the form 1 load event.
        /// </summary>
        private async void Form1_Load(object sender, EventArgs e)
        {
            try
            {
                await VisioForgeX.InitSDKAsync();

                var audioSinks = await DeviceEnumerator.Shared.AudioOutputsAsync();
                foreach (var sink in audioSinks)
                {
                    if (sink.API == AudioOutputDeviceAPI.WASAPI2)
                    {
                        cbAudioLoopbackSource.Items.Add(sink.Name);

                        if (cbAudioLoopbackSource.Items.Count == 1)
                        {
                            cbAudioLoopbackSource.SelectedIndex = 0;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Debug.WriteLine(ex);
            }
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
        /// Handles the bt start click event.
        /// </summary>
        private async void btStart_Click(object sender, EventArgs e)
        {
            try
            {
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

                // audio input
                var deviceItem = (await DeviceEnumerator.Shared.AudioOutputsAsync(AudioOutputDeviceAPI.WASAPI2)).FirstOrDefault(device => device.Name == cbAudioLoopbackSource.Text);
                if (deviceItem == null)
                {
                    return;
                }

                var audioSourceSettingd = new LoopbackAudioCaptureDeviceSourceSettings(deviceItem);
                var audioSource = new SystemAudioSourceBlock(audioSourceSettingd);

                // output
                var output = new M4AOutputBlock(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "output.m4a"));

                // connect
                pipeline.Connect(audioSource, output);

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
                MessageBox.Show(this, ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Debug.WriteLine(ex);
            }
        }
    }
}
