# Media Blocks SDK .Net - whisper-srt-short-console (C#/Console)

El ejemplo del vídeo corto "Video to SRT Subtitles with Whisper in a Few Lines of C#": una aplicación de consola que convierte la voz de un archivo de vídeo o audio en subtítulos SRT en este equipo, sin ningún servicio en la nube. `UniversalSourceBlock` lee el audio del archivo indicado en la línea de comandos (`dotnet run -- speech-clip.mp4`), `SpeechToTextBlock` ejecuta Whisper con el detector de voz Silero e imprime cada frase reconocida, `OutputSrtPath` escribe `subtitles.srt`, y un `NullRendererBlock` con `IsSync` desactivado deja que Whisper trabaje tan rápido como pueda. Coloque antes en la carpeta de trabajo el modelo de Whisper `ggml-base.bin` ([modelos de whisper.cpp](https://huggingface.co/ggerganov/whisper.cpp/tree/main)) y [`silero_vad.onnx`](https://github.com/visioforge/.Net-SDK-s-samples/releases/download/onnx-models-v1/silero_vad.onnx). La [guía de voz a texto](https://www.visioforge.com/help/es/docs/dotnet/general/ai/speech-to-text/) trata el idioma, la traducción y los proveedores de ejecución, y la demo WPF Live Subtitles Demo dibuja los subtítulos sobre el vídeo en reproducción.

## Frameworks compatibles

* .Net 10

---

[Visite la página del producto.](https://www.visioforge.com/media-blocks-sdk-net)
