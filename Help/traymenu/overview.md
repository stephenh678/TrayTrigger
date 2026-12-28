# How the tray menu works

Right-clicking the TrayTrigger tray icon opens a menu built fresh from your library each time, using these preferences to decide what shows and in what order. Left-clicking the icon shows or hides the window, unless you turn on "Left-click on the tray icon opens the game menu", in which case both clicks open the menu. Double-clicking always opens the window. Ctrl+Alt+T opens the same menu by the tray icon from anywhere, with the filter box ready; change or clear it under Settings > Controls > Hotkeys. Pointing at the icon shows what is playing, or, when nothing is, the hotkey that shows or hides the window.

## Filter

- With "Show a filter box at the top of the tray menu" on (Settings > Tray Menu, on by default), the first row of the menu is a filter box. The menu opens with the cursor already in it. It also filters your tools, so it shows when you have tools but no games.
- Type part of a game's name or category and the menu shows only the matches, up to ten games, followed by up to five tools when Tools are in the menu. They are matched as Search everything matches them: every word you type must be in the name or the category, so "hades rogue" finds Hades, with accents, punctuation, roman numerals, initials (**rdr2**) and a typo read as Search everything reads them. Best matches come first: names that start with your first word, then names with every word, then the rest.
- The last row searches everything for what you typed: **Search everything: "..."**, or **Smart Search: "..."** while Smart Search is on, opening the window with your words in it. When no game or tool matches, it is the only row, so Enter on "theme" or "hdr on" goes there instead of finding nothing.
- The menu keeps its size while you type, so the box and the rows from Library down stay where they are. If there are more matches than fit, the rows scroll.
- Enter launches the top match. Down moves into the results, so the arrow keys and Enter pick any of them. Esc clears the box; a second Esc closes the menu.
- Clearing the box, or closing the menu, brings the normal menu back. Pairs well with "Left-click on the tray icon opens the game menu": click, type three letters, press Enter.
- Turn the option off for the menu exactly as it was before.

## Icons and size

- Each game shows its own icon. A game with no icon shows its launcher's logo instead (Steam, GOG, Battle.net and so on); only a local game with no icon gets the generic controller.
- "Show game icons in the tray menu" turns the icons off for a text-only menu.
- "Compact tray menu" tightens the rows and shrinks the icons, so a long library fits on screen without scrolling. It's on by default; untick it for roomier rows.
- The menu grows with what's in it, up to the height of your screen. Only when it would be taller do its rows scroll, and Exit TrayTrigger stays at the bottom, outside the scrolling, so it is always in view.

## Now Playing

- While a game is tracked (its Performance Profile applied, a post-exit script pending) a Now Playing section appears at the very top with the game and how long it has been running.
- Each entry opens a small submenu: Suspend Game freezes the game where it is until you choose Resume Game (see Suspend and resume a game); Close Game asks the game to quit, and the profile is put back and the post-exit script runs once it has; Put Back Settings Now leaves the game running and its launcher open, but puts Windows back as it was, runs the post-exit script, closes tools set to close after the game and stops tracking the game, so its playtime stops counting; Force Close Game kills the game's process instead. Anything unsaved in the game is lost on a force close.
- A suspended game shows "suspended" in place of its playtime, which doesn't count up while it's suspended. One that closed seconds after starting shows "closed, finishing up" for up to 30 seconds, in case it was handing over to another program (see How a game is launched).
- The same actions are in a Now Playing submenu on the game's right-click menu in the library while it shows the PLAYING badge, and Close Game and Force Close are in its Game Details.

## Recent and Favorites

- Recent and Favorites are sections at the top of the menu (not submenus), independent of category grouping - they show even if grouping is off.
- Each has its own maximum count and its own sort order, separate from the rest of the menu.
- Recent is built from games with a recorded last-played time; Favorites from games you've given a heart in the library. The Favorites section is left out while you have no favorites.

## The rest of the menu

- With category grouping on, every other game is nested under a submenu named for its category, under a Categories heading.
- With grouping off, the remaining games show as one flat list under an All Games heading.
- "Tray menu sort order" controls the order of that flat list (or the order within each category submenu, when grouping is on) - independent of the Recent and Favorites sort orders above.

## When you launch from the tray or a hotkey

- Hold Shift and click a game in the tray menu to play it once without TrayTrigger's settings for it (Play Without Changes; see How a game is launched).

- With the window hidden, a game started from the tray menu or its own hotkey shows a small popup near the tray clock: the game's icon and name, and what it's waiting for (Battle.net signing in, for example).
- The popup never takes focus, and clicks pass through it to whatever is underneath. It closes once the game starts, or after 100 seconds if the game never does.
- If the launch fails, the popup shows why and stays until you close it. Its link opens TrayTrigger, or lets you locate a game whose executable is missing.
- Turn it off with "Show a launch popup by the tray icon" under Settings > Launching > Launching Games.
- Launches from the open window use the popup too when "Minimize to system tray when launching a game" is on, since the window hides as soon as the game is launched. Otherwise they keep the notice inside the window, unless you tick "Show it on every game launch" under the same setting. A launch error still opens a dialog while the window is in front.

## Tools

- With Tools turned on (Settings > General) and "Show Tools in the tray menu" ticked (Settings > Tray Menu), a Tools submenu follows your games. Tools is on by default; the submenu is off until you tick it.
- It's one flat list of every tool in "Tools sort order": any of the Tools page's sorts, such as A to Z or Recently Used. Tool categories and favorites don't get sections of their own.
- A tool launched from the tray gets the same launch popup as a game.

## Shortcuts at the bottom

Library opens the window on the library, Fullscreen Mode opens it in Fullscreen mode for a TV or a handheld (see the general overview), Scan for Games runs a scan straight away, Settings opens the window on Settings, and Exit TrayTrigger quits the app immediately (unlike Exit TrayTrigger in the sidebar, which asks first).

## What never shows

Hidden games are left out of the tray menu - Recent, Favorites, the main list and its filter box - the same as the library grid. The one exception is Now Playing: a hidden game shows there while it runs, so you can still suspend or close it. Unhide a game (from its right-click menu, or Edit Game) to bring it back everywhere, tray included.
