# How the Game Scanner works

"Scan for Games" looks for installed games it doesn't already know about - from every launcher integration you've enabled, plus any extra Scan Locations you've added - and prompts you to pick which ones to add. It also checks the games you already have, and marks the ones that are no longer installed.

## Launcher Integrations

Each launcher's switch under Settings > Launchers > Launcher Integrations controls whether a scan looks for that platform's games. Games are found from the launcher's own records (Steam's manifests, GOG/Ubisoft's registry entries, EA's install manifests, Epic's install records from both the classic Epic Games Launcher and the new one, Windows' Gaming Services records for Xbox / PC Game Pass, Blizzard's install records for Battle.net, Rockstar's install records for the Rockstar Games Launcher, the Amazon Games app's install records, the record the itch app keeps in each game's folder), so no folder setup is needed.

Battle.net games launch through Battle.net, which signs the game in; if Battle.net is closed, TrayTrigger starts it first. If a game's launch code can't be read (just after Battle.net's cache was cleared, say), TrayTrigger opens Battle.net's Play tab and tells you to click Play; performance profiles and scripts still apply.

Rockstar Games Launcher games launch through the Rockstar Games Launcher, which signs you in and syncs cloud saves; without the launcher, the game's own program runs. A Rockstar game bought on Epic or Steam (Red Dead Redemption 2 from the Epic store, say) is found by the Epic or Steam integration instead, so it isn't listed twice.

Amazon games launch through the Amazon Games app, the same way its own shortcuts start them; without the app, the game's own program runs, with the arguments Amazon starts it with. Only installed games are found: games you own on Amazon but haven't installed aren't listed.

itch.io games start from their own program, the way the itch app itself starts them, so the itch app doesn't need to be open and there is no option to go through it. Games in the itch app's default folder are found; a game in an install location you added in the itch app may not be, so drop its exe on the Library and it is added as an itch.io game. Games you own but haven't installed, and downloads the itch app never unpacked, aren't listed.

- **Steam** is the one platform with several possible library folders. They're detected automatically and listed under the Steam toggle; untick one to skip that library on the next scan, or click "Refresh" to re-detect them (e.g. after adding a library to a new drive in Steam).
- **EA** games are found in EA's default install folders, and in any other folder or drive you installed them to, as long as they are in Windows' list of installed apps (Settings > Apps). A game whose folder was moved by hand isn't found: move it in the EA app instead, or drop its exe on the Library. An EA game bought on Epic or Steam is found by the Epic or Steam integration instead, so it isn't listed twice.

Turning an integration off only stops new games from that platform being detected. Games already in your library stay put and keep launching through their launcher - so when you turn a toggle off, TrayTrigger asks whether you'd also like to remove that platform's games from the library. Either way, installed game files are never deleted.

A game installed from two stores is two cards, one for each copy. Scan for Games offers a Steam install even when another copy of the game is already in your library (from GOG, itch.io, or one you added yourself), with "Also in your library from ..." under it, so you can add it or press Ignore.

Dropping a game folder or exe onto the Library, or using "Add Folder", also recognizes launcher-owned installs regardless of these toggles: a folder inside a Steam or GOG install is imported as that platform's game, not as a plain local exe. An Amazon Games desktop or Start menu shortcut is recognized too, and adds the game it starts, and so is an exe from an itch.io game's folder, wherever the itch app installed it.

How each launcher is started, and how to keep it out of the way, is under How a game is launched.

## Xbox and PC Game Pass games

Games installed from the Xbox app or PC Game Pass are found from Windows' Gaming Services records when the Xbox / PC Game Pass integration is on. They start through Windows without opening the Xbox app. Their exe can't run outside its package, so Convert to Local Game isn't offered for them. Only current (GDK) titles are found, not older Microsoft Store games that never moved to that format.

## Scan Locations

- Add any folder yourself with "Add a Scan Location..." - a folder like "D:\Games" that holds many game subfolders. Every scan location is treated as a library root: each of its immediate subfolders is checked for its own game, not just the folder itself. A subfolder that only holds a library folder of its own, such as "D:\Games\SomeStore\Games", is looked inside, so each game there is found separately.
- Uncheck a location to skip it on the next scan without removing it, or click Remove to drop it entirely. A toast at the bottom offers Undo for ten seconds (the time stops while the pointer is over the toast or it has keyboard focus).

## Running a scan

- Click "Scan for Games" (on the Library page, in the menu beside Add Game; or in Settings > Launchers) for a single-click scan: it runs immediately, with no extra prompts.
- If it finds one or more new games, the New Games Found picker opens so you can choose which to add - even a single result goes through that picker, since a scan can just as easily turn up several at once.
- If nothing new turns up, or no integrations or scan locations are configured, you just get a status message - no dialog.
- Turn on "Automatically scan on startup" to run this quietly every time TrayTrigger opens. It stays quiet unless it finds something new.

## Games that are no longer installed

A game you uninstall stays in your library, so its playtime, hotkey, scripts and performance profile are all still there when you put it back. It's greyed out and tagged instead:

- **NOT INSTALLED** - a launcher game (Steam, GOG, EA, Epic, Ubisoft, Xbox, Battle.net, Rockstar, Amazon Games, itch.io) that its own launcher no longer has. Reinstall it there and the tag goes on the next scan.
- **MISSING** - a game you added yourself, by drop or by folder scan, whose file isn't where TrayTrigger left it. It may only have moved, so right-click it and choose "Locate Executable..." to point it at the new place.

The check runs at startup and on every scan. Play still works on a tagged game: for a Steam game it offers to open it in Steam, where you can reinstall it, and for the rest it says which launcher to reinstall from. To find them all at once, open the filter beside the filter box and tick "Not installed" or "Executable missing" - from there you can select the ones you won't reinstall and remove them together.

A game is only tagged when its launcher was read in full and doesn't list it. If a launcher isn't installed, or a game sits on a drive that isn't plugged in, nothing is tagged - an external drive that's asleep is not an uninstall.

## When a game comes back

Put a game back - reinstall it, or plug the drive in again - and the tag clears on the next scan, or the next time TrayTrigger starts. TrayTrigger doesn't watch for drives being plugged in, so until one of those happens the card still looks tagged.

You don't have to wait for either. Pressing Play on a tagged game asks its launcher (or looks for the file) once more before it refuses, so a game that is back starts, and the tag clears as it does.

## Ignoring a false positive

Folder scanning uses heuristics, so it can occasionally offer something that isn't really a game (a bundled tool, an installer, a benchmark). Click "Ignore" next to a candidate in the New Games Found picker to permanently exclude that exact file from every future scan. Ignored items are listed under "Ignored Games" here, where you can remove one to let it be detected again (Undo on the toast puts it back).

> Steam, GOG, EA, Epic, Ubisoft, Xbox, Battle.net, Rockstar, Amazon and itch.io games can be ignored too, by their own platform ID rather than file path - useful for something registered as a "game" that isn't really one (a soundtrack, an SDK, a demo).

## Ignoring a whole folder

A scan location often holds folders that aren't games: Utilities, Mods, an emulator's bios folder, a benchmark. Ignoring their exes one at a time means one entry per file, redone whenever a tool renames itself. "Ignore a Folder..." under Ignored Games keeps the scanner out of that folder and everything under it, whatever it contains later. It applies to Scan for Games, Add Folder, and a folder dropped on the window. A scan location itself can't be ignored; untick or remove it instead.

## Add Folder vs. Scan Locations

The Library page's "Add Folder" (in the menu beside Add Game) is a separate, one-off way to add games from a folder you don't want to track permanently. If it turns out to hold multiple games, you'll be offered a checkbox to also remember that folder as a Scan Location - so future scans pick up new installs there too, without a separate trip to Settings.
