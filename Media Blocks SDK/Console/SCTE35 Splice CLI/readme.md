# Media Blocks SDK .Net - SCTE35 Splice CLI (C#/Console)

This console application shows the SCTE-35 ad marker API. It writes an MPEG-TS file from test sources, inserts a splice out and a splice in while recording, then reads the file back and prints every splice event the demuxer raises.

## Used media blocks

* `VirtualVideoSourceBlock` - generated video test signal
* `H264EncoderBlock` - H.264/AVC video encoding
* `VirtualAudioSourceBlock` - generated audio test tone
* `AACEncoderBlock` - AAC audio encoding
* `MPEGTSSinkBlock` - MPEG-TS file output with a SCTE-35 PID
* `BasicFileSourceBlock` - file playback
* `MPEGTSDemuxBlock` - MPEG-TS demuxer with SCTE-35 enabled
* `NullRendererBlock` - discards the video

## How to use

1. Run the application. Pass the output file name as the first parameter to change it from `scte35-demo.ts`.
2. Wait about 12 seconds while the file is recorded with a 5-second break from 3 s to 8 s.
3. The application reads the file back and prints the splice events.

## Pipeline

```mermaid
graph LR
    VirtualVideoSourceBlock -- video --> H264EncoderBlock --> MPEGTSSinkBlock
    VirtualAudioSourceBlock -- audio --> AACEncoderBlock --> MPEGTSSinkBlock
```

```mermaid
graph LR
    BasicFileSourceBlock --> MPEGTSDemuxBlock --> NullRendererBlock
```

## Supported frameworks

* .Net 8
* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)
