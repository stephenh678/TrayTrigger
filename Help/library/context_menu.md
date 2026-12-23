# The game right-click menu

Right-clicking a game card opens its menu. Right-clicking one of two or more selected cards opens the batch menu instead - see Selecting several games at once.

## Layout

The menu is grouped, and the groups are the same in the single-game and batch menus so that what you learn in one applies to the other.

1. **Doing something now** - Play, Play Without Changes (starts the game once with none of TrayTrigger's settings for it; see How a game is launched), Game Details, Edit Game (the same page, opened on its Settings tab), Copy Settings From (another game's launch, performance, display, sound and script settings onto this one, with Undo; see Copying settings from another game), Reset to Defaults (puts the same settings back to how a new game starts, after asking, with Undo; see Copying settings from another game), Create Shortcut (a shortcut that plays the game through TrayTrigger), and, while the game is running, a Now Playing submenu that opens to the right with Suspend Game (or Resume Game), Close Game, Put Back Settings Now and Force Close Game. Put Back Settings Now leaves the game running and puts Windows back the way it was: the Performance Profile is restored, the post-exit script runs and tools set to close after the game close. The game's launcher stays open. The game is no longer tracked, so its playtime stops counting.
2. **Marking it** - Add to Favorites, Hide, Open File Location, and Locate Executable if the file is missing.
3. **Quick settings** - DLSS Override, then Performance Profile, CPU Cores, and Launch Options, each a cascading submenu.
4. **Editing it** - Rename, the Change submenu, Refresh Poster & Game Info, and Open the PCGamingWiki Page, which opens the game's page on the wiki (see PCGamingWiki in the game info help).
5. **Steam** - Open the Steam Store Page, Open in Steam, and Verify Game Files, for games with a Steam App ID.
6. **Remove from Library.**

## Quick settings

These write the same fields Edit Game writes. They exist so that flipping one does not cost a dialog.

- **Performance Profile** - Off, Optimized, or Aggressive. A game that is playing right now keeps its current session; the new tier applies from its next launch.
- **DLSS Override** - runs the game on your GeForce driver's DLSS files instead of its own. Ticked when it is on. Only on a PC with an NVIDIA driver; see NVIDIA DLSS Override.
- **CPU Cores** - All Cores, which is the Windows default, or the choices that fit this PC's CPU: Auto, performance cores on an Intel hybrid, the 3D V-Cache or frequency cores on a dual-CCD Ryzen X3D, one CCD on another multi-CCD Ryzen. The submenu is hidden on a CPU with nothing to choose. See CPU Cores.
- **Launch Options** - Run as Administrator, and Close Launcher After Game Exits. The second only appears for games that launch through a platform client, since a plain local executable has no launcher behind it.

A check mark shows the current value. In the batch menu it shows only when every selected game agrees; when they differ, nothing is checked.

## Change

Match, Category, Collections, Icon, Poster Artwork, and Steam App ID moved into one Change submenu. Rename stayed at the top level because it is used far more often than the rest.

Change > Steam App ID takes Steam's number for the game, as in its store page address; leave the box empty to unlink the game. Anything else is explained under the box, and the dialog stays open.

## Renaming a game

**Rename...** in a game's menu asks for a new title and shows the game by it everywhere in TrayTrigger. Only the name TrayTrigger shows changes: the game's files, its launcher and its settings in TrayTrigger stay as they were.

## The batch menu

The batch menu carries the same quick settings, applied to the whole selection. Favorite, Hide, Run as Administrator, and Close Launcher are all-or-nothing: a mixed selection turns every game on, and only a selection where all of them are already on turns them off. The label says which way the next click goes. Copy Settings From... and Reset to Defaults work on the whole selection too, with one Undo.
