using System;
using System.IO;
using System.Threading.Tasks;

using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.Demuxers;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X.Events;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEncoders;

namespace SCTE35_Splice_CLI
{
    // Writes an MPEG-TS file with SCTE-35 splice_insert commands on PID 500, then reads the
    // file back and prints every splice section the demuxer raises.
    internal static class Program
    {
        private const int Scte35Pid = 500;

        private static async Task Main(string[] args)
        {
            var file = args.Length > 0 ? args[0] : Path.Combine(Directory.GetCurrentDirectory(), "scte35-demo.ts");

            await VisioForgeX.InitSDKAsync();

            try
            {
                if (await WriteSpliceEventsAsync(file))
                {
                    await ReadSpliceEventsAsync(file);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] {ex.Message}");
            }
            finally
            {
                VisioForgeX.DestroySDK();
            }
        }

        private static async Task<bool> WriteSpliceEventsAsync(string file)
        {
            Console.WriteLine($"Writing {file}...");

            var pipeline = new MediaBlocksPipeline();
            var failed = false;
            pipeline.OnError += (s, e) =>
            {
                failed = true;
                Console.WriteLine($"[ERROR] {e.Message}");
            };

            try
            {
                var video = new VirtualVideoSourceBlock(new VirtualVideoSourceSettings { FrameRate = new VideoFrameRate(25, 1) });
                var h264 = new H264EncoderBlock(new OpenH264EncoderSettings());

                var audio = new VirtualAudioSourceBlock(new VirtualAudioSourceSettings());
                var aac = new AACEncoderBlock();

                var sink = new MPEGTSSinkBlock(new MPEGTSSinkSettings(file) { SCTE35PID = Scte35Pid });

                pipeline.Connect(video.Output, h264.Input);
                pipeline.Connect(h264.Output, sink.CreateNewInput(MediaBlockPadMediaType.Video));
                pipeline.Connect(audio.Output, aac.Input);
                pipeline.Connect(aac.Output, sink.CreateNewInput(MediaBlockPadMediaType.Audio));

                if (!await pipeline.StartAsync())
                {
                    Console.WriteLine("[ERROR] Unable to start the pipeline.");
                    return false;
                }

                // Give the sink a moment to start before the first splice is announced.
                await Task.Delay(TimeSpan.FromSeconds(1));

                // A 5-second break starting at 3 s of pipeline running time.
                if (!sink.InsertSpliceOut(eventId: 1, spliceTime: TimeSpan.FromSeconds(3), duration: TimeSpan.FromSeconds(5)))
                {
                    Console.WriteLine("[ERROR] The muxer refused the splice out.");
                }

                // The muxer holds one pending section: wait until the break has started before announcing the return at 8 s.
                await Task.Delay(TimeSpan.FromSeconds(4.5));

                if (!sink.InsertSpliceIn(eventId: 1, spliceTime: TimeSpan.FromSeconds(8)))
                {
                    Console.WriteLine("[ERROR] The muxer refused the splice in.");
                }

                await Task.Delay(TimeSpan.FromSeconds(6.5));
                await pipeline.StopAsync();
            }
            finally
            {
                pipeline.Dispose();
            }

            if (failed)
            {
                return false;
            }

            Console.WriteLine("Done.");
            return true;
        }

        private static async Task ReadSpliceEventsAsync(string file)
        {
            Console.WriteLine();
            Console.WriteLine($"Reading {file}...");

            if (!File.Exists(file))
            {
                Console.WriteLine($"[ERROR] File not found: {file}");
                return;
            }

            var pipeline = new MediaBlocksPipeline();
            var eos = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            pipeline.OnError += (s, e) =>
            {
                Console.WriteLine($"[ERROR] {e.Message}");
                eos.TrySetResult(true);
            };
            pipeline.OnStop += (s, e) => eos.TrySetResult(true);

            try
            {
                var source = new BasicFileSourceBlock(file);
                var demux = new MPEGTSDemuxBlock(renderVideo: true, renderAudio: false);
                demux.Settings.EnableSCTE35 = true;
                demux.OnSpliceEvent += (s, e) =>
                {
                    var kind = e.CommandType == SpliceCommandType.Insert
                        ? (e.OutOfNetwork ? "break starts" : "break ends")
                        : e.CommandType.ToString();
                    Console.WriteLine($"{e.CommandType} event {e.EventId?.ToString() ?? "-"}: {kind}, out of network: {e.OutOfNetwork}, " +
                                      $"PTS {e.PtsTime?.ToString() ?? "-"}, running time {e.RunningTime?.ToString() ?? "-"}, break {e.BreakDuration?.ToString() ?? "-"}");
                };

                var renderer = new NullRendererBlock(MediaBlockPadMediaType.Video) { IsSync = false };

                pipeline.Connect(source.Output, demux.Input);
                pipeline.Connect(demux.VideoOutput, renderer.Input);

                if (!await pipeline.StartAsync())
                {
                    Console.WriteLine("[ERROR] Unable to start the pipeline.");
                    return;
                }

                await eos.Task;
                await pipeline.StopAsync();
            }
            finally
            {
                pipeline.Dispose();
            }
        }
    }
}
