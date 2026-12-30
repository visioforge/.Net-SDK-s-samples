using VisioForge.Core;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioEncoders;
using VisioForge.Core.MediaBlocks.AudioProcessing;
using VisioForge.Core.MediaBlocks.Demuxers;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.Special;
using VisioForge.Core.MediaBlocks.VideoEncoders;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.Events;
using VisioForge.Core.Types.X.Sinks;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEncoders;

const int Scte35Pid = 500;

if (args is not (["write", _] or ["read", _] or ["replace", _, _, _]))
{
    Console.WriteLine("Usage: scte35 write <out.ts> | read <in.ts> | replace <in.ts or address> <ad.mp4> <out.ts>");
    return 2;
}

await VisioForgeX.InitSDKAsync();
try
{
    var ok = args[0] switch
    {
        "write" => await WriteAsync(args[1]),
        "read" => await ReadAsync(args[1]),
        _ => await ReplaceAsync(args[1], args[2], args[3])
    };
    return ok ? 0 : 1;
}
finally
{
    VisioForgeX.DestroySDK();
}

// 15 seconds of test video and tone, with a 5-second break starting at 5 s.
static async Task<bool> WriteAsync(string file)
{
    using var pipeline = new MediaBlocksPipeline();
    var errors = 0;
    pipeline.OnError += (_, e) => { errors++; Console.WriteLine($"Error: {e.Message}"); };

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
        return false;

    // The break starts at 5 s. Announce it at least 4 seconds earlier.
    await Task.Delay(TimeSpan.FromSeconds(0.5));
    var ok = sink.InsertSpliceOut(eventId: 1, spliceTime: TimeSpan.FromSeconds(5), duration: TimeSpan.FromSeconds(5));

    // The return is at 10 s.
    await Task.Delay(TimeSpan.FromSeconds(5));
    ok &= sink.InsertSpliceIn(eventId: 1, spliceTime: TimeSpan.FromSeconds(10));

    await Task.Delay(TimeSpan.FromSeconds(9.5));
    await pipeline.StopAsync();
    return ok && errors == 0;
}

static async Task<bool> ReadAsync(string file)
{
    using var pipeline = new MediaBlocksPipeline();
    var done = WaitForEnd(pipeline);

    var source = new BasicFileSourceBlock(file);
    var demux = new MPEGTSDemuxBlock(renderVideo: true, renderAudio: false);
    demux.Settings.EnableSCTE35 = true;   // off by default
    demux.OnSpliceEvent += (_, e) => Console.WriteLine(
        $"{e.CommandType} id={e.EventId} out={e.OutOfNetwork} pts={e.PtsTime} at={e.RunningTime} " +
        $"break={e.BreakDuration} section={Convert.ToHexString(e.Section)}");

    var renderer = new NullRendererBlock(MediaBlockPadMediaType.Video) { IsSync = false };
    pipeline.Connect(source.Output, demux.Input);
    pipeline.Connect(demux.VideoOutput, renderer.Input);

    if (!await pipeline.StartAsync())
        return false;

    var ok = await done;
    await pipeline.StopAsync();
    return ok;
}

