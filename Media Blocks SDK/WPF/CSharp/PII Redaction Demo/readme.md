# Media Blocks SDK .Net - PII Redaction Demo (C#/WPF)

Automatically obscures personally identifiable information in live video from a webcam, video file,
or RTSP/IP-camera stream using the `PIIRedactionBlock`. Three PII categories are detected and
redacted, each individually toggleable — even while the pipeline runs:

- **Faces** — YuNet face detector (MIT).
- **License plates** — FastALPR YOLOv9-T plate detector (MIT). Plates listed in **Allowed plates** stay
  visible: while that list has entries, each plate is read with the FastALPR plate-OCR model and left unmasked
  only on a confident exact match (spaces, dashes and case are ignored). Anything doubtful is masked. With an
  empty list no plate is read.
- **On-screen text** — PP-OCRv5 detection + recognition (Apache-2.0). Recognition always runs: it is what
  filters the detector's false positives (on a real scene the detector alone fires on textures and edges), so
  the detection, recognition, and dictionary models are all required when the text category is enabled. By
  default every recognized text region is redacted; an optional **text filter regex** narrows this to only the
  matching regions (e.g. `[\w.+-]+@[\w-]+\.[\w.]+` for e-mail addresses).

**Find small faces and plates (applies on Start, slower)** (off by default) detects faces and plates in overlapping 640-pixel
tiles of the frame as well as in the whole frame, so small or distant ones are masked too. Detection takes
several times longer: at 1080p a frame takes about 9 passes instead of 1. Turn it on for files with small
objects; on live video the stream keeps its frame rate but the masks come from older frames.

Redaction styles: **Gaussian blur**, **Pixelate** (mosaic) and **Solid fill**, switchable while the video runs.
`PIIRedactionSettings.DetectionMode` (`Auto` by default) decides when detection runs. A file is detected frame by
frame: each frame is masked from its own detections before it leaves the block, so playback runs at detection
speed. A camera or another live source is detected on a background worker so the video never waits. Each frame
gets the most recent regions, stretched in the direction the object moves, grown by a configurable padding and
kept for a configurable time after the detector last saw them.

## Run

1. On the **Models** tab the plate and text models are pre-filled (they ship next to the demo
   executable). Press **Download** to fetch the YuNet face detector (cached under
   `%USERPROFILE%/VisioForge/models`), or point the box at your own model.
2. On the **Redaction** tab pick the categories, the style, and tune the blur radius / mosaic size /
   fill color. Optionally enter a text filter regex to redact only matching text, and the plates to keep
   visible (comma-separated; the list can be edited while the video runs). Check **Find small faces and
   plates (applies on Start, slower)** when small or distant faces and plates are missed.
3. Pick a source on the **Source** tab. Check **Record the redacted video to MP4** to save the result, then
   press **Start**. Detected region counts are listed on the **Events** tab; the plates read against the
   allowed list, with their status, on the **Plates** tab.

## Models

| Stage | File | License | Source |
|-------|------|---------|--------|
| Face detector | `face_detection_yunet_2023mar.onnx` | MIT | [OpenCV Zoo — face_detection_yunet](https://github.com/opencv/opencv_zoo/tree/main/models/face_detection_yunet) |
| Plate detector | `yolo-v9-t-640-license-plates-end2end.onnx` | MIT | [FastALPR / open-image-models](https://github.com/ankandrew/open-image-models) |
| Plate recognizer (allowed plates only) | `cct_s_v1_global.onnx` | MIT | [FastALPR / fast-plate-ocr](https://github.com/ankandrew/fast-plate-ocr) |
| Text detection | `ch_PP-OCRv5_mobile_det.onnx` | Apache-2.0 | [PaddleOCR PP-OCRv5](https://github.com/PaddlePaddle/PaddleOCR) |
| Text recognition (always required for text) | `latin_PP-OCRv5_rec_mobile_infer.onnx` + `ppocrv5_latin_dict.txt` | Apache-2.0 | [PaddleOCR PP-OCRv5](https://github.com/PaddlePaddle/PaddleOCR) |

Model weights are **not** shipped with the SDK NuGet packages.

## Notes

- Until the first detection completes on a live source, the whole frame is filled with the fill color. A file
  is detected frame by frame, so every recorded frame is masked from its own detections. With **Record** checked
  the preview runs unsynced, so the recording doesn't lose frames.
- The block reports recognized content only for plates read against a non-empty allowed list; on-screen
  text is never exported.
