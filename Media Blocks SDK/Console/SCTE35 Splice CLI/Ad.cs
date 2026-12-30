using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioProcessing;
using VisioForge.Core.MediaBlocks.Sinks;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoProcessing;
using VisioForge.Core.Types;
using VisioForge.Core.Types.X;
using VisioForge.Core.Types.X.AudioEffects;
using VisioForge.Core.Types.X.Sources;
using VisioForge.Core.Types.X.VideoEffects;

// One break: when it starts and ends in the channel, and the ad that fills it.
// The ad is decoded ahead of time and converted to the channel's picture size and sound format.
sealed class Ad(uint? id, TimeSpan start, TimeSpan end) : IAsyncDisposable
{
    // On a live channel the times of a marker and its picture can differ a little.
    // This is half a picture at 60 pictures a second.
    public static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(8);

    private readonly BlockingCollection<(TimeSpan Time, byte[] Data)> _pictures = new(25);
    private readonly BlockingCollection<byte[]> _sounds = new(100);
    private readonly CancellationTokenSource _stop = new();
    private readonly MediaBlocksPipeline _pipeline = new();
    private (TimeSpan Time, byte[] Data)? _picture;
    private TimeSpan _pictureLength;
    private (TimeSpan Time, byte[] Data)? _nextPicture;
    private byte[] _sound = [];
    private int _soundPosition;
    private long _soundTaken;
    private int _sampleSize;
    private int _bytesPerSecond;

    public uint? Id => id;
    public TimeSpan Start { get; set; } = start;
    public TimeSpan End { get; set; } = end;
    public (ulong? Pts, TimeSpan? Length) Marker { get; set; }   // what the channel announced

    public async Task LoadAsync(string file, VideoFrameX picture, RAWBaseAudioInfo sound)
    {
        _sampleSize = sound.Channels * 2;
        _bytesPerSecond = sound.SampleRate * _sampleSize;
        try
        {
            var source = new UniversalSourceBlock(await UniversalSourceSettings.CreateAsync(file));
            if (source.VideoOutput == null || source.AudioOutput == null)
                throw new InvalidOperationException("the file has to have both picture and sound.");

            var resize = new VideoResizeBlock(new ResizeVideoEffect(picture.Width, picture.Height) { Letterbox = true });
            var resample = new AudioResamplerBlock(new AudioResamplerSettings(AudioFormatX.S16LE, sound.SampleRate, sound.Channels));
            var pictures = new BufferSinkBlock(VideoFormatX.I420) { IsSync = false };
            var sounds = new BufferSinkBlock(AudioFormatX.S16LE) { IsSync = false };

            // A full queue makes the ad wait until the channel needs it.
            TimeSpan? first = null;   // a file can start with a timestamp above zero
            pictures.OnVideoFrameBuffer += (_, e) =>
            {
                first ??= e.Frame.Timestamp;
                Add(_pictures, (e.Frame.Timestamp - first.Value, Copy(e.Frame.Data, e.Frame.DataSize)));
            };
            sounds.OnAudioFrameBuffer += (_, e) => Add(_sounds, Copy(e.Frame.Data, e.Frame.DataSize));
            _pipeline.OnStop += (_, _) => Finish();
            _pipeline.OnError += (_, e) => { Console.WriteLine($"Ad: {e.Message}"); Finish(); };

            _pipeline.Connect(source.VideoOutput, resize.Input);
            _pipeline.Connect(resize.Output, pictures.Input);
            _pipeline.Connect(source.AudioOutput, resample.Input);
            _pipeline.Connect(resample.Output, sounds.Input);

            if (!await _pipeline.StartAsync())
                Finish();
        }
        catch (Exception e)
        {
            Console.WriteLine($"Ad: {e.Message}");
            Finish();
        }
    }

    // Puts the ad's picture into the channel's frame. After the end of the ad the frame stays as it is.
    public void Fill(VideoFrameX frame, TimeSpan channelTime)
    {
        // Show the ad's newest picture for this moment. The frame rates of the ad and the channel may differ.
        var time = channelTime - Start + Tolerance;
        while (true)
        {
            if (_nextPicture == null)
            {
                if (!TryNext(_pictures, out var next))
                {
                    // The last picture stays as long as the one before it did.
                    if (_picture == null || time >= _picture.Value.Time + _pictureLength)
                        return;
                    break;
                }

                _nextPicture = next;
            }

            if (_nextPicture.Value.Time > time)
                break;
            _pictureLength = _nextPicture.Value.Time - (_picture?.Time ?? TimeSpan.Zero);
            (_picture, _nextPicture) = (_nextPicture, null);
        }

        if (_picture is { } picture)
            Marshal.Copy(picture.Data, 0, frame.Data, Math.Min(picture.Data.Length, frame.DataSize));
    }

    // Puts the ad's sound into a part of the channel's sound buffer.
    public void Fill(IntPtr data, int size, TimeSpan channelTime)
    {
        // If the channel lost sound or joined the break late, skip the same amount of the ad's sound.
        var late = channelTime - Start - TimeSpan.FromSeconds((double)_soundTaken / _bytesPerSecond);
        if (late > TimeSpan.FromMilliseconds(40))
            Take(IntPtr.Zero, (int)(late.TotalSeconds * _bytesPerSecond) / _sampleSize * _sampleSize);
        Take(data, size);
    }

    private void Take(IntPtr data, int size)
    {
        _soundTaken += size;
        while (size > 0)
        {
            if (_soundPosition == _sound.Length)
            {
                if (!TryNext(_sounds, out var next))
                    return;
                (_sound, _soundPosition) = (next, 0);
            }

            var count = Math.Min(size, _sound.Length - _soundPosition);
            if (data != IntPtr.Zero)
            {
                Marshal.Copy(_sound, _soundPosition, data, count);
                data += count;
            }

            _soundPosition += count;
            size -= count;
        }
    }

    private static byte[] Copy(IntPtr data, int size)
    {
        var copy = new byte[size];
        Marshal.Copy(data, copy, 0, size);
        return copy;
    }

    // Waits for the ad to be decoded. If nothing comes, gives the ad up, and the channel's own ads stay.
    private bool TryNext<T>(BlockingCollection<T> queue, [MaybeNullWhen(false)] out T item)
    {
        if (queue.TryTake(out item, TimeSpan.FromSeconds(5)))
            return true;
        Finish();
        return false;
    }

    private void Add<T>(BlockingCollection<T> queue, T item)
    {
        try
        {
            queue.Add(item, _stop.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or InvalidOperationException)
        {
            // The break is over, the rest of the ad isn't needed.
        }
    }

    private void Finish()
    {
        _pictures.CompleteAdding();
        _sounds.CompleteAdding();
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        Finish();
        await _pipeline.StopAsync();
        await _pipeline.DisposeAsync();
    }
}
