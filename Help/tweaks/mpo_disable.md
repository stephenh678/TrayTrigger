# Disable Multiplane Overlay (MPO)

Multiplane Overlay (MPO) is a way for the graphics card to show a game, a video or the mouse pointer as their own layers, put together by the display hardware rather than by Windows' desktop compositor. It saves work, but on some PCs it causes flickering or black flashes.

## What it changes

Turns off the Desktop Window Manager multiplane overlay path, where the display controller composes a game window directly instead of the desktop compositor doing it.

## Why it helps

- **What you'd notice:** on a PC that has the problem, flicker, stutter or a brief black screen in borderless games stops. A PC without it sees no change.
- On some GPU, driver, and monitor combinations that path causes intermittent stutter, flickering, or a brief black screen when a borderless game sits on top of other windows.
- This registry value is the workaround NVIDIA documents for those symptoms, and it applies to AMD and Intel systems too.

## Trade-offs

- The overlay path normally saves a little GPU work and a little latency, so turn this on only if you actually see the symptoms.
- Newer drivers have fixed most of the original cases.
- Opt-in, off by default, and skipped by Apply Performance Preset.

> Requires administrator rights and a restart.

## Details

- Sets OverlayTestMode=5 under HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\Dwm. Put Back deletes the value, which is the Windows default.
