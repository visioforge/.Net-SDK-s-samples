# Media Blocks SDK .Net - WebRTC Video Call (C#/MAUI)

This application holds a two-way video call with a web browser over WebRTC, with no media server. It sends its camera and microphone to the browser and shows and plays what the browser sends back. The microphone goes through echo cancellation, so the browser's voice from the speakers is not sent back to the caller. The sink block runs the signalling server and serves the call page from `Resources/Raw/wwwroot`: press **START**, open the call page in a browser and press **Call**. **MUTE** and **CAMERA OFF** work during the call; hang up in the browser and call again as often as you like.

## Platforms

* **Windows, macOS (Mac Catalyst)** - the browser runs on the same computer: **OPEN CALL PAGE** opens `http://127.0.0.1:8090/?signalling=8443`. The WebRTC plugins come in `VisioForge.CrossPlatform.Core.Windows.Adds.x64` and `VisioForge.CrossPlatform.Core.macOS.Adds`.
* **iOS** - the browser runs on another computer on the same Wi-Fi network: the app listens on every interface and shows the phone's address. Browsers give a page the camera and microphone only on `https://` or `localhost`, so for a test start Chrome with `--unsafely-treat-insecure-origin-as-secure=http://<phone address>:8090`. For a real deployment host the call page on your own `https://` site and give the sink a certificate (`SignallingServerCertificate`, `SignallingServerKey`), as the WPF demo's readme describes.
* **Android** - not yet: the Android redist does not include the WebRTC plugins.

## Used media blocks

* `SystemVideoSourceBlock` - Camera video capture
* `SystemAudioSourceBlock` - Microphone audio capture
* `VideoBalanceBlock` - Camera off (a black picture)
* `VolumeBlock` - Microphone mute
* `EchoCancellationBlock` - Echo cancellation, noise suppression and gain control
* `TeeBlock` - Splits the camera to the preview and to the browser
* `VideoRendererBlock` - Local preview and the browser's video
* `AudioRendererBlock` - The browser's audio
* `WebRTCSinkBlock` - WebRTC to the browser, signalling and web server built in
* `WebRTCSourceBlock` - WebRTC from the browser, waits for the call page to call it

## Pipeline

```mermaid
graph LR
    SystemVideoSourceBlock -- video --> VideoBalanceBlock
    VideoBalanceBlock -- video --> TeeBlock
    TeeBlock -- video --> VideoRendererBlock
    TeeBlock -- video --> WebRTCSinkBlock
    SystemAudioSourceBlock -- audio --> VolumeBlock
    VolumeBlock -- audio --> EchoCancellationBlock
    EchoCancellationBlock -- audio --> WebRTCSinkBlock
    WebRTCSourceBlock -- video --> VideoRendererBlock2[VideoRendererBlock]
    WebRTCSourceBlock -- audio --> EchoCancellationBlock
    EchoCancellationBlock -- audio --> AudioRendererBlock
```

## Test caller video

The screenshots in the guide use a stock clip as the browser's camera: [Woman Talking In Front of Camera](https://www.pexels.com/video/woman-talking-in-front-of-camera-8048249/) from Pexels, under the [Pexels License](https://www.pexels.com/license/) (free to use, no attribution required). Convert it to `.y4m` and start Chrome with `--use-fake-device-for-media-stream --use-file-for-fake-video-capture=<clip>.y4m`. Chrome's fake microphone is a short beep twice a second, and that is what the app plays; add `--use-file-for-fake-audio-capture=<speech>.wav` for a voice instead.

## Supported frameworks

* .Net 10

---

[Visit the product page.](https://www.visioforge.com/media-blocks-sdk)
