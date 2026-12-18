# Activity & History

TrayTrigger changes things for your games and puts them back afterwards: a Performance Profile, tools that start and close with a game, scripts. Activity & History is where it says what it did and what didn't go to plan. Open it from the bell at the bottom of the sidebar, above Exit TrayTrigger.

## The bell and what's new

- Anything TrayTrigger notes is new until you've read it, like mail in an inbox. A new row has a small dot at its left, and the right of the Recent card's header says how many are new ("3 new").
- The bell shows how many things are new. A game's rows from one play (Played, its display and sound) count as one. The number is red when one of them is a problem, or something under Needs attention is waiting; otherwise it's in the accent colour.
- Click a new row to read it: its dot goes and the count drops. **Mark All as Read**, beside Clear History at the end of the filter box's row, reads everything at once. Neither touches Needs attention; those items go when they're fixed.
- Opening the page doesn't read anything by itself.
- Rather not see a count? Set the dropdown beside Keep to **Bell shows problems only**: the bell then shows only a red dot while a problem needs you, and opening the page clears it for problems you've now seen. New rows still get their dot on the page.
- When the window is hidden, the tray icon's tooltip and a first row in the tray menu say how many things need attention. That row opens the page. These count problems only, so a normal game doesn't add one.

## Needs attention

What's wrong right now, each with a button to fix it. It's shown only when there's something there, and each item goes by itself once it's fixed, so there's nothing to dismiss.

- **A setting a Performance Profile couldn't put back**, such as the power plan or Windows' multimedia scheduler settings. Marked CRITICAL, because your PC was left changed. **Put Back** tries again; it may ask for administrator permission. Once everything is back, the item goes and the entry in Recent gets a green **FIXED** badge beside CRITICAL, with when it was put back.
- **A newer NVIDIA driver**, once you've pressed Check for Newer Driver on the System page and it found one. **Get Driver** opens NVIDIA's page; the NVIDIA app can install it too. The item stays until that driver or a newer one is installed, which TrayTrigger notices the next time it reads your hardware (at the next start, or on Refresh under Hardware Specs).

## Recent

Everything TrayTrigger noted in the last 90 days, newest first. Older entries go by themselves; the Keep dropdown beside the filter box makes that 15 days, 30 days or a year instead, and the line under Recent's title says which. Clear History, at the end of that row, empties the list after a confirmation; Needs Attention stays, since those are live problems, not history. Each row has a badge saying what kind it is: **CRITICAL** in solid red (your PC was left changed), **PROBLEM** in amber (something didn't do what you asked), **CHANGE** in blue and **ACTIVITY** in grey.

- **Critical**: a setting a Performance Profile couldn't put back after a game, when TrayTrigger closed, or after it closed unexpectedly; and a damaged record of what a profile changed, so TrayTrigger can't tell what to put back - the entry says what to check by hand.

- **Problems**: a game that didn't launch (its executable wasn't found, or the launch failed), a game that was started but never seen running, so no playtime was recorded, a script that failed or wasn't found, a display mode the display doesn't support, a monitor or sound output that isn't connected, or a display or sound change that couldn't be made or put back, a tool that didn't start with a game or couldn't be closed after it, a tool that couldn't be closed for a game or wasn't opened again after it, DLSS Override another app changed, a System tweak a Windows update changed back, an edited example script moved aside, a game that couldn't be resumed after it was suspended and is still frozen, DLSS Override that couldn't be put back when a game was removed, a settings, library or tools file that couldn't be read at startup.
- **Changes**: what TrayTrigger changed and put back, and every change to what it's told to change - a game's profile put back after you played, a game's profile, CPU Cores or DLSS Override changed (from Edit Game, the card's menu or several games at once), a game's hero banner, poster or icon chosen or put back to Automatic, a game's Steam App ID changed, Put Back All for DLSS Override, a tweak switched on or off in the Optimized or Aggressive profile, the profile new games get, System tweaks you applied or restored, settings put back after TrayTrigger closed unexpectedly, a game left suspended that was resumed, a game's display (mode, main display) or sound output set and put back (and put back at the next start if TrayTrigger stopped during the game), a game removed from the library or put back with Undo, a game's launch settings saved in Edit Game (its name, executable, launch arguments, working folder, run as administrator, launch directly, hidden, close launcher on exit, script settings, or a change to a Local game), a tool removed from Tools, and a change to a tool (from Edit Tool, its right-click menu or several tools at once: its name, category, icon, program, working folder, launch arguments, run as administrator, hide window, what it does when you launch a game and for which games, and its hotkey), with each old and new value in the entry's detail. A tool marked a favorite isn't recorded, as a game isn't.
- **Activity**: what happened in your library - games you played and for how long, games you added, tools you added, games the startup scan found, games no longer installed or installed again, playtime recorded when TrayTrigger closed during a game, an update installed, a newer NVIDIA driver found by Check for Newer Driver (once for each version).

