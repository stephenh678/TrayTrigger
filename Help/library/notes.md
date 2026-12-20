# Notes on a game

Each game has a **Notes** tab in Game Details, after Settings, for whatever you want to remember about it: the mods you installed, where its saves are, settings that worked, a guide you were following, where you got to. TrayTrigger never writes in it. A note is plain text, kept with your games (in games.json), so a backup holds it and restoring one brings it back.

## Writing a note

- With no note yet, the tab says so, with **Add a Note**. Press it, type, and press **Done**.
- With a note, the tab shows it in a card, with when you last changed it (**Edited today, 4:12 PM**) and **Edit** to change it.
- A note is saved as you go, the way a setting is: when you press Done, when you click out of the box, when you switch tabs, and when you close Game Details. Nothing asks first. Empty the box and the game has no note.
- Windows' spell check underlines a misspelt word as you type; right-click it for suggestions.
- In Fullscreen mode with a controller, **Add a Note** or **Edit** opens TrayTrigger's own keyboard under the box, the one the Library's search has: the D-pad picks a key, **A** types it, **X** is Backspace, **Y** is Space and **Menu** starts a new line. **B**, or a press past the keyboard's edge, closes it and leaves the cursor in the box; **A** on the box opens it again, and Up goes on to Done. A real keyboard works too, and typing on one closes the on-screen one.

## Links in a note

A web address and a place on your PC become links when the note is shown, so a mod page or a save folder is a click away.

- A web address starting with **https://** or **http://** opens in your browser.
- A path on one of your PC's own drives, such as **C:\Games\Witcher 3\mods**, or one starting with a Windows variable, such as **%APPDATA%\CD Projekt Red**, opens File Explorer: a folder is opened, and a file is shown selected in its folder. Nothing is ever run, not even a program the path names.
- A path runs to the end of its line, since folder names have spaces. To end one sooner, put it in quotes: **"D:\Saves\Witcher" and backed up weekly**. When the path as written isn't there, the link opens the longest start of it that is, or the nearest folder above it; if none is, it says the folder isn't on this PC now.
- Paths to other computers (**\\server\share**), network drives and **file://** links are left as plain words, as is a variable Windows doesn't have.
- The links take focus: Tab, or the controller's D-pad, reaches each one, and Enter or A opens it.

## Finding notes

- **Search everything** and **Smart Search** list a **Notes** group after Games: each game whose note holds every word you typed, with the words around them in the grey line (**Note: "…installed the HD Reworked mod…"**). Choosing one opens the game's Game Details on its Notes tab.
- The Library's filter box reads notes too, so **reshade** keeps the games whose note mentions it.
- **Filters › TrayTrigger settings › Has notes** keeps the games with a note; pressed again it becomes **No notes**.
- In Smart Search, **notes for witcher** shows that game's note in the reply, its links working as on the Notes tab, with **Open Game Details** (on the Notes tab) and **Play**. **Which games have notes** lists them, with **Show in Library**.
- The words in your notes count as TrayTrigger's own when a small typo is fixed in a search, so a word you wrote is never "fixed" away.
