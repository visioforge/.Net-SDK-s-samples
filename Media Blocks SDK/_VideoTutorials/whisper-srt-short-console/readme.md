# Media Blocks SDK .Net - whisper-srt-short-console (C#/Console)

The sample of the short video "Video to SRT Subtitles with Whisper in a Few Lines of C#": a console app that turns the speech in a video or audio file into SRT subtitles on this computer, with no cloud service. `UniversalSourceBlock` reads the audio of the file named on the command line (`dotnet run -- speech-clip.mp4`), `SpeechToTextBlock` runs Whisper with the Silero voice detector and prints each recognized sentence, `OutputSrtPath` writes `subtitles.srt`, and a `NullRendererBlock` with `IsSync` off lets Whisper run as fast as it can. Put the Whisper model `ggml-base.bin` ([whisper.cpp models](https://huggingface.co/ggerganov/whisper.cpp/tree/main)) and [`silero_vad.onnx`](https://github.com/visioforge/.Net-SDK-s-samples/releases/download/onnx-models-v1/silero_vad.onnx) in the working folder first. The [speech-to-text guide](https://www.visioforge.com/help/docs/dotnet/general/ai/speech-to-text/) covers the language, translation and the execution providers, and the WPF Live Subtitles Demo draws the captions on the playing video.

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk-net)