Each game you play is one row, "Played Elden Ring · 2h 17m", and it moves to the top each time you play it. Open it and the row is the record of that launch, a line for each part, each only when it has something to say:

- **Played**: from when to when, through which launcher, and whether the launcher was closed after.
- **Profile**: which one and what it changed ("changed: Ultimate Performance power plan · HDR on · NVIDIA power management: Prefer maximum performance"). An Off profile says "nothing changed".
- **Skipped**: what the profile didn't apply, and why ("Resizable BAR, off in the BIOS · speakers already unmuted").
- **Put back**: "everything", or what couldn't be, beside the Critical row for it.
- **Game**: what was done to the game's own process: the CPU cores it was kept on, the power throttling exemption, HDR on or off for this game, the DLSS the game actually loaded, and an anti-cheat it found ("Easy Anti-Cheat detected", about 20 seconds after the game starts).
- **Scripts**: the pre-launch and post-exit scripts that ran, or were skipped, and why, and what a script said it did ("closed OneDrive and Discord"): any line it prints starting with TT: lands here.
- **Tools**: what the Tools page did, and didn't: "Discord closed, opened again after · MSI Afterburner already running, left as it was · OneDrive wasn't running, nothing to close". Until your last game has exited it reads "closes after your last game", and if a tool then wouldn't close or couldn't be opened again the line says so, beside the problem row for it. A tool you start yourself doesn't get a row; the history of a game's tools is the game.

The same thing happening again is one row too: a problem shows how many times (7 TIMES), and a setting you switched back and forth shows how often it changed ("changed 3 times"), and clicking a row shows each time, what it means, **Show in Log** for the technical detail, and **Copy Details** for a bug report, the whole launch record included. The tabs narrow the list to Problems, Changes or Activity, and the filter box finds a game, a tool or what happened: the rows with every word you type, in any order (**rdr2 hdr**).

Right-click a row for more:

- **Copy Details** and **Copy This Line**: the whole entry for a bug report, or just its one-line title to paste into a chat.
- **Show Only This Game**: puts the row's game or tool in the filter box, so the list shows only that.
- **Open this game**: opens the game's Game Details on its Settings tab, when it is still in your library. Game Details' Last Session card shows the newest of a game's Played rows, and its **See This Game in Activity** button comes back here with the game's name in the filter box.
- **Open the log**: opens debug.log in your editor. It opens the file, not the place the entry is in; the log is cleared and rolls over, so an old entry may have no lines left, and some lines only appear with Verbose logging on.
- **Remove This Entry**: after a confirmation, removes the row and every time it happened (a row that says 7 TIMES removes all seven). It isn't offered for a Critical row while its setting is still under Needs attention, because that is a PC left changed; once the setting is back, the row can go, even if an older entry in it was never marked FIXED. Only the entries the row shows go: with a search or tab narrowing the list, the times it hides stay. Removing can't be undone.

Games you add and changes to performance settings - Performance Profiles, CPU Cores, DLSS Override and System tweaks - are listed, quietly - new on the page and the bell, but no notification - because they decide what TrayTrigger changes on your PC. Other settings you change aren't listed: you're already looking at the result.

## Notifications

- Nothing interrupts a game. After the last game exits, one notification sums up anything that went wrong, such as "Elden Ring's post-exit script failed". Clicking it opens Activity & History.
- **Notify me when a scan finds new games**, in Settings > Launchers, adds a notification when the startup scan finds games. It's off by default and is the only notification setting.

## For bug reports

Copy Diagnostic Info and Save Report, in Settings > Diagnostics & Storage and on About, include the recent problems from this page.
