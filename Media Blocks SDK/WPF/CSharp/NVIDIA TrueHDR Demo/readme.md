# Media Blocks SDK .Net - NVIDIA TrueHDR Demo (WPF)

This sample plays an SDR video file through NVIDIA TrueHDR, which converts it to HDR10 on the GPU. You can watch the result and record it to an HDR10 MP4 file with the NVENC HEVC Main10 encoder. On a display with HDR turned on in Windows the preview is HDR; on an SDR display it is tone-mapped back to SDR, and the recording stays HDR10.

## Requirements

- Windows x64 with an NVIDIA RTX GPU (Turing or newer) and a recent driver
- The NVIDIA VFX runtime with the TrueHDR feature (`nvvfxtruehdr`) installed. Leave the SDK folder empty to use the default install, or point it at another copy.

## Features

- Peak luminance, contrast, saturation, middle gray and debanding, changed while the video plays
- Availability check that tells a missing runtime, a missing feature and an unsupported GPU apart
- Recording to an HDR10 MP4 file (HEVC Main10, BT.2020, PQ) with the audio track

## Used blocks

- [UniversalSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/UniversalSourceBlock/) - decodes media files
- `NvidiaTrueHdrBlock` - converts SDR video to HDR10 with NVIDIA TrueHDR on the GPU
- `TeeBlock` - splits the video for the preview and the recording
- `HEVCEncoderBlock` - NVENC HEVC Main10 encoder
- `AACEncoderBlock` - AAC audio encoder
- `MP4SinkBlock` - writes the MP4 file
- [VideoRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoRendering/) - renders video

## Supported frameworks

- .Net 10 (Windows x64)
