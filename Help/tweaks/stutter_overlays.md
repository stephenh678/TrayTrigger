# Overlays: keep one

## Why it matters

An overlay draws over the game while it runs. One is normal. Running several is one of the first things stutter threads tell you to rule out, because each adds its own work and they can conflict. How much they cost depends on the game and the PC, and there is little careful testing of most of them, so turning them off may change nothing. It is still a quick thing to try: keep the overlay you use, turn the rest off, and see if the stutter goes.

The one with a measured cost is NVIDIA's **Game Filters and Photo Mode**. In Tom's Hardware's tests in December 2024 it lowered frame rates by up to 15% in some games, even with no filter in use. NVIDIA has since turned it off by default, but it is worth checking that yours is off.

## Where each switch is

- **Discord**: User Settings > Game Overlay > Enable in-game overlay. Discord's hardware acceleration is a separate switch under Advanced; see the Browser and chat apps page.
- **NVIDIA App**: Settings > Features > In-game overlay. The statistics overlay and Instant Replay turn off with it. To keep the overlay and drop only the costly part, turn off Game Filters and Photo Mode in the overlay's own settings there, then restart the game.
- **RivaTuner (RTSS)**: in RTSS, set "Show On-Screen Display" to Off, or add the game to its profiles with the OSD off. MSI Afterburner's OSD runs through RTSS.
- **Medal**: Settings > Overlay.
- **Overwolf**: Settings > Overlay & Hotkeys, per app.
- **Xbox Game Bar**: TrayTrigger's Disable Xbox Game Bar Overlay tweak turns it off, or Windows Settings > Gaming > Game Bar.
- **Steam**: Settings > In Game > Enable the Steam overlay while in-game. Steam's overlay only exists while a game runs, so Stutter Check doesn't count it; if you keep one overlay, this is a good one to keep.

## Details

Stutter Check finds overlays by their running processes, so an app that is closed before you play won't be listed even if its overlay is on. It can't tell whether Game Filters and Photo Mode is on.
