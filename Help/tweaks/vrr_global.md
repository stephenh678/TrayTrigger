# Variable Refresh Rate for Windowed Games

Variable refresh rate (VRR) lets the display change its refresh rate to match the game's frame rate, frame by frame, instead of refreshing at a fixed rate. That avoids tearing (parts of two frames on screen at once) without the delay of V-Sync. NVIDIA calls it G-SYNC, AMD FreeSync, and the open standard is Adaptive-Sync; the display and the graphics card both have to support it.

## What it changes

Lets Windows 11 engage G-SYNC, FreeSync, or Adaptive-Sync for windowed and borderless DirectX 11 games, not only exclusive fullscreen ones.

## Why it helps

- Most modern games run borderless. Without this, a borderless DX11 game on a VRR monitor can fall back to a fixed refresh rate, bringing tearing or judder back, unless the GPU driver forces windowed VRR on its own.
- Costs nothing when the display is not VRR-capable, which is why it is part of the recommended set.

## Trade-offs

- Windows 11 only. On Windows 10 the setting has no effect.
- A small number of games misbehave with windowed VRR; Windows lets you exclude them per game on the same settings page.
- No restart and no administrator rights needed.

## Details

- Adds VRROptimizeEnable=1 to DirectXUserGlobalSettings under HKEY_CURRENT_USER\Software\Microsoft\DirectX\UserGpuPreferences. Put Back removes the token.
- Same as Windows Settings, Display, Graphics, Default graphics settings, Variable refresh rate.
