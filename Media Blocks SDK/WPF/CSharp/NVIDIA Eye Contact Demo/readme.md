# Media Blocks SDK .Net - NVIDIA Eye Contact Demo (WPF)

This sample runs a camera or a video file through NVIDIA Eye Contact. In Redirection mode the eyes are turned toward the camera, so the person seems to look at the viewer while reading from the screen. In Estimation mode the picture is left alone and only the gaze is measured. The panel on the right shows the gaze angles of every face with its track number. You can record the result to MP4 with the NVENC H264 encoder. The log shows how long the first frame took, which includes loading the model on the GPU.

## Requirements

- Windows x64 with an NVIDIA RTX GPU (Turing or newer) and a recent driver
- The NVIDIA AR SDK with the gaze redirection feature installed. Leave the SDK folder empty to use the default install or `NV_AR_SDK_PATH`, or point it at another copy.

## Features

- Camera or file source
- Redirection and Estimation modes, switched while the video plays
- One person or up to eight, eye size sensitivity and random look-away, changed while the video plays
- Gaze angles and track number of each face
- Availability check that tells a missing runtime, feature or model and an unsupported GPU apart
- Recording to MP4

## Used blocks

- `SystemVideoSourceBlock` - captures from the camera
- [UniversalSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/UniversalSourceBlock/) - decodes media files
- `NvidiaEyeContactBlock` - runs NVIDIA Eye Contact on the GPU and reports the gaze
- `TeeBlock` - splits the video for the preview and the recording
- `H264EncoderBlock` - NVENC H264 encoder
- `MP4SinkBlock` - writes the MP4 file
- [VideoRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoRendering/) - renders video

## Supported frameworks

- .Net 10 (Windows x64)
