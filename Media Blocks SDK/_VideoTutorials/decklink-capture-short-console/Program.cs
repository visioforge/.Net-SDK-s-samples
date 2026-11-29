await VisioForgeX.InitSDKAsync();
await using var p = new MediaBlocksPipeline();
p.OnError += (_, e) =>
    Console.WriteLine(e.Message);
var inputs = await DecklinkVideoSourceBlock
    .GetDevicesAsync();
if (inputs.Length == 0)
{
    Console.WriteLine("No DeckLink input");
    return;
}
var sdi = new DecklinkVideoSourceBlock(
    new DecklinkVideoSourceSettings(inputs[0])
    {
        DropNoSignalFrames = true
    });
var mp4 = new MP4OutputBlock("decklink.mp4");
p.Connect(sdi.Output, mp4.CreateNewInput(
    MediaBlockPadMediaType.Video));
if (!await p.StartAsync()) return;
Console.ReadLine();
await p.StopAsync();
