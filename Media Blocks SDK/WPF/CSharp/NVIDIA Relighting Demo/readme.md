# Media Blocks SDK .Net - NVIDIA Relighting Demo (WPF)

This sample runs a camera or a video file through NVIDIA Relighting. AI Green Screen separates the person from the background, the person is lit by an HDRI panorama, and the result goes over the original background, an image of your choice, or the panorama itself. You can turn the light around the person with the pan slider or let it rotate on its own, and change the field of view, the panorama, the background and the matte while the video plays. The result can be recorded to MP4 with the NVENC H264 encoder. The log shows how long the start took; for a file this includes loading the models on the GPU.

Three panoramas from Poly Haven (CC0) come with the sample in the `HDRI` folder; see `HDRI/SOURCES.md`. Any equirectangular `.hdr` or `.exr` panorama with a 2:1 aspect ratio works.

## Requirements

- Windows x64 with an NVIDIA RTX GPU (Turing or newer) and a recent driver
- The NVIDIA Video Effects SDK with the `nvvfxrelighting` and `nvvfxgreenscreen` features installed. Leave the SDK folder empty to use the default install or `NV_VIDEO_EFFECTS_PATH`, or point it at another copy.

## Features

- Camera or file source
- HDRI panorama picker, pan with automatic rotation, vertical field of view
- Original, Image and Environment backgrounds
- AI Green Screen matte (quality or performance) or the alpha channel of the source as the matte
- Every setting changes while the video plays
- Availability check that tells a missing runtime or feature and an unsupported GPU apart
- Recording to MP4

## Used blocks

- `SystemVideoSourceBlock` - captures from the camera
- [UniversalSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/UniversalSourceBlock/) - decodes media files
- `NvidiaRelightingBlock` - runs AI Green Screen and NVIDIA Relighting on the GPU
- `TeeBlock` - splits the video for the preview and the recording
- `H264EncoderBlock` - NVENC H264 encoder
- `MP4SinkBlock` - writes the MP4 file
- [VideoRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoRendering/) - renders video

## Supported frameworks

- .Net 10 (Windows x64)
