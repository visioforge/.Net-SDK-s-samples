// Models in the current folder
if (args.Length == 0)
{
    Console.WriteLine("Pass a media file");
    return;
}
await VisioForgeX.InitSDKAsync();
await using var p = new MediaBlocksPipeline();
var done = new TaskCompletionSource();
p.OnStop += (_, _) => done.TrySetResult();
p.OnError += (_, e) =>
{
    Console.WriteLine(e.Message);
    done.TrySetResult();
};
var file = new UniversalSourceBlock(
    await UniversalSourceSettings.CreateAsync(
        args[0], renderVideo: false,
        renderAudio: true));
if (file.AudioOutput == null)
{
    Console.WriteLine("No audio track");
    return;
}
var settings = new SpeechToTextSettings(
    "ggml-base.bin")
{ OutputSrtPath = "subtitles.srt" };
settings.Vad.ModelPath = "silero_vad.onnx";
var stt = new SpeechToTextBlock(settings);
stt.OnSpeechRecognized += (_, e) =>
{
    foreach (var s in e.Segments)
        if (!string.IsNullOrWhiteSpace(s.Text))
            Console.WriteLine(s.Text.Trim());
};
// No playback: run as fast as Whisper allows
var sink = new NullRendererBlock(
    MediaBlockPadMediaType.Audio)
{ IsSync = false };
p.Connect(file.AudioOutput, stt.Input);
p.Connect(stt.Output, sink.Input);
if (!await p.StartAsync()) return;
await done.Task;
