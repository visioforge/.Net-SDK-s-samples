# Media Blocks SDK .Net - NVIDIA Video Super Resolution Demo (WPF)

This sample plays a video file through NVIDIA Video Super Resolution (VSR). The upscale modes enlarge the video to the size you enter, the denoise and deblur modes clean it up at its own size. You can watch the result and record it to MP4 with the NVENC H264 encoder. The status line shows the frame rate and how long the first frame took, which includes loading the model on the GPU.

## Requirements

- Windows x64 with an NVIDIA RTX GPU (Turing or newer) and a recent driver
- The NVIDIA VFX runtime with the Video Super Resolution feature installed. Leave the SDK folder empty to use the default install, or point it at another copy.

## Features

- All VSR modes: upscale (Low to Ultra, Streaming), denoise, deblur, high bitrate
- Output size for the upscale modes
- Strength, changed while the video plays
- Availability check that tells a missing runtime, a missing feature and an unsupported GPU apart
- Recording to MP4

## Used blocks

- [UniversalSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/UniversalSourceBlock/) - decodes media files
- `NvidiaVideoSuperResolutionBlock` - runs NVIDIA Video Super Resolution on the GPU
- `VideoSampleGrabberBlock` - counts the processed frames
- `TeeBlock` - splits the video for the preview and the recording
- `H264EncoderBlock` - NVENC H264 encoder
- `MP4SinkBlock` - writes the MP4 file
- [VideoRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoRendering/) - renders video

## Supported frameworks

- .Net 10 (Windows x64)
