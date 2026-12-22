# Media Blocks SDK .Net - NVIDIA Video Frame Generation Demo (WPF)

This sample plays a video file through NVIDIA Video Frame Generation. The GPU adds one or three new frames between every two frames of the source, so a 30 fps video plays at 60 or 120 fps. The original frames are kept and the video lasts as long as before. You can watch the result and record it to MP4 with the NVENC H264 encoder. The status line shows the output frame rate and how long the first frame took, which includes loading the model on the GPU.

## Requirements

- Windows x64 with an NVIDIA RTX 40 series GPU (Ada) or newer and a recent driver
- The NVIDIA VFX runtime with the Video Frame Generation feature installed. Leave the SDK folder empty to use the default install, or point it at another copy.

## Features

- 2x or 4x frame rate
- Low, Medium and High quality
- Scene cut detection, so no frame is blended across a cut
- Availability check that tells a missing runtime, a missing feature and an unsupported GPU apart
- Recording to MP4 at the new frame rate

## Used blocks

- [UniversalSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/UniversalSourceBlock/) - decodes media files
- `NvidiaVideoFrameGenerationBlock` - runs NVIDIA Video Frame Generation on the GPU
- `VideoSampleGrabberBlock` - counts the output frames
- `TeeBlock` - splits the video for the preview and the recording
- `H264EncoderBlock` - NVENC H264 encoder
- `MP4SinkBlock` - writes the MP4 file
- [VideoRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoRendering/) - renders video

## Supported frameworks

- .Net 10 (Windows x64)
