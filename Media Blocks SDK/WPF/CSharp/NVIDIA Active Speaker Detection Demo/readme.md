# Media Blocks SDK .Net - NVIDIA Active Speaker Detection Demo (WPF)

This sample shows which face in the video is speaking and which audio belongs to which face. It runs a camera with its microphone, or a video file with one audio file per speaker, through NVIDIA Active Speaker Detection. A file can also come with its mixed audio and a diarization (who speaks when) in mixed mode. Each face gets a box: red while no audio is bound to it, blue once one is, green while it speaks. The panel on the right lists every face with its track number, its audio ID and whether it speaks.

The detector answers each frame about three seconds after it got it, so the block holds the video and the sound for that time. Playback starts about three seconds late, and the log says how long the model took to load.

## Requirements

- Windows x64 with an NVIDIA RTX GPU (Turing or newer) and a recent driver
- The NVIDIA AR SDK with the Active Speaker Detection feature installed. Leave the SDK folder empty to use the default install or `NV_AR_SDK_PATH`, or point it at another copy.

## Features

- Camera and microphone, or a video file with up to five audio files (one per speaker), or with the video's own sound
- Mixed mode: the mixed audio and a diarization JSON in the format of NVIDIA's sample
- Face boxes with track and audio IDs drawn on the video
- Voice activity filter and smoothing
- Availability check that tells a missing runtime, feature or model and an unsupported GPU apart

## Used blocks

- `SystemVideoSourceBlock` - captures from the camera
- `SystemAudioSourceBlock` - captures from the microphone
- [UniversalSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/UniversalSourceBlock/) - decodes media files
- `NvidiaActiveSpeakerDetectionBlock` - runs NVIDIA Active Speaker Detection on the GPU
- [VideoRendererBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/VideoRendering/) - renders video
- `AudioRendererBlock` - plays the first audio track
- `NullRendererBlock` - takes the other audio tracks

## Supported frameworks

- .Net 10 (Windows x64)
