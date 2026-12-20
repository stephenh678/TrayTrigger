# Notes on a game

Each game has a **Notes** tab in Game Details, after Settings, laid out like the Overview: **Your Note** on the left, for what stays true about the game (where its saves are, the mods you use, settings that work, a guide you follow), and **Your Journal** on the right, for what happened (it has its own Help page, **A game's journal**). The two columns grow as the page widens. TrayTrigger never writes in either. Both are plain text, kept with your games (in games.json), so a backup holds them and restoring one brings them back.

## Your Note

- With no note yet, the Your Note card says what it is for, with **Add a Note**. Press it, type, and press **Done**.
- With a note, the card shows it, with when you last changed it (**Edited today, 4:12 PM**) and **Edit Note** to change it. **How notes work**, the link to this page, shows under the box while you write.
- **Sections come from headings.** Start a line with **##** and a title, such as **## Saves**, and the lines under it become a section with that title, after a blue dot as each journal entry has, with a line between sections, as Your Setup has on the Overview. Text with no heading above it shows first, with no title, so a note without headings is just its words in the card.
- **A line starting with "- "** is a bullet.
- A note is saved as you go, the way a setting is: when you press Done, when you click out of the box, when you switch tabs, and when you close Game Details. Nothing asks first. Empty the box and the game has no note.
- Windows' spell check underlines a misspelt word as you type; right-click it for suggestions.

## Links

A web address and a place on your PC become links, so a mod page or a save folder is a click away.

- A web address starting with **https://**, **http://** or **www.** (such as **www.nexusmods.com**) opens in your browser; one starting with www. opens as https.
- A path on one of your PC's own drives, such as **C:\Games\Witcher 3\mods**, or one starting with a Windows variable, such as **%APPDATA%\CD Projekt Red**, opens File Explorer: a folder is opened, and a file is shown selected in its folder. Nothing is ever run, not even a program the path names.
- In your note, a link on a line of its own becomes a button in its section, named for the site (**nexusmods.com**) or for the folder or file (**Documents**). A link inside a sentence stays a link in it. In the journal, links stay in the entry's words.
- A path runs to the end of its line, since folder names have spaces. To end one sooner, put it in quotes: **"D:\Saves\Witcher" and backed up weekly**. When the path as written isn't there, the link opens the longest start of it that is, or the nearest folder above it; if none is, it says the folder isn't on this PC now.
- Paths to other computers (**\\server\share**), network drives and **file://** links are left as plain words, as is a variable Windows doesn't have.
- The links and buttons take focus: Tab, or the controller's D-pad, reaches each one, and Enter or A opens it.

## Fullscreen mode

With a controller, **Add a Note**, **Edit Note**, or **A** on the note's box opens TrayTrigger's own keyboard under the box, the one the Library's search has: the D-pad picks a key, **A** types it, **X** is Backspace, **Y** is Space and **Menu** starts a new line. **B**, or a press past the keyboard's edge, closes it and leaves the cursor in the box; **A** on the box opens it again. A real keyboard works too, and typing on one closes the on-screen one.

## Finding notes

- **Search everything** and **Smart Search** list a **Notes** group after Games: each game whose note or journal holds every word you typed, once, with where they were found and the words around them in the grey line (**Note: "…HD Reworked mod…"** or **Journal, Dec 15: "…stutters in the city…"**). Choosing one opens the game's Game Details on its Notes tab.
- The Library's filter box reads notes and journals too, so **reshade** keeps the games whose note or journal mentions it.
- **Filters › TrayTrigger settings › Has notes** keeps the games with a note or a journal entry; pressed again it becomes **No notes**.
- In Smart Search, **notes for witcher** shows that game's note in the reply, without the ## and - marks, and its pinned and newest journal entries with their dates and hours, its links working as on the Notes tab, with **Open Game Details** (on the Notes tab) and **Play**. **Which games have notes** lists them, with **Show in Library**.
- The words in your notes and journal count as TrayTrigger's own when a small typo is fixed in a search, so a word you wrote is never "fixed" away.
