# Audio Visualizer Demo

A WPF demo for the VisioForge Media Blocks SDK: plays an audio file and renders the selected visualizer next to the audio output.

## Features

The demo offers four audio visualizer blocks:

1. **Wavescope** - oscilloscope-style waveform
2. **Spectrascope** - frequency spectrum bars
3. **Synaescope** - synaesthesia-style colors driven by the audio
4. **Spacescope** - stereo dots and lines

The audio file is split with a `TeeBlock`: one branch feeds the visualizer and the video renderer, the other the audio output device.

## Requirements

- .NET 10 Windows runtime
- Windows (x64)
- VisioForge Media Blocks SDK NuGet packages

## Target framework

`net10.0-windows`, platform target `x64`.

## Usage

1. Click "Browse..." and select an audio file.
2. Choose a visualizer from the dropdown.
3. Click "Start" to play the file with the visualization.
4. Click "Stop" to end playback.
