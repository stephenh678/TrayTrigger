# How a game is launched

Edit Game's Launch tab has two cards: **How It Starts** (which client, if any, starts the game, and the file to run) and **Run Options** (from where, with what, and as whom: the working folder, arguments, administrator and the hotkey). This is what each field does and, just as important, when it is ignored.

Edit Game is the Settings tab of a game's Game Details window. It shows one tab at a time and opens on Identity & Library; the Launch tab holds these cards; Ctrl+Tab and Ctrl+Shift+Tab move between tabs, and nothing you type is lost when you switch.

Pressing Play (or the game's hotkey) on a game that is already running, starting or suspended does not launch it again: no scripts run, no profile is applied twice, and there is no "Launching" popup. The game's window comes forward (a suspended game resumes), and the status line says so.

## While the game runs

While a game TrayTrigger started is running, TrayTrigger keeps out of its way. It lets go of the posters, the Showcase banners and your theme's picture, so that memory is the game's. A few seconds later it also hands Windows back the rest of the memory it isn't using, and reads back what it needs when you return to it. It runs in Windows' efficiency mode, which on Windows 11 keeps it on the processor's efficient cores where it has them, at low clock speeds (its priority stays as it is). If you can still see any of its window, as on another screen than the game, its pictures stay. With another program in front it doesn't read your controller, and with its window out of sight it stops reading the live figures on Hardware Specs. Its own work, such as putting your settings back when the game ends, carries on. Bring one of TrayTrigger's windows to the front, or tab out of the game to it, and it runs as usual, with its pictures; each time it goes behind the game again it goes back to efficiency mode and lets go of the pictures again. When the last game ends, everything comes back, and Fullscreen mode waits for the pictures (a second at most) before it returns. There is nothing to switch on or off. A game started outside TrayTrigger isn't tracked, so nothing changes for it.

## Play Without Changes

Play Without Changes starts a game once with none of TrayTrigger's settings for it, so you can tell whether a crash, stutter or odd behavior is down to TrayTrigger or to the game. It is in the game's right-click menu, under the arrow beside Play in its Game Details, and in the tray menu: hold Shift and click the game. (In the library, Shift+click selects a range of cards, so there it is a menu item.)

- **Not applied:** the Performance Profile (power plan, HDR, Auto HDR, the profile's process settings), CPU Cores, the game's display mode, sound output and microphone, keeping the mouse on one screen, dimming other screens, the pre-launch and post-exit scripts, and tools that start or close with games.
- **Still the same:** the game starts through its launcher as always, with its arguments and Run as Administrator, and its playtime and last played are recorded. Close the launcher after this game exits still applies if it is ticked. DLSS Override is a driver setting rather than something done for a launch, so it stays as you have it; turn it off for the game to rule it out.
- **On the record:** the game's Played row in Activity & History says "played without changes", and shows no profile changes.
- **Once only.** The next ordinary Play applies everything again.


## Repairing a game

When a game won't start or keeps crashing, its launcher has the tools to fix it. The ... menu of its Game Details takes you there:

- **Open in <launcher> (Verify, Repair, Uninstall)** - opens the place where the launcher keeps its own Verify, Repair and Uninstall. Steam and GOG Galaxy open on the game's own page; Battle.net comes to the front; the EA app, the Epic Games Launcher, Ubisoft Connect, the Rockstar Games Launcher and Amazon Games open as they are, and you pick the game there. It is shown only when the launcher is installed. Xbox / PC Game Pass games are repaired in the Xbox app, from the game's Manage page.
- **Verify Game Files** - Steam games only: Steam checks the game's files and downloads any that are missing or damaged.
- **Open File Location** - the game's program in File Explorer.

TrayTrigger never uninstalls a game itself; the launcher asks first, in its own window.

## Play from a shortcut or the command line

`TrayTrigger.exe --play "Game"` plays a game from outside the window, so a shortcut, a Stream Deck button, a scheduled task, or a streaming host's command can start a game through TrayTrigger and give it its profile and put-back.

- **Create Shortcut** in a game's right-click menu makes a `.lnk` (on the desktop unless you choose another folder) that runs `TrayTrigger.exe --play <the game's id>`. Pin it, copy it, or put it on a Stream Deck. (A shortcut added to Steam as a non-Steam game starts the game, but Steam only sees the shortcut's brief run, so its overlay and playtime don't follow the game.) It uses the game's id, so renaming the game does not break it. It points at the TrayTrigger you made it from: make it again if you move or reinstall TrayTrigger in another folder.
- **By hand** the game can be named by its id or its title. Case does not matter, and part of a title works when only one game matches; when two match, nothing starts and a tray notification says so. Add `--no-changes` for Play Without Changes.
- **If TrayTrigger is running,** the request goes to it and its window is left alone. **If it is not,** it starts quietly in the tray and plays the game. A game that is already running is handled as pressing Play would be: its window comes forward. A name that matches no game says so in a tray notification.
- **Who can ask:** only the same Windows user, on this PC, through a local pipe. A request can only play a game already in your library; nothing in it is run.

## Which route a game takes

TrayTrigger decides how to start a game from what the entry is, not from the path alone:

- **Steam, GOG, EA, Epic, Ubisoft Connect, Xbox / PC Game Pass, Battle.net, Rockstar Games Launcher, Amazon Games** - imported by Scan for Games, or linked to a platform record when you dropped its exe. These start through their own client (or, for Game Pass, through Windows), so the client can sign you in, sync saves, and run its overlay. The executable path is kept for the icon and "Open File Location", but the client is what runs the game. For an Epic game that starts through another launcher (Red Dead Redemption 2 starts PlayRDR2.exe, which hands over to the Rockstar Games Launcher), the path is the game's own program as Epic names it (RDR2.exe). TrayTrigger follows the hand-over program until the game's own program starts, then follows the game, so the session ends when you quit. Launch this executable directly runs that program without either launcher, which such a game may not allow.
- **itch.io** - imported by Scan for Games, or by dropping its exe. Runs its executable directly, the way the itch app does, since itch.io games don't need the app to sign them in; the itch app doesn't need to be open. It is started in, and watched from, the executable's own folder.
- **Local** - anything else: an exe, a `.lnk` shortcut, or a `.url` file. Runs directly.
- **Launcher links** - a `.url` whose target is a launcher scheme such as `steam://` or `com.epicgames.launcher://` is opened as a link. Only the schemes TrayTrigger knows are allowed; anything else is refused rather than handed to Windows. A bare link has no exit signal, so it supports a pre-launch script only.

## Launcher options

Shown at the top of the card for a platform game; a Local game has none.

- **Imported from / Linked to** - which platform record the entry is tied to and the id the launcher knows it by. Convert to Local Game drops the link and turns the entry into a plain exe launch (not offered for Xbox / Game Pass, whose exe can't run outside its package). Until you save (closing Game Details and choosing Save), Undo beside it puts the link back. Once saved, the game stays Local: a scan sees its executable is already in your library and does not offer the platform's record again.
- **Launch this executable directly** - for GOG, EA, Epic, Ubisoft, Rockstar, Amazon Games and Steam entries: bypass the client and run the executable below, with the arguments and Run as Administrator from the fields below applied. You lose whatever the client provides (sign-in, cloud saves, overlay). Not offered for Xbox (a GDK exe can't run outside its package) or Battle.net (the game needs the sign-in token only the client passes), nor for itch.io, which always runs the executable.
- **Close the launcher after this game exits** - when the session ends, the client (Steam, GOG Galaxy, EA app, Epic, Ubisoft Connect, the Xbox app, Battle.net, the Rockstar Games Launcher, or the Amazon Games app) is closed, so it doesn't stay resident with its overlay and background processes. Steam is asked to shut down, and finishes syncing first. The others are closed 10 seconds after the game exits, so they can finish uploading its cloud save, and are left open if a game from the same launcher is running by then, or if TrayTrigger closes during those seconds. For Steam, TrayTrigger also starts the client minimized to the tray when it has to open it, so only the game shows. "Keep game launchers minimized when launching a game" in Settings > Launching > Launching Games does this for every game. Not offered for itch.io games, which start without the itch app.
- **Launch through the Steam client** - offered for a Local game that has a Steam App ID. Ticking it makes the entry a Steam game, launched with `steam://rungameid/`, and the options above take over. Leave it off for a standalone game that merely shares a Steam listing. It is also offered right after Convert to Local Game, and ticking it there is kept when you save.

## Keeping the launcher minimized

"Keep game launchers minimized when launching a game" (Settings > Launching > Launching Games, on by default) asks each launcher that supports it to start quietly, so only the game opens.

- Steam: when Steam isn't running, it starts minimized to the tray and launches the game in the same step. An open Steam is left as it is.
- Epic Games Launcher: the launch asks Epic for a silent start.
- GOG Galaxy: when Galaxy isn't running, it's started in the background with the game. When Galaxy is already open, the game's own exe is started instead.
- The EA app, Ubisoft Connect, the Rockstar Games Launcher and the Amazon Games app have no way to start quietly, so TrayTrigger minimizes their windows as they appear while the game starts, until the game is running or 60 seconds have passed. It only does this when TrayTrigger had to open the launcher: one you already had open is left alone, and so is a launch with Play Without Changes. The windows are minimized, never hidden or closed, and one you bring back stays. A sign-in or update window is minimized too, so if a game seems not to start, look for the launcher in the taskbar, or turn the setting off. The launch is noted on the game's Played row in Activity & History.
- Xbox games start through Windows without opening the Xbox app. Battle.net is left alone, because it has to sign in before the game can start. It has its own setting for this: "When I launch a game" in Battle.net's settings.

## Executable / Shortcut Target

The file or link to run for a Local game, and the file the icon comes from for every game. For a platform game, editing it changes nothing about the launch unless you also turn on "launch this executable directly" (above). If the file goes missing the card shows a MISSING badge and the right-click menu offers Locate Executable.

## Working Directory

Two jobs:

1. The folder the game is started in, for a direct launch. Blank means the executable's own folder, which is right for almost every game.
2. **The folder TrayTrigger watches** to know the game is running. Client launches (GOG, EA, Epic, Ubisoft, Battle.net, Rockstar, Amazon Games), prelauncher stubs and scripts hand off to a process TrayTrigger never started, so it finds the game by looking for a process running from inside this folder. Close Game and Force Close use the same folder to know what to close or kill when TrayTrigger holds no handle to the game itself; a folder where Windows' own programs run (the Windows folder, a drive root, the top of Program Files) is never used. If a game "never appears" after launching and its profile rolls back after three minutes, this folder is usually the wrong one.

A game that closes within 15 seconds of starting may be such a stub, so TrayTrigger looks in this folder for up to 30 seconds for the program it handed over to. Until one appears, the game doesn't show as PLAYING and its playtime stands still; its Performance Profile stays on in the meantime, so the real game starts with it. If nothing appears, the profile is put back. Press Play during that time and the game starts again.

Some games are installed with Easy Anti-Cheat's own starter, `start_protected_game.exe`, as the program to run. It starts the game and usually closes once the game's window is up, so TrayTrigger never takes it for the game: it follows the program the starter starts, and the profile, HDR and tools stay on until you quit the game.

Steam games are tracked through Steam's own running flag instead, and Battle.net games through the folder Battle.net currently records for them, so a game moved with Battle.net's "Move install" is still found.

## Launch Arguments

Passed exactly as typed. Where they go depends on the route:

- **Direct launches** (itch.io games included) - appended to the command line.
- **Steam** - sent through Steam's launch URL, the same as Steam's own Launch Options.
- **Xbox / PC Game Pass** - passed to the app on activation. Most GDK titles ignore them.
- **GOG Galaxy, EA, Epic, Ubisoft Connect, Rockstar Games Launcher, Amazon Games** - the client's launch command can't carry them. Set them in the client, or turn on "launch this executable directly".
- **Battle.net** - can't carry them either, and there is no direct option. Set them in Battle.net's game settings.

## Run as Administrator

Starts a direct launch through UAC, so you get the prompt each time. It sits with the arguments because it has the same reach: it applies only when TrayTrigger starts the exe itself, and has no effect on a launch that goes through a client, since the client is what starts the game. Turn on "launch this executable directly" (above) for a platform game that needs elevation. If a `.bat` or `.cmd` asks for administrator rights itself, see Games started by a script, below.

## Games started by a script (.bat or .cmd)

Some games are started by a `.bat` or `.cmd` file that sets things up and then runs the real game. Point Executable / Shortcut Target at the script and TrayTrigger follows the game it starts.

- **The game is found by its folder.** TrayTrigger looks for a program running from inside the Working Directory (blank means the script's own folder) and, once it sees one, gives that program its Above Normal priority, power throttling exemption, CPU cores and the DLSS check. The profile ends when the script ends, which for a script that waits for the game (`start /wait`) is when the game does.
- **A script that starts the game and then exits** is also handled: TrayTrigger carries on with the game it started, as it does for other launchers.
- **A script that asks for administrator rights itself** (it starts a second copy of itself through UAC) works without a setting, but the game then runs as administrator and TrayTrigger, which doesn't, cannot change its priority or power throttling. The game's Played row in Activity & History says so. Ticking Run as Administrator for the game makes TrayTrigger start the script with those rights, so the script doesn't ask again and you get one UAC prompt, not two; the game still runs as administrator, so priority and power throttling still can't be changed.
- **A game running as administrator keeps its profile for the whole session.** TrayTrigger can see such a game but can't be told when it exits, so it checks every couple of seconds whether the game is still running, and puts everything back after you quit.
- **Windows graphics settings follow the file you pointed at.** GPU Preference and Auto HDR are kept for the script, not for the game it starts, so they don't reach the game.

## Global Launch Hotkey

Click the box and press the keys. The combination is recorded from what you press, not typed, so it is always spelled the same way and always registers.

- Ctrl, Alt or Shift plus a key, or a function key (F1-F24) on its own. Win+ anything is reserved by Windows.
- A combination another game or tool, one of TrayTrigger's own hotkeys, or another program already uses is refused with the reason.
- Shortcuts Windows needs for itself (Alt+F4, Alt+Tab, Ctrl+Esc and the like) are refused.
- A single modifier plus a letter or digit - Ctrl+S - is warned about, because a global hotkey takes that shortcut away from every app while TrayTrigger runs. Press it again to use it anyway; Ctrl+Alt+S or Ctrl+Shift+S is the usual choice.
- Escape keeps the old value; Backspace, Delete or the × clears it.

Hotkeys stay active while the window is hidden, and a hidden game's hotkey still works.

Settings > Controls > Game and Tool Hotkeys lists every game and tool that has a hotkey, in one place. Choose Edit beside one to open its editor at the hotkey, outlined. One Windows could not give to it, because something else holds the key, is marked "Not active: already in use". Tool hotkeys are left out of the list while Enable Tools is off.
