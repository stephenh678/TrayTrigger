# Filtering the library

The filter button sits beside the sort box in the library toolbar, under the standard filter icon. It narrows what the list shows without changing anything about your games. The Tools page has the same flyout with the options that are true of a tool; see Filtering tools.

## How it relates to the tabs and the filter box

- The category tabs and the collections beside them are the primary cut. The filter works inside whichever tab and collection are selected. See Collections.
- The filter box keeps the games with every word you type somewhere in their title, categories or path, so **witcher rpg** finds The Witcher in RPG, as Search everything does, reading accents, punctuation, roman numerals, initials (**rdr2**) and a typo the same way. It also reads what Game Details shows from a game's store listing: its player tags, genres, features, developer, publisher and age rating, so **co-op horror**, **souls-like**, **fromsoftware** or **mature** work too. Type a rating's name (Everyone, Teen, Mature), not its letter. Only a game matched to Steam (or RAWG) has a listing, so a game without one matches on its title, categories and path only. Your own note and journal on a game (Game Details › Notes) are read too, so **reshade** keeps the games whose note or journal mentions it.
- All three apply together. On the RPG tab, with "steam" typed and the Steam filter on, you see RPG games from Steam whose title, category, or path contains "steam".

## What you can filter on

The flyout is in groups, each under a small blue heading. The options under a heading are what you press. How ticks in a group combine is under "How the ticks combine" below.

**Launcher** - Steam, Epic Games, GOG, EA, Ubisoft Connect, Xbox, Battle.net, Rockstar, Amazon Games, itch.io, and "Not from a launcher" for anything you added by hand. Only launchers you have games from are listed, so there is never a tick box that can only return nothing.

**Last played**
- Never played - what is still in the backlog.
- Played in last 30 days.
- Not played in over 6 months - a game you did play once and have left alone since. Tick it with Never played for the whole stale backlog.

**Performance Profile** - Off, Optimized, or Aggressive. Useful for finding the games you have not set a tier on yet.

**TrayTrigger settings** - what TrayTrigger has been told to do for a game.
- Favorite - the same set as the Favorites tab, available here so you can combine it with the others.
- Has a hotkey, Has launch scripts, Runs as administrator, Has notes (your own note or a journal entry on the game, in Game Details › Notes).
- DLSS Override on, CPU Cores set, HDR set for this game. DLSS Override is listed on a PC with an NVIDIA driver, CPU Cores where Windows offers a choice, and HDR where a display can do HDR - or when a game already has the setting, so it can still be found.

**Age rating** - Everyone, Everyone 10+, Teen, Mature 17+, Adults Only 18+, from the game's store listing, as Game Details shows it, and **No rating known** for games with none (not matched to Steam or RAWG, or never rated), so they are never hidden without you choosing it. Only ratings your games have are listed.

**Features** - Co-op, Multiplayer, Single-player, Controller support, HDR, Steam Cloud and Achievements, from the store listing. Only features your games have are listed. Like TrayTrigger settings, each has an opposite ("Not co-op"), and ticking two shows only games with both.

**Needs attention** - what is unfinished or broken.
- Executable missing - games you added yourself whose file has moved, after a drive letter change or a reinstall.
- Not installed - launcher games their launcher no longer has.
- No poster, Not matched to Steam or RAWG - what a scan left for you to fix. Games with no category already have their own tab, so there is no filter for them.

## The opposite of a setting

The options in TrayTrigger settings and Features are yes/no facts, so each has an opposite. Press one once to tick it (a blue check appears), press it again and its label turns amber and changes its wording to the opposite (the check stays blue) - "DLSS Override on" becomes "DLSS Override off", "Has a hotkey" becomes "No hotkey", "Has launch scripts" becomes "No launch scripts" - and press a third time to clear it. The opposite leaves out the games that match the original: it finds the games without it.

The other groups have no opposite. They are choices between values, so ticking the other values says the same thing.

## How the ticks combine

- Within Launcher, Last played, Performance Profile, Age rating and Needs attention, ticking two shows games that match either; Teen and Everyone together shows games rated either. A game is only from one launcher, so Steam and Epic ticked together shows games from both. Within TrayTrigger settings and Features, ticking two shows only games that match both, so Has a hotkey and Has launch scripts shows games with a hotkey and scripts, and Co-op and Controller support shows games with both.
- Across groups they are "and". Steam plus Never played shows Steam games you have not played.
- An opposite in TrayTrigger settings leaves out the games that match the original, so "Has launch scripts" with "No hotkey" shows games with scripts and no hotkey.
- A group with nothing ticked places no restriction. Ticking every box in Launcher, Last played, Performance Profile, Age rating or Needs attention is the same as ticking none.

## Saved filters

The Saved section at the top of the flyout keeps combinations you use again.

