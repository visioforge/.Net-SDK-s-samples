# Media Blocks SDK .Net - NVIDIA Studio Voice Demo (WPF)

This sample runs a microphone or a media file through NVIDIA Studio Voice, which removes noise and room echo from speech and makes it sound like it was recorded on a studio microphone. You hear the result on the speakers and can record it to WAV. Tick Bypass while it plays to compare with the original. The status line shows how long the model took to load.

## Requirements

- Windows x64 with an NVIDIA RTX GPU (Turing or newer) and a recent driver
- The NVIDIA Audio Effects (AFX) SDK with the Studio Voice features and models for your GPU. Set `AFX_SDK_ROOT` to its folder or type the folder in the demo.

## Features

- Low-latency mode (about 80 ms, for a live microphone) and high-quality mode (about 6 s, for files)
- Mic profiles for the low-latency mode
- Bypass, switched while the audio plays
- Availability check that tells a missing runtime, feature, model and an unsupported GPU apart
- Recording to WAV

## Used blocks

- `SystemAudioSourceBlock` - captures the microphone
- [UniversalSourceBlock](https://www.visioforge.com/help/docs/dotnet/mediablocks/Sources/UniversalSourceBlock/) - decodes media files
- `NvidiaStudioVoiceBlock` - runs NVIDIA Studio Voice on the GPU
- `AudioSampleGrabberBlock` - measures the processed audio
- `TeeBlock` - splits the audio for the speakers and the recording
- `AudioRendererBlock` - plays the audio
- `WAVSinkBlock` - writes the WAV file

## Supported frameworks

- .Net 10 (Windows x64)