// Puts the ad into every break that the channel announces.
static async Task<bool> ReplaceAsync(string input, string ad, string output)
{
    var live = input.Contains("://");
    string[] sources = live ? [ad] : [input, ad];
    if (sources.Any(s => string.Equals(Path.GetFullPath(s), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase)))
    {
        Console.WriteLine("The output has to be another file.");
        return false;
    }

    var settings = await UniversalSourceSettings.CreateAsync(input);
    settings.EnableSCTE35 = true;

    var breaks = new List<Ad>();   // used from three threads, so always under a lock
    var picture = new TaskCompletionSource<VideoFrameX>(TaskCreationOptions.RunContinuationsAsynchronously);
    var sound = new TaskCompletionSource<RAWBaseAudioInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
    var position = TimeSpan.Zero;   // how far the channel has got

    await using var pipeline = new MediaBlocksPipeline();
    var done = WaitForEnd(pipeline);

    var source = new UniversalSourceBlock(settings);
    if (source.VideoOutput == null || source.AudioOutput == null)
    {
        Console.WriteLine("The channel has to have both picture and sound.");
        return false;
    }

    source.OnSpliceEvent += (_, e) => OnMarker(e);

    var pictures = new VideoSampleGrabberBlock(VideoFormatX.I420) { AllowFrameModification = true };
    pictures.OnVideoFrameBuffer += (_, e) =>
    {
        picture.TrySetResult(new VideoFrameX { Width = e.Frame.Width, Height = e.Frame.Height });
        if (e.Frame.RunningTime is { } time && Find(time) is { } current)
        {
            current.Fill(e.Frame, time);
            e.UpdateData = true;
        }
    };

    var sounds = new AudioSampleGrabberBlock(AudioFormatX.S16LE, forceInterleaved: true);
    sounds.OnAudioFrameBuffer += (_, e) =>
    {
        sound.TrySetResult(e.Frame.Info);
        if (e.Frame.RunningTime is { } time)
            FillSound(e.Frame, time);
    };

    var h264 = new H264EncoderBlock(new OpenH264EncoderSettings());
    var aac = new AACEncoderBlock();
    var sink = new MPEGTSSinkBlock(new MPEGTSSinkSettings(output));

    pipeline.Connect(source.VideoOutput, pictures.Input);
    pipeline.Connect(pictures.Output, h264.Input);
    pipeline.Connect(h264.Output, sink.CreateNewInput(MediaBlockPadMediaType.Video));
    pipeline.Connect(source.AudioOutput, sounds.Input);
    pipeline.Connect(sounds.Output, aac.Input);
    pipeline.Connect(aac.Output, sink.CreateNewInput(MediaBlockPadMediaType.Audio));

    var ok = await pipeline.StartAsync();
    if (ok && live)
    {
        Console.WriteLine("Press Enter to stop.");
        ok = await await Task.WhenAny(done, Task.Run(() => { Console.ReadLine(); return true; }));
    }
    else if (ok)
    {
        ok = await done;
    }

    await pipeline.StopAsync();
    foreach (var item in breaks)
        await item.DisposeAsync();
    return ok;

    // Runs when a marker arrives, seconds before its point.
    void OnMarker(SpliceEventArgs e)
    {
        if (e.CommandType != SpliceCommandType.Insert)
            return;

        lock (breaks)
        {
            var known = breaks.Find(b => b.Id == e.EventId && b.End > position);
            if (e.Cancel)
            {
                if (known != null && known.Start > position)
                    known.End = known.Start;
                return;
            }

            if (e.RunningTime is not { } time)
                return;   // the time of this marker can't be used

            if (!e.OutOfNetwork)
            {
                // The return can have an id of its own. Then it ends the break that is on at that time.
                known ??= breaks.FindLast(b => b.Start < time && b.End > position);
                if (known != null)
                    known.End = time;
                return;
            }

            var end = e.BreakDuration is { } length ? time + length : TimeSpan.MaxValue;
            var marker = (e.PtsTime, e.BreakDuration);
            if (known != null)
            {
                // Channels repeat their markers. The same marker again changes nothing,
                // so a return or a cancel that came in between stays. Until the break starts,
                // a marker with another time or length corrects it, but "now" never moves it later.
                if (known.Start > position && known.Marker != marker && (!e.Immediate || time < known.Start))
                    (known.Start, known.End, known.Marker) = (time, end, marker);
            }
            else if (end > position)
            {
                RemoveOld();
                var item = new Ad(e.EventId, time, end) { Marker = marker };
                breaks.Add(item);
                _ = LoadAsync(item);
            }
        }
    }

    // Frees the ads of the breaks that ended a while ago.
    void RemoveOld()
    {
        foreach (var old in breaks.FindAll(b => b.End < position - TimeSpan.FromSeconds(5)))
        {
            breaks.Remove(old);
            _ = old.DisposeAsync().AsTask();
        }
    }

    async Task LoadAsync(Ad item) => await item.LoadAsync(ad, await picture.Task, await sound.Task);

    // Finds the break that is on at this time.
    Ad? Find(TimeSpan time)
    {
        lock (breaks)
        {
            if (time > position)
                position = time;
            return breaks.Find(b => time >= b.Start - Ad.Tolerance && time < b.End - Ad.Tolerance);
        }
    }

    // A sound buffer can begin before the break and end inside it, so cut it at the exact sample.
    void FillSound(AudioFrame frame, TimeSpan start)
    {
        var sampleSize = frame.Info.Channels * 2;
        var samples = frame.DataSize / sampleSize;
        Ad[] all;
        lock (breaks)
            all = [.. breaks];

        foreach (var item in all)
        {
            var from = Sample(item.Start);
            var to = Sample(item.End);
            if (from < to)
                item.Fill(frame.Data + from * sampleSize, (to - from) * sampleSize, start + TimeSpan.FromSeconds((double)from / frame.Info.SampleRate));
        }

        int Sample(TimeSpan time) =>
            (int)Math.Clamp((time - start).TotalSeconds * frame.Info.SampleRate, 0, samples);
    }
}

// Completes with true at the end of the file and with false on an error.
static Task<bool> WaitForEnd(MediaBlocksPipeline pipeline)
{
    var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    pipeline.OnError += (_, e) => { Console.WriteLine($"Error: {e.Message}"); tcs.TrySetResult(false); };
    pipeline.OnStop += (_, _) => tcs.TrySetResult(true);
    return tcs.Task;
}
