# Windows High-Performance GPU Preference (profile)

A PC with two graphics processors, usually a laptop, has a power-saving one built into the processor and a faster separate graphics card. Windows chooses which one runs each program, and lets you choose it per program under Settings > Display > Graphics.

## What it changes

Registers the game's exe with Windows as "High performance" under Graphics settings for the duration of the session, so it runs on the discrete GPU (the separate graphics card, such as an NVIDIA or AMD one) rather than an integrated one.

## Why it helps

- On laptops and some desktops with both an integrated and a discrete GPU, Windows or the driver can send an unrecognised game to the integrated one. The result is very low frame rates with no obvious cause.
- This writes the exact per-exe preference that the Windows Settings page writes, so the discrete GPU is chosen without you having to add the game by hand.

## Trade-offs

- No effect on a single-GPU desktop.
- Windows reads this preference when the game creates its graphics device, which is why the profile applies it before the game starts.
- For a Steam game, TrayTrigger starts it through Steam, which doesn't say which program in the game's folder is the game. So the first launch from TrayTrigger skips this, and the launch details say so. TrayTrigger notes the game's program while it runs and uses it from the next launch on, as long as it's still in the folder Steam has the game installed in. A game you start from Steam itself isn't tracked.
- Kept for the program file the game's Executable points at. For a game started by a `.bat` or `.cmd`, that is the script, so the preference doesn't reach the game it starts (see Games started by a script in How a game is launched).

## Details

- Writes GpuPreference=2 for the exe path under HKEY_CURRENT_USER\Software\Microsoft\DirectX\UserGpuPreferences.
- On exit the previous value is restored, or the entry is removed if there was none.
