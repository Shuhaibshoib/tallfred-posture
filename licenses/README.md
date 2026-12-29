# Third-party parts

Tallfred itself is under the MIT License. It includes these parts under their own terms:

| Part | Licence | Changes |
|---|---|---|
| [MoveNet SinglePose Lightning](https://www.kaggle.com/models/google/movenet), by Google; ONNX export by [Xenova](https://huggingface.co/Xenova/movenet-singlepose-lightning) | Apache 2.0 | Converted to 8-bit integers for Tallfred, with the first and last layers left in full precision. See [docs/MODEL.md](../docs/MODEL.md). |
| [Anybody](https://github.com/Etcetera-Type-Co/Anybody) | SIL Open Font License 1.1 | Cut down to the letters and widths Tallfred uses, and renamed Tallfred Head and Tallfred Tall |
| [Onest](https://github.com/simpals/onest) | SIL Open Font License 1.1 | Cut down and renamed Tallfred Text, Tallfred Medium and Tallfred Strong |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | MIT | None |
| [.NET](https://github.com/dotnet/runtime) | MIT | Unused parts left out |
| [Windows App SDK](https://github.com/microsoft/WindowsAppSDK) | Microsoft Software License Terms | None |

The installer is made with [NSIS](https://nsis.sourceforge.io) (zlib licence).
