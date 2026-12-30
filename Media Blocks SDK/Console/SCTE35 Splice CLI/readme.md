# Media Blocks SDK .Net - SCTE35 Splice CLI (C#/Console)

A TV channel announces its ad breaks with SCTE-35 markers: small messages inside the MPEG-TS stream that say when a break starts and how long it lasts. This console application writes such markers, reads them, and replaces the ads of a channel with your own.

## How to use

```text
dotnet run -- write channel.ts
dotnet run -- read channel.ts
dotnet run -- replace channel.ts ad.mp4 out.ts
```

1. `write` makes a 15-second test channel with a 5-second break starting at 5 s.
2. `read` prints every marker in the file.
3. `replace` puts the picture and the sound of `ad.mp4` into every break and writes the result to `out.ts`. The channel and the ad both need video and audio.

`replace` also takes a live UDP or SRT address, for example `udp://127.0.0.1:5000`. It still writes a file. Press Enter to stop it.

## How the replacement works

The channel is decoded, and `Program.cs` keeps the list of breaks that the markers announce. While a break is on, the ad's picture and sound are copied over the channel's own, and the result is encoded again. `Ad.cs` decodes the ad ahead of time and converts it to the size and the sound format of the channel.

* An ad longer than the break is cut at the return. After a shorter one the channel's own picture and sound come back.
* If no return marker comes, the break ends after the length given in the first marker.
* Only `splice_insert` markers are followed, one break at a time.
* The whole channel is encoded again, not only the breaks, and the file from `replace` has no SCTE-35 markers.

## Used media blocks

* `VirtualVideoSourceBlock`, `VirtualAudioSourceBlock` - test picture and tone
* `H264EncoderBlock`, `AACEncoderBlock` - video and audio encoding
* `MPEGTSSinkBlock` - MPEG-TS output; `write` adds a SCTE-35 PID to it
* `BasicFileSourceBlock`, `MPEGTSDemuxBlock` - reading the markers of a file
* `UniversalSourceBlock` - decoding the channel and the ad
* `VideoSampleGrabberBlock`, `AudioSampleGrabberBlock` - access to the channel's frames
* `VideoResizeBlock`, `AudioResamplerBlock`, `BufferSinkBlock` - preparing the ad

## Pipelines of `replace`

```mermaid
graph LR
    UniversalSourceBlock -- video --> VideoSampleGrabberBlock --> H264EncoderBlock --> MPEGTSSinkBlock
    UniversalSourceBlock -- audio --> AudioSampleGrabberBlock --> AACEncoderBlock --> MPEGTSSinkBlock
```

```mermaid
graph LR
    Ad[UniversalSourceBlock, the ad] -- video --> VideoResizeBlock --> V[BufferSinkBlock]
    Ad -- audio --> AudioResamplerBlock --> A[BufferSinkBlock]
```

## Tested with

Windows 11 x64, .NET 10, VisioForge.DotNet.MediaBlocks 2026.12.29: MPEG-TS files, UDP and SRT.

## Supported frameworks

* .Net 8
* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)
