using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;

namespace UdpMpegts;

public partial class Form1 : Form
{
    private MediaBlocksPipeline pipeline;

    private VideoCaptureDeviceInfo[] cameras = [];

    private AudioCaptureDeviceInfo[] microphones = [];

    // The address the running stream was started with: edHost and edPort can change meanwhile
    private string url;

    private string Address => $"Sending to {url}{Environment.NewLine}Play it with: ffplay {url}";

    public Form1()
    {
        InitializeComponent();
    }

    private async void Form1_Load(object sender, EventArgs e)
    {
        // The window takes no input, closing included, until the SDK and the device lists are ready
        try
        {
            await VisioForgeX.InitSDKAsync();

            cameras = await DeviceEnumerator.Shared.VideoSourcesAsync();
            if (cameras.Length == 0)
            {
                lbStatus.Text = "No camera found";
                return;
            }

            cbCamera.Items.AddRange(cameras.Select(c => c.DisplayName).ToArray());
            cbCamera.SelectedIndex = 0;

            // The first item streams video only
            microphones = await DeviceEnumerator.Shared.AudioSourcesAsync();
            cbMicrophone.Items.Add("No microphone");
            cbMicrophone.Items.AddRange(microphones.Select(m => m.DisplayName).ToArray());
            cbMicrophone.SelectedIndex = microphones.Length > 0 ? 1 : 0;

            // One pipeline for the app: Start adds the blocks, Stop clears them
            pipeline = new MediaBlocksPipeline();
            // While the stream runs, an error goes under the address
            pipeline.OnError += (_, args) => BeginInvoke(() => lbStatus.Text = btStop.Enabled ? $"{Address}{Environment.NewLine}{args.Message}" : args.Message);

            btStart.Enabled = true;
        }
        catch (Exception ex)
        {
            lbStatus.Text = ex.Message;
        }
        finally
        {
            Enabled = true;
        }
    }

    private async void btStart_Click(object sender, EventArgs e)
    {
        if (edHost.Text.Trim() == "")
        {
            lbStatus.Text = "Enter the receiver's address";
            return;
        }

        btStart.Enabled = false;
        lbStatus.Text = "Starting...";

        var started = false;
        try
        {
            // The camera, split in two: the preview in the window, and the H.264 encoder
            var camera = new SystemVideoSourceBlock(new VideoCaptureDeviceSourceSettings(cameras[cbCamera.SelectedIndex]));
            var tee = new TeeBlock(2, MediaBlockPadMediaType.Video);
            var preview = new VideoRendererBlock(pipeline, VideoView1) { IsSync = false };
            var h264 = new H264EncoderBlock(); // the GPU encoder when there is one, OpenH264 otherwise

            // One address: this PC, another PC's IP address, or a multicast group such as 239.0.0.1 on the same network
            var settings = new UDPSinkSettings
            {
                Host = edHost.Text.Trim(),
                Port = (int)edPort.Value
            };
            url = settings.ToUrl();

            // Multiplexes the streams into MPEG-TS and sends it in UDP packets
            var udp = new UDPMPEGTSSinkBlock(settings);

            pipeline.Connect(camera.Output, tee.Input);
            pipeline.Connect(tee.Outputs[0], preview.Input);
            pipeline.Connect(tee.Outputs[1], h264.Input);
            pipeline.Connect(h264.Output, udp.CreateNewInput(MediaBlockPadMediaType.Video));

            if (cbMicrophone.SelectedIndex > 0)
            {
                // The microphone, encoded to AAC, into the same stream
                var microphone = new SystemAudioSourceBlock(new AudioCaptureDeviceSourceSettings(microphones[cbMicrophone.SelectedIndex - 1]));
                var aac = new AACEncoderBlock();
                pipeline.Connect(microphone.Output, aac.Input);
                pipeline.Connect(aac.Output, udp.CreateNewInput(MediaBlockPadMediaType.Audio));
            }

            started = await pipeline.StartAsync();
        }
        catch (Exception ex)
        {
            lbStatus.Text = ex.Message;
        }

        // An SDK error posted during the start stays on screen, under the address
        if (started)
        {
            btStop.Enabled = true;
            lbStatus.Text = lbStatus.Text == "Starting..." ? Address : $"{Address}{Environment.NewLine}{lbStatus.Text}";
            return;
        }

        if (lbStatus.Text == "Starting...") lbStatus.Text = "The stream did not start";
        await pipeline.StopAsync();
        pipeline.ClearBlocks();
        btStart.Enabled = true;
    }

    private async void btStop_Click(object sender, EventArgs e)
    {
        await StopAsync();
    }

    private async Task StopAsync()
    {
        btStop.Enabled = false;

        // Stops the camera and the encoders; ClearBlocks disposes the blocks
        await pipeline.StopAsync();
        pipeline.ClearBlocks();
        VideoView1.Invalidate();

        lbStatus.Text = "Stopped";
        btStart.Enabled = true;
    }

    private async void Form1_FormClosing(object sender, FormClosingEventArgs e)
    {
        if (pipeline == null)
        {
            VisioForgeX.DestroySDK(); // disposed below, or there was nothing to stream
            return;
        }

        e.Cancel = true;
        if (!btStart.Enabled && !btStop.Enabled) return; // starting, stopping or closing: close again after it

        // Stop and dispose first, then close
        if (btStop.Enabled) await StopAsync();
        btStart.Enabled = false;
        await pipeline.DisposeAsync();
        pipeline = null;
        BeginInvoke(Close);
    }
}
