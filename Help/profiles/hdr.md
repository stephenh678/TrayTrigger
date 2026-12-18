# Enable HDR (profile)

HDR (High Dynamic Range) is a display mode with a far wider range of brightness and colour than the standard SDR: brighter highlights, deeper shadows and more saturated colour, on a display that supports it. Windows has a Use HDR switch for each display; games that support HDR use it when it is on.

## What it changes

Turns on Windows' native "Use HDR" display mode for the duration of the session, then puts every display back to whatever it was set to before the game launched.

## Per game

Edit Game > Performance has an **HDR** choice for each game, when the PC has an HDR-capable display:

- **Profile setting** follows this switch, like every other game on the Optimized or Aggressive profile. This is how every game starts out.
- **On for this game** turns HDR on when that game launches and back off when it exits, whatever its profile - even a game on Off, where HDR is then the only thing the session changes.
- **Off for this game** leaves HDR alone for a game that looks washed out or over-bright in HDR, while the rest of your games on the profile still get it.

HDR is one setting for the whole PC, so it is decided by the first game you start: a second game started while the first is still running neither adds HDR nor takes it away. A change to a game's HDR choice is recorded in Activity & History.

This is for games that support HDR. Auto HDR, which adds HDR-style brightness and colour to games that do not, has its own choice below this one and needs HDR on: see Enable Auto HDR.

## Why it helps

- **What you'd notice:** an HDR game shows its full HDR colour and brightness without you turning Windows HDR on before playing and off again after.
- Some games only render their full HDR color and brightness range when Windows itself is already in HDR mode - if HDR is off system-wide, the game falls back to SDR even if it supports HDR.
- This flips the same switch as Settings > System > Display > HDR, so you don't have to turn it on by hand before playing and remember to turn it back off after.

## Trade-offs

- Only applies to displays Windows already reports as HDR-capable. Displays without HDR support are left untouched.
- A display already in HDR before the game launched is left alone, and is left in HDR afterward rather than being forced off.
- Not every game renders HDR well - one that doesn't can look washed out, over-bright, or have crushed blacks with this on. This is why the tweak defaults off even though it lives under Optimized.
- Affects every app on that display while the game runs, not just the game itself, since HDR is a system-wide display mode.
- **If your display uses Windows' "Automatically manage color for apps":** a display in that mode's wide-color state (common on Windows 11 24H2 and later) is also switched to full HDR while the game runs. Windows can only turn HDR fully off again, not back to wide color, so the display may show plain SDR after the game closes. It returns by itself when Windows next re-negotiates the display, or toggle HDR once in Settings.

## Details

- Not a registry value - HDR is a live per-display color pipeline negotiated with the monitor over EDID, so it's controlled through the same Connecting and Configuring Displays (CCD) API the Settings app uses (`DisplayConfigGetDeviceInfo`/`DisplayConfigSetDeviceInfo` with the advanced-color device-info types), not a static setting.
- On exit, each display's captured prior HDR state is restored individually - a monitor that was already HDR-on keeps it on, one that was off (including one that was in WCG mode - see the trade-off above) goes back to off.
