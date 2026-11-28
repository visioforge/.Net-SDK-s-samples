await VisioForgeX.InitSDKAsync();
await using var pipeline =
    new MediaBlocksPipeline();
pipeline.OnError += (_, e) =>
    Console.WriteLine(e.Message);
var mics = await DeviceEnumerator.Shared
    .AudioSourcesAsync();
var mic = args.Length > 0
    ? mics.First(d => !d.IsLoopback &&
        d.Name.Contains(args[0]))
    : mics.FirstOrDefault(d => d.IsDefault)
      ?? mics.First(d => !d.IsLoopback);
var source = new SystemAudioSourceBlock(
    mic.CreateSourceSettings());
var denoise = new VST3AudioBlock(
    @"C:\Program Files\Common Files\VST3\" +
    "rnnoise.vst3");
pipeline.Connect(source.Output, denoise.Input);
var mp3 = new MP3OutputBlock("clean.mp3",
    new MP3EncoderSettings());
pipeline.Connect(denoise.Output, mp3.Input);
if (!await pipeline.StartAsync()) return;
Console.ReadLine();
await pipeline.StopAsync();
