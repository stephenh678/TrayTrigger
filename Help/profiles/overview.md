# How Performance Profiles work

A Performance Profile is a set of system changes that apply only while a specific game is running. Assign one per game in Edit Game. When the game launches, the profile is applied; when the game exits, everything is put back exactly as it was.

## New games

A game you add, by Scan for Games, Add Game, Add Folder or a drop, starts on the profile picked in "New games start on" at the top of this page: Optimized unless you change it. Changing it doesn't touch games already in the library. Change one of those in Edit Game, or several at once by selecting them and using Performance Profile in the right-click menu. To see every game's profile at once, use the Library's Details List view: its Profile column shows Optimized or Aggressive as a coloured label and Off in plain text, and clicking the column header sorts by it.

## Optimized versus Aggressive

- Optimized applies the low-risk set: the full-clock power plan, the high-performance GPU preference, NVIDIA's Prefer maximum performance, and an exemption from Windows' power throttling. Enable HDR, Enable Auto HDR, Do Not Disturb, Unmute Speakers and the frame cap are available under Optimized but stay off until you turn them on.
- Aggressive applies everything in Optimized plus MMCSS scheduling changes, Above Normal process priority, a 0.5 ms timer resolution request, and NVIDIA Resizable BAR for the games NVIDIA hasn't decided on. The Defender exclusion is available under Aggressive but stays off until you turn it on.
- The switches on this page control which tweaks each tier includes. Changing one affects every game assigned to that tier.
- Edit Game lists, under its Performance Profile box, exactly what the chosen tier will change for that game: the tweaks switched on here, one per line, with the ones that ask for administrator permission marked.
- Separately from the tier, each game can be kept on the cores that suit it (Edit Game, CPU Cores). See the CPU Cores topic.

## How a profile card reads

- Each card opens with a tinted heading: the tier, what it is, and at the right how many of its tweaks are on.
- Each row has the same switch as a Performance Tweaks row: **On** means the tweak is part of its tier, **Off** that it isn't. Here the switch only edits the profile; nothing changes on your PC until a game on that tier starts. Tweaks that are on apply to every game assigned to the tier the next time one launches; a game already running keeps its current session.
- The tweaks under **Opt-in** have a real trade-off, such as Enable HDR, Enable Auto HDR, Do Not Disturb, Unmute Speakers, the frame cap, or the Defender exclusion. Each stays off until you switch it on yourself, even for games on that tier.
- "Asks for administrator permission", the quiet line under a description, marks a tweak that writes a machine-wide value, so Windows shows a User Account Control prompt the first time it is applied in a session. These tweaks are written together, so it is one prompt for all of them when the first game starts and one when the last game ends, however many are switched on. Resizable BAR is one of them: when it is switched on, TrayTrigger runs itself once with administrator rights to make that change and the registry changes together, so that prompt names TrayTrigger and shows an unknown publisher (TrayTrigger isn't code-signed). Defender Exclusion is the exception: it changes Windows Defender rather than a machine-wide value, so it asks separately, and once per game rather than once per session.
- In the library, a green PLAYING badge on a game card means a profile session is active for it. Suspend Game, Close Game and Force Close in the card's right-click menu act on that session, and Close Game and Force Close are beside Launch Game in its Game Details too.

## Order of events

- Before the game starts: the profile snapshots the current values, then applies every tweak that does not need the running process. The game therefore starts up already on the fast plan, with its GPU preference and any Defender exclusion in place.
- Your pre-launch script runs next, if you set one. If it is set to cancel the launch on failure and it fails, the profile is rolled back and the game is not started.
- The game starts. The power throttling exemption and Above Normal priority are applied to the game's process as soon as TrayTrigger has found it.
- The game exits. The profile restores the snapshot, then your post-exit script runs.

## Two games at once

Machine-wide tweaks such as the power plan are applied by the first game to launch and restored only when the last tracked game exits. Per-game tweaks such as GPU preference are applied and restored for each game independently.

## Steam and other launchers

- Steam games are tracked through Steam's own "running" flag, so the profile applies before the Steam launch and restores when Steam reports the game closed. TrayTrigger also looks for the game's own process under its Steam install folder once Steam reports it running, so Above Normal priority, the power throttling exemption, window focus, and Force Close work for Steam games too. The NVIDIA settings are set on the driver's Global profile rather than per exe, so they apply to Steam games as well. GPU preference, Auto HDR and the Defender exclusion are set for one program file before it starts, which a Steam link doesn't name, so the first launch skips them. TrayTrigger notes the program it finds and uses it from the next launch on, while it's still in the game's Steam install folder. If the first program it finds is a launcher that starts the game and closes, it looks again and follows the game.
- GOG, EA, Epic, Ubisoft, Xbox, Battle.net, Rockstar, Amazon and itch.io games launched through their client (or directly) are tracked by watching the game's install folder for its real process, because the exe the client registers is often only a short-lived launcher stub. Every tweak, priority included, applies to them.
- A bare launcher link, meaning a dropped .url or protocol shortcut with no platform ID behind it, has no exit signal at all, so profiles are not applied for it.
- Launching a game that is already running never re-applies the profile or re-runs scripts; TrayTrigger just brings its window forward.
- "Close the launcher after this game exits" (Edit Game > Launch) shuts the platform client down once the session ends. How a game is launched covers it, and how launchers are kept minimized.

## Now Playing, Close Game, and Force Close

- While a session is tracked the game shows a PLAYING badge, and the tray menu has a Now Playing section for it.
- Close Game asks the game to quit, as its own close button does. When it exits, the profile is restored and the post-exit script runs, just as after quitting it yourself. If the game asks whether to save first, answer it there; if it still hasn't closed after 20 seconds, TrayTrigger says so, and the tweaks are restored whenever it does exit. If the game hadn't started yet (a launcher stopped on an update dialog, say), there's nothing to close, so the session ends and the tweaks are restored straight away.
- Force Close kills the game's process, then ends the session. Anything unsaved in the game is lost.
- If the game never appears (Steam or the launcher never reports it running) the profile is rolled back automatically after three minutes.

> If TrayTrigger or Windows crashes mid-game, the snapshot is still on disk. The next time TrayTrigger starts it restores your pre-game settings automatically. On a normal Windows shutdown or sign-out, TrayTrigger restores the power plan, HDR, GPU preference and NVIDIA settings right away and leaves any tweak that would need an administrator prompt for the next start, where it asks "Put Back Now?" in its own dialog first. The same dialog appears when you close TrayTrigger after a tweak that asks for administrator permission couldn't be put back (a declined prompt, say); "Close Anyway" leaves it, and Activity & History keeps a reminder with Put Back; "Stay Open" (also Esc) cancels the close; "Put Back Now" puts it back and then closes, and if something still couldn't be put back, TrayTrigger says what and stays open. If you decline the Windows prompt when an Aggressive game starts, nothing was changed, so nothing is asked about at the end. Until you put it back, a game that has no such tweaks of its own never raises that prompt when it ends; the next Aggressive game puts it back along with its own.
