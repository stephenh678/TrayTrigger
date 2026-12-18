# Enable Auto HDR (profile)

Auto HDR is a Windows 11 feature for games made only for SDR, the standard range of brightness and colour: Windows converts their picture to HDR, so they show brighter highlights and richer colour on an HDR display. It works with DirectX 11 and 12 games.

## What it changes

For games that do not support HDR: turns on Windows 11's Auto HDR while a game runs, so it gets HDR-style brightness and colour on an HDR display, then puts that game's setting back. It needs HDR on: switch on Enable HDR as well, or leave Windows HDR on.

**What you'd notice:** brighter highlights and richer colour in a game without HDR, on an HDR display. Some games look worse, with a HUD that blows out or whites that clip.

## Per game

Edit Game > Performance has an **Auto HDR** choice for each game, below HDR, on a Windows 11 PC with an HDR-capable display:

- **Profile setting** follows the Optimized profile's Enable Auto HDR switch, like every other game on the profile. This is how every game starts out. With the switch off, TrayTrigger changes nothing: your own Windows settings for the game stand.
- **On for this game** turns Auto HDR on for that game when it launches, and back to what it was when it exits, whatever its profile - even Off, where HDR and Auto HDR are then the only things the session changes.
- **Off for this game** turns Auto HDR off for that game while it runs, even when the profile would turn it on. For a game whose HUD blows out or whose whites clip.

A change to a game's Auto HDR choice is recorded in Activity & History.

## What it needs

- Windows' HDR must be on. The game's own HDR choice or the profile's Enable HDR switch can turn it on for the session, or you can leave it on yourself.
- The global Auto HDR switch (Settings > System > Display > HDR, or the Auto HDR tweak on the System page) must be on. A game's own Auto HDR setting only applies while it is.
- Auto HDR covers DirectX 11 and 12 games. There is no official list of supported games.
- Windows keeps Auto HDR for one program file, set before it starts. For a Steam game, TrayTrigger starts it through Steam, which doesn't say which program in the game's folder is the game. So the first launch from TrayTrigger skips Auto HDR, and the launch details say so. TrayTrigger notes the game's program while it runs and uses it from the next launch on, as long as it's still in the folder Steam has the game installed in. A game you start from Steam itself isn't tracked.

## Trade-offs

- Not every game looks better. A HUD can blow out and whites can clip, which is why this is off by default and why each game can decide for itself.
- Windows restarts nothing, but a game that is already running keeps the setting it started with. The change takes effect the next time the game starts.
- A game that Windows has switched off Auto HDR for in Settings > System > Display > Graphics is still changed while it runs, and put back afterwards.
- Kept for the program file the game's Executable points at. For a game started by a `.bat` or `.cmd`, that is the script, so Auto HDR isn't switched on for the game it starts (see Games started by a script in How a game is launched).

## Details

- Writes the game's own entry under HKEY_CURRENT_USER\Software\Microsoft\DirectX\UserGpuPreferences. The AutoHDREnable number is odd for on and even for off (2097 and 2096 on current Windows 11). Only that number changes; the rest of the entry, including the GPU preference, is kept.
- The game's entry is saved before it is changed and restored when the game exits, and after a crash the next start restores it.
- See Enable HDR, and the Auto HDR System tweak, which switches Auto HDR for every game at once.
