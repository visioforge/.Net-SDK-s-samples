# Media Blocks SDK .Net - VST® 3 Audio Effects Demo (C#/WPF)

![VST Compatible logo](vst-compatible-logo.png)

This application plays a microphone or an audio file through a chain of up to four VST 3 audio effect plug-ins to the speakers, and can record the result to MP3. Pick an installed plug-in (from `C:\Program Files\Common Files\VST3`) or a `.vst3` bundle folder with **...**, and press **Add**. Select an effect in the list to set its parameters with the sliders, press **Editor** to open its own window, or tick **Bypass** to hear the audio without it. Bypass, the parameters and the editor work during playback; effects are added and removed while stopped, and keep their settings from one run to the next.

No plug-in comes with the SDK. Free ones to try, each from its own author (64-bit VST3 version):

* [RNNoise](https://github.com/werman/noise-suppression-for-voice/releases) - noise suppression
* [ZL Equalizer 2](https://github.com/ZL-Audio/ZLEqualizer/releases) - dynamic equalizer, de-esser
* [ZL Compressor](https://github.com/ZL-Audio/ZLCompressor/releases) - compressor
* [Dragonfly Reverb](https://github.com/michaelwillis/dragonfly-reverb/releases) - reverb
* [Airwindows Consolidated](https://github.com/baconpaul/airwin2rack/releases/tag/DAWPlugin) - limiter, mastering, de-esser

## Used media blocks

* `SystemAudioSourceBlock` - Microphone capture
* `UniversalSourceBlock` - Audio file playback
* `VST3AudioBlock` - A VST 3 audio effect plug-in, one per effect
* `TeeBlock` - Splits the audio between the speakers and the recording
* `AudioRendererBlock` - Playback to the speakers
* `MP3OutputBlock` - MP3 recording

## Pipeline

```mermaid
graph LR
    Source[SystemAudioSourceBlock or UniversalSourceBlock] -- audio --> VST1[VST3AudioBlock]
    VST1 -- audio --> VST2[VST3AudioBlock ...]
    VST2 -- audio --> TeeBlock
    TeeBlock -- audio --> AudioRendererBlock
    TeeBlock -- audio --> MP3OutputBlock
```

## Supported frameworks

* .Net 10

VST is a registered trademark of Steinberg Media Technologies GmbH.

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)
