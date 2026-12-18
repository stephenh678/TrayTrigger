# Third-party notices

TrayTrigger is MIT-licensed (see LICENSE). It also ships the following third-party code and sounds, each under its own licence.

## Microsoft WebView2 SDK 1.0.4370.26

- **What it does here:** shows the trailer page inside Game Details (Views/GameDetailsDialog.Trailer.cs), in the
  WebView2 runtime that comes with Windows. Only the SDK's libraries ship with TrayTrigger, not the runtime.
- **Source:** the `Microsoft.Web.WebView2` package on NuGet.
- **Licence:** Copyright (C) Microsoft Corporation, under the BSD-style licence in the package's `LICENSE.txt`
  (redistribution in binary form with the copyright notice, its conditions and its disclaimer), reproduced here:
  > Redistribution and use in source and binary forms, with or without modification, are permitted provided that the
  > following conditions are met: redistributions of source code must retain the copyright notice, this list of
  > conditions and the disclaimer; redistributions in binary form must reproduce them in the documentation and/or other
  > materials provided with the distribution; and the name of Microsoft Corporation and its contributors may not be used
  > to endorse or promote products derived from this software without specific prior written permission. The software
  > is provided "as is", without any warranty.

## hls.js 1.7.4

- **What it does here:** plays a game's Steam trailer on the page Game Details' Media tab writes
  (Services/TrailerPage.cs), shown in Game Details through WebView2, or in your web browser. It is written beside that page with its licence, in TrayTrigger's local cache folder
  (Media\Player).
- **Source:** the `hls.js` package on npm, `dist/hls.min.js`, verified against npm's published integrity hash
  (`sha512-3GlxGdPvT2YHvQYOt+yOzT/DEior/qJVNIylHA77kgeoBTdQQqi70GwefNEUmHQeNGyjC8U62+bruqW/Tpm+tg==`).
  Kept unmodified in `Assets/ThirdParty/hls.js/`.
- **Project:** https://github.com/video-dev/hls.js
- **Licence:** Apache License 2.0. Copyright (c) 2017 Dailymotion; parts derived from videojs-contrib-hls,
  Copyright (c) 2013-2015 Brightcove. The full notice is in `Assets/ThirdParty/hls.js/LICENSE`, and the licence text at
  https://www.apache.org/licenses/LICENSE-2.0.

## Material sound resources (Google)

- **What it does here:** the three sounds a controller makes (Services/ControllerSounds.cs):
  `navigation_hover-tap`, `navigation_forward-selection-minimal` and `navigation_backward-selection-minimal`.
- **Source:** Google's Material sound resources (https://material.io/design/sound/sound-resources.html, since taken
  down), by way of https://github.com/nana-4/materia-sound-theme, which states the same source and licence.
- **Changes:** converted from Ogg Vorbis to WAV, the silence at the start and end trimmed, and the volume matched.
  Kept in `Assets/ThirdParty/material-sounds/`.
- **Licence:** Creative Commons Attribution 4.0 International (CC BY 4.0). Copyright Google LLC. The licence text is at
  https://creativecommons.org/licenses/by/4.0/.

## mdbr-leaf-ir (MongoDB)

- **What it does here:** Smart Search's matching model, shipped with TrayTrigger in Models\ask
  (Services/Ask/AskModel.cs). It turns a sentence
  into numbers so that sentences with the same meaning can be compared, on this PC, while Smart Search is open.
- **Source:** https://huggingface.co/MongoDB/mdbr-leaf-ir , the files `onnx/model_quantized.onnx`,
  `onnx/model_quantized.onnx_data`, `vocab.txt` and `2_Dense/model.safetensors` (shipped as `dense.safetensors`),
  unmodified, verified against the SHA-256 values in AskModel.cs. The build takes them from TrayTrigger's own GitHub
  release `ask-model-2`.
- **Licence:** Apache License 2.0. The model card states it; the licence text is at
  https://www.apache.org/licenses/LICENSE-2.0 and ships beside the files as `LICENSE.txt`.

## mdbr-leaf-mt (MongoDB)

- **What it does here:** Smart Search's command model, shipped with TrayTrigger in Models\ask-mt. It matches
  wordings with commands and with wordings the user taught Smart Search, on this PC, while Smart Search is open.
- **Source:** https://huggingface.co/MongoDB/mdbr-leaf-mt , the files `onnx/model_quantized.onnx`,
  `onnx/model_quantized.onnx_data`, `vocab.txt` and `2_Dense/model.safetensors` (shipped as `dense.safetensors`),
  unmodified, verified against the SHA-256 values in AskModel.cs. The build takes them from TrayTrigger's own GitHub
  release `ask-model-mt-1`.
- **Licence:** Apache License 2.0, https://www.apache.org/licenses/LICENSE-2.0 , beside the files as `LICENSE.txt`.

## snowflake-arctic-embed-m-v1.5 (Snowflake)

- **What it does here:** the larger model mdbr-leaf-ir is paired with. It is not shipped: it reads Help and the
  commands while TrayTrigger is built, and the numbers it gives are kept in the app (Services/Ask/AskStoredVectors.bin).
- **Source:** https://huggingface.co/Snowflake/snowflake-arctic-embed-m-v1.5 , `onnx/model_int8.onnx`.
- **Licence:** Apache License 2.0, https://www.apache.org/licenses/LICENSE-2.0 .

## ONNX Runtime 1.32.0

- **What it does here:** runs the two models above.
- **Source:** the `Microsoft.ML.OnnxRuntime` package on NuGet. https://github.com/microsoft/onnxruntime
- **Licence:** MIT License. Copyright (c) Microsoft Corporation. Its third-party notices are in the package's
  `ThirdPartyNotices.txt`.

## Microsoft.ML.Tokenizers 3.0.0

- **What it does here:** splits a sentence into the model's word pieces (BertTokenizer).
- **Source:** the `Microsoft.ML.Tokenizers` package on NuGet. https://github.com/dotnet/machinelearning
- **Licence:** MIT License. Copyright (c) .NET Foundation and Contributors.