- **Save Current...** names the ticks on screen and saves them. Only the ticks are saved: the category tab and the filter box are not, so a saved filter works on any tab. Saving with the name box empty says so under the box and keeps the dialog open. Saving under a name you already used asks first, showing what is saved and what you are about to save, and then replaces it.
- Pressing a saved filter puts exactly its ticks, opposites included, on screen, replacing the ones there. It shows a check while the ticks on screen match it. Change a tick and it reads "edited"; **Save Current...** under the same name saves the change.
- The x beside a saved filter deletes it, after asking. Your games are not affected.
- A saved launcher that has left your library is skipped when you apply the filter.
- Saved filters are part of Backup & Restore.

## Clearing, and what the filter did

- **Clear**, at the top, resets every group. **Clear** beside a group's heading resets just that group, and shows only while something in it is on.
- Under the count at the top, the flyout says what the ticks did: "Showing 31 of 112" is 31 games out of the 112 the current tab and search would show. With nothing ticked it just says how many games are in view.

## The count badge

Filters stay set between sessions, the same as the category tab and the sort order. Unlike those two, the filter is invisible once the flyout closes, so the button carries a badge showing how many filters are on. It disappears when none are. If a filter hides everything the tab and search would show, the library says so and offers a Clear Filters button rather than showing the empty-library message. When the search box alone finds nothing, it says "No games match", since clearing the filters wouldn't bring anything back.

Clear in the flyout, or Clear Filters in that message, removes every tick at once. Clear leaves the flyout open, so you can pick a different filter straight away.

## Sorting

Pick an order in the sort box: Name, Category, Launcher, Favorites First, Favorites First (Recent), Last Played, Playtime, Size on Disk or Performance Profile. Each starts the way it reads most usefully: Name, Category and Launcher A to Z, Last Played newest first, Playtime and Size on Disk biggest first, Performance Profile with Aggressive first, then Optimized, with the games whose profile is Off last. The arrow button beside the sort box shows which way the order runs (up for A to Z, oldest or smallest first) and turns it round. Favorites stay at the top of the Favorites First sorts either way. Picking a different sort starts it its own way again. In the Details List view, click a column header to sort by that column, and click it again to reverse it, as in File Explorer; the sorted column shows an arrow. Games with nothing to sort by - never played, not counted yet, or with the profile Off - stay at the end whichever way the list runs. The sort is the same in Desktop mode and Fullscreen mode: change it in one and the other follows.

The Details List view's Launcher column shows which launcher each game is from, and its Profile column shows each game's performance profile: Optimized and Aggressive as colored labels, Off in plain text. When the window is too narrow for every column, the Launcher and Profile columns are left out so the game titles keep their room, and the launcher moves beside the title; widen the window to bring them back.

To change a column's width, drag the line at the right edge of its header, as in File Explorer: Game Title, Launcher, Category, Profile, Playtime, Last Played and Size can each be made wider or narrower, and the line follows the mouse. Until you first resize, Game Title fills the row; after that each column keeps its width and any room left over sits before the Play buttons. Making a column wider uses that room first, with the columns after it moving along; when there is none left, the columns after it get narrower, down to their smallest, and never the ones before it. A column too narrow for its text shortens it with "...". In a window too narrow for every column, Game Title gets narrower first, so the Play buttons stay in view. Your widths are kept for next time. Double-click a column's line to size it to fit: wide enough for its header and every game listed, in your text size. Right-click the header row for the same as File Explorer's: Size Column to Fit (the column under the mouse), Size All Columns to Fit, and Reset Column Widths, which puts every column back to its usual width (Game Title filling the row again). Playtime and Size are numbers, so they line up on the right, as in File Explorer.

## Sorting by size

**Size on Disk** in the sort box puts the games that take the most room first (the arrow turns it to smallest first), the same Size on disk Game Details shows. The Details List view shows each game's size in its Size column, in any sort. Each game's folder is counted once, in the background, starting half a minute after TrayTrigger starts: one game at a time, at Windows' lowest priority so it gives way to everything else, and never while a game is running. A game is counted again after you play it, and once a week, so an update shows up, and when its folder changes. Games you keep together in a folder inside a scan location, such as `C:\Games\RPGs`, are each counted on their own once two of them are in your library. Until its first count, and for a game with no folder on this PC, a game sorts last. Counting reads only the list of files and their sizes, never the files themselves, and nothing is sent anywhere.

## Details

- Filtering never changes your games - it only changes what is drawn. Selecting games and then changing the filter clears the selection, so an action can never reach a game you can no longer see.
- If you tick a launcher and later remove every game from it, the tick is dropped rather than left as a filter with no box on screen to untick.
- Reset to Defaults in Settings > Diagnostics & Storage leaves your filters alone, the same as it leaves the selected tab and sort order alone.
