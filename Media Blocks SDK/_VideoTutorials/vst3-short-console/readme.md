# Media Blocks SDK .Net - vst3-short-console (C#/Console)

The sample of the short video "Denoise a Microphone with VST® 3 in a Few Lines of C#": a console app that records a microphone through the free RNNoise VST® 3 plug-in to `clean.mp3` until Enter is pressed. `SystemAudioSourceBlock` opens the microphone named on the command line (`dotnet run -- BRIO` takes the first one whose name contains "BRIO"), or the default microphone, or else the first one that is not a loopback. `VST3AudioBlock` runs the plug-in from its `.vst3` bundle and `MP3OutputBlock` writes the result. Install the 64-bit VST3 version of [RNNoise](https://github.com/werman/noise-suppression-for-voice/releases) so that `rnnoise.vst3` is in `C:\Program Files\Common Files\VST3`; no plug-in comes with the SDK. The [VST® 3 plug-in host guide](https://www.visioforge.com/help/docs/dotnet/mediablocks/AudioProcessing/#vst-3-plug-in-host) covers the parameters, presets and the plug-in's editor window, and the WPF VST3 Audio Effects Demo chains up to four plug-ins.

VST is a registered trademark of Steinberg Media Technologies GmbH.

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk-net)
