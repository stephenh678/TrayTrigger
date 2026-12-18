# Disable Game Bar Captures and Background Recording

Game Bar captures is Windows' built-in game recording: screenshots and video clips of your games, and background recording, which keeps the last few minutes so you can save something after it happened.

## What it changes

Turns off the Game Bar capture feature as a whole: background recording ("Record what happened"), manual Win+Alt+R recording, and Game Bar screenshots.

## Why it helps

- **What you'd notice:** Windows stops recording your gameplay in the background, which can remove small frame dips. Win+Alt+R recording and Game Bar screenshots stop working too.
- Background recording keeps a hardware encoder (NVENC, AMD VCE, Intel QuickSync) running and writes a rolling clip to disk the whole time a game runs. That is encoder contention for anything else using it and constant SSD writes.
- The Game Bar capture pipeline also hooks into the game swap chain, which some games and overlays dislike.

## Trade-offs

- You lose Game Bar clips and screenshots. OBS, ShadowPlay, and ReLive still work.
- No restart and no administrator rights needed.

## Details

- Sets GameDVR_Enabled=0 under HKEY_CURRENT_USER\System\GameConfigStore, and AppCaptureEnabled=0 plus HistoricalCaptureEnabled=0 under HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\GameDVR.
- HistoricalCaptureEnabled is the specific "Record what happened" switch on Windows 11; AppCaptureEnabled is the overall captures switch.
- Putting it back turns captures on again and removes HistoricalCaptureEnabled, so "Record what happened" goes back to Windows' own setting, which is off. It is never turned on by putting back.
