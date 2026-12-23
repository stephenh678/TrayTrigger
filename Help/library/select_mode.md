# Selecting several games at once

You can act on several games in one step: add or remove favorites, hide or unhide, change category, copy another game's settings onto them, or remove them from the library. Selection works the way it does in File Explorer and is the same on the Tools page, with its own actions (see How Tools work). The Scan for Games and Add Folder dialogs already have their own checkboxes for choosing what to import.

## Selecting

- Ctrl+click a game card to add it to the selection, or to take it back out.
- Shift+click selects every card between the last one you clicked and this one.
- Ctrl+A anywhere in the library (outside the filter box) selects every visible game.
- Selected cards get a blue border, and a selection bar appears over the bottom of the library with the count and the common actions. This works the same in every view: posters, extra-large posters, compact icons, the details list, and Showcase.
- In Showcase, Ctrl+click and Shift+click work on the strip, and the banner stays on its game. While games are selected, only they are outlined. Fullscreen mode's Showcase works the same with a mouse and keyboard.

## Acting on the selection

- The selection bar has Add to (or Remove from) Favorites, Change Category, Change Collections, and Hide (or Unhide) as buttons, More for everything else, and Clear to drop the selection. Tab reaches it like any other button. More opens the same menu as a right-click.
- Right-click any selected card. When two or more are selected, the menu shows only the actions that work on a group: Add to or Remove from Favorites, Hide or Unhide, Change Category, Change Collections, DLSS Override, Performance Profile, CPU Cores, Launch Options, Copy Settings From..., Reset to Defaults, Refresh Poster & Game Info, and Remove from Library. Play is hidden on the cards while a selection exists, because playing is a single-game action.
- Add to Favorites turns into Remove from Favorites when every selected game is already a favorite. Hide turns into Unhide the same way, for example on the Hidden tab. Run as Administrator and Close Launcher After Game Exits work the same way: a mixed selection turns every game on, and only a selection where all of them are already on turns them off. The label always says which way the next click goes.
- Change Collections... works like Change Category: pick or type a name and press Add. Each collection the games are in is a chip, marked "some games" when only some of them are; chips you leave alone change nothing, and the x removes one. See Collections.
- Change Category prompts once and applies the category to all selected games, as their first category; extra categories added one game at a time stay, and clearing it moves a game's next category up, as in its own Change Category. The chip shows the category only when they already share one. With one game selected, it opens that game's own Change Category, with all its categories.
- DLSS Override switches it on for every selected game, one game at a time, with the status bar saying which game it's on. It's ticked only when every selected game already has it, and then a click switches it off for all of them. Games that ship no DLSS, and games that aren't installed, are skipped and named when it's done. It's hidden on a PC with no NVIDIA driver.
- Performance Profile sets Off, Optimized, or Aggressive on every selected game, the same as choosing the tier in Edit Game. The check mark shows the current tier only when all selected games share it. A game that is playing right now keeps its current session; the new tier applies from its next launch.
- CPU Cores sets the same choice on every selected game, from the options that fit this PC's CPU. It is hidden on a CPU with nothing to choose.
- Launch Options covers Run as Administrator and Close Launcher After Game Exits for the whole selection. Both are also on the single-game menu, in a submenu with the same name.
- Copy Settings From... sets every selected game up the way one game is, from one box and with one Undo. See Copying settings from another game.
- Reset to Defaults puts every selected game's settings back to how a new game starts. It asks once for all of them, and one Undo puts them back.
- Refresh Poster & Game Info re-fetches each selected game from the Steam store one after another, with progress in the status bar. Games without a Steam App ID are searched by name, as the single-game refresh does.
- Remove asks for one confirmation for the whole selection. It is undoable for ten seconds from the toast at the bottom, the same as removing a single game (the time stops while the pointer is over the toast or it has keyboard focus), and never touches installed files. Pressing the Delete key with games selected does the same thing.
- Right-clicking a card that is not selected drops the selection and opens the usual single-game menu for that card. With only one card selected the usual menu opens too.

## Clearing

- Click anywhere that is not a card (empty library space, the toolbar, the sidebar), press Escape, or plain-click a card (which also opens its details as usual, or picks the game in Showcase).
- Changing the search text or the category tab clears the selection as well, so a game you can no longer see is never changed by mistake. Clicking into the search box on its own, or scrolling with the scrollbar, keeps the selection, the same as File Explorer.
- A game that leaves the list because of what you just did to the selection (removed from Favorites on the Favorites tab, or given a profile the filter doesn't show) leaves the selection too.
