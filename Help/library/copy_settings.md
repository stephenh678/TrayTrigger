# Copying settings from another game

**Copy Settings From...** sets a game up the way another one is: pick a game, untick anything you don't want, and press **Copy**. It is handy for a sequel, or a new game that should run like one you have already set up.

## Where to find it

- In Game Details, on the **...** menu beside Play, in its own group above Remove from Library.
- On a game's right-click menu in the Library, under Edit Game. The box opens over the Library, without opening Game Details.
- In Fullscreen mode, on the same menus with the controller: the D-pad moves through the games, picking each as it goes, and on to what it would copy and the Copy button; A ticks or presses; B closes.
- With several games selected in the Library, on the selection's menu, to copy onto all of them at once (below).
- In Smart Search, by name: "copy settings to doom" opens the box for Doom, and "copy settings from forza to doom" opens it with Forza already picked. Nothing changes until you press **Copy**.

## The box

On the left are the other games in your library that have something to bring to this one. Likely ones come first:

- **Similar Names**: games whose name starts with the same word (Forza Horizon 4 for Forza Horizon 5).
- **Played Recently**: games played in the last 60 days, latest first.
- **Other Games**, by name.

Each shows a short line of how it is set up. Type in the box above the list to narrow it; the game you picked stays picked, with what you unticked, while it still matches. A game with nothing set, or set up the same way as this one, is left out, and so are hidden games, unless this game is hidden too.

On the right is what copying the picked game would change, under the Settings tab's own headings, all ticked to start with. Each line says the value it copies and what it replaces, such as "Main display, as Windows has it (now: LG TV)". Untick anything you don't want, or press **Untick All** beside a heading. The count beside Copy says how many settings will be copied.

**Show only what's different**, beside the game's name, is on to start with. Untick it to see the other game's whole setup: every line under every heading, even ones neither game has set. A line this game already has the same says **already the same**, and one that can't be copied here says why, such as **this game doesn't start through a launcher**. Those are greyed and can't be ticked, so the count and your ticks stay the same either way. TrayTrigger remembers how you left it.

## What is copied

- **Launch**: Run as administrator, and Close the launcher after the game exits (only between two games a launcher starts; for a local or itch.io game the line says it doesn't start through a launcher).
- **Performance**: the Performance Profile, CPU Cores (with its delay), HDR and Auto HDR, and the NVIDIA DLSS Override with its preset. The DLSS Override can be copied only when this game uses DLSS too: TrayTrigger looks in its folder as the box opens, and until it knows, the line says it is looking. For a game without DLSS the line says so and can't be ticked. Copying an override never takes one off: if the other game has none and this one has, the line says to turn it off on this game's Settings tab. Copying it writes it to NVIDIA's driver, as Save does on the Settings tab, and Undo takes it off again. On a PC without an NVIDIA graphics card there is no DLSS line, as the Settings tab has no DLSS card.
- **Display & Sound**: the monitor and the resolution and refresh rate; Make it the main display, Dim the others and Keep the mouse on it; the sound output and the microphone.
- **Scripts**: the before and after scripts, their arguments and all their options. For a game with no scripts of its own, only Skip the default scripts and the arguments count, since they are all the default scripts use.

Never copied: the title, artwork, program, folder, arguments, hotkey, store link, categories, collections, notes and play time.

A monitor or sound device that isn't connected right now is copied as it is, and named as not connected. The game uses it once it is connected again, as it would have for the game it came from.

## After you press Copy

The settings are saved straight away and recorded in Activity & History, with each old and new value. A toast says what was copied, with **Undo** for a few seconds; pointing at it keeps it open. Undo puts back what was copied, as the game had it before, and records that too; a setting you changed some other way meanwhile stays as you set it.

If the Settings tab has changes you haven't saved, TrayTrigger asks first whether to save them, as it does when you close Game Details. Don't Save drops them straight away, even if you then close the box without copying. You stay on the tab you were on.

## Copying to several games

Select the games in the Library (Ctrl+click, Shift+click or Ctrl+A), right-click one and choose **Copy Settings From...**. The box is the same, for all of them: pick the game to copy from, which can be one of those you selected, and untick anything you don't want.

- Each line says how many of the games it would change, such as "HDR on (changes 8 of 10 games)".
- A setting that doesn't fit a game is skipped for that game, and the line names it: "Celeste has no DLSS", or "doesn't start through a launcher". The other games still get it.
- One **Undo** puts all of them back, and Activity & History records the copy as one entry, with each game's old and new values.
- With a DLSS Override to copy, TrayTrigger looks in each game's folder first, so that line can take a moment to be ready.

## Reset to Defaults

**Reset to Defaults...**, under Copy Settings From... on the same menus, puts a game's settings back to how a new game starts. It covers the same settings Copy Settings does: launch options, the Performance Profile (the one you chose for new games on the System page), CPU Cores, HDR and Auto HDR, the DLSS Override, display, screen options, sound and scripts. The title, artwork, program, folder, arguments, hotkey, store, categories, collections, notes and play time are never touched.

It asks first, naming what would change, for example "Its Performance Profile, display and sound go back to how a new game starts." Press **Reset** to go ahead or **Cancel** to leave everything as it is. A DLSS Override is turned off in the driver, as unticking it on the Settings tab and pressing Save would.

After Reset, a toast offers **Undo** for a few seconds, which puts everything back, the DLSS Override included. Activity & History records the reset with each old and new value, and the Undo too. It asks and resets even when the game is already set up the way a new game starts; Activity & History then says nothing was different.

With several games selected, **Reset to Defaults...** on the selection's menu resets all of them: it asks once, and one Undo puts them all back.

Smart Search does the same: type "reset" and the game's name.
