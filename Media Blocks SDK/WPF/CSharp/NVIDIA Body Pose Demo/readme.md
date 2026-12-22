# Media Blocks SDK .Net - NVIDIA Body Pose Demo (WPF)

This sample runs a camera or a video file through NVIDIA Body Pose. It finds the people in each frame, follows each one under a track number and reports 77 joints per person: the spine, head, arms, every finger and the legs. In 2D mode you get joint positions in pixels with a confidence each. In 3D mode you also get each joint's position in meters, its rotation and the root pose, but the video comes out about 4 seconds later at 30 fps, because the NVIDIA model answers a frame 119 frames after it sees it.

The skeletons can be drawn on the video, one color per person. The panel on the right lists every person with their box and how many joints were found; in 3D also their height and distance. You can record the result to MP4 and export every frame's poses to a JSONL file in the format of NVIDIA's BodyPose3DApp sample, with the frame timestamp and the joint names added.

## Requirements

- Windows x64 with an NVIDIA RTX GPU (Turing or newer) and a recent driver
- The NVIDIA AR SDK with the 3D body pose estimation and body detection features installed. Leave the SDK folder empty to use the default install or `NV_AR_SDK_PATH`, or point it at another copy.

## Features

- Camera or file source
- 2D or 3D mode
- All people or only the N largest, changed while the video plays
- Skeleton overlay on the GPU, switched on and off while the video plays
- Readout per person: track number, box, joints found; 3D: height and distance
- Availability check that tells a missing runtime, feature or model and an unsupported GPU apart
- Recording to MP4 and export to JSONL

## Used blocks

- `SystemVideoSourceBlock` - captures from the camera
- [UniversalSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/UniversalSourceBlock/) - decodes media files
- `NvidiaBodyPoseBlock` - runs NVIDIA Body Pose on the GPU, reports the poses and draws the skeletons
- `TeeBlock` - splits the video for the preview and the recording
- `H264EncoderBlock` - NVENC H264 encoder
- `MP4SinkBlock` - writes the MP4 file
- [VideoRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoRendering/) - renders video

## Supported frameworks

- .Net 10 (Windows x64)
