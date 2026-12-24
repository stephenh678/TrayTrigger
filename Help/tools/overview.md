# How Tools work

Tools is an optional page for the programs you use alongside your games: DLSS Swapper, Vortex, MSI Afterburner, Discord, a controller mapper. It's on by default, as a Tools button in the sidebar under Library, and 1.4.8 switched it on once for everyone upgrading. Turn it off or on with "Enable Tools" under Settings > General.

A tool is just a saved shortcut. Nothing is scanned, looked up online or fetched, and none of the game features apply: no Performance Profile, no scripts, no playtime and no launcher detection.

## Finding a tool

The filter box above the list narrows it by name, category or path, the tabs split it by category, and the filter button beside Sort narrows it by what a tool is and what it does: a program, a script or a Store app, a favorite, a hotkey, run as administrator, starts or closes with games (and the details of that: a collection, a wait, closing or reopening afterward), a missing file or a hotkey that isn't working. It works exactly as the Library's does, with saved filters and "opposite" ticks. See Filtering tools.

## Adding a tool

- Drop a program (.exe), a script (.bat, .cmd, .ps1), a shortcut (.lnk), or an app dragged from Browse Start Menu anywhere on the Tools page, or use Add Tool. You can add several at once.
- Only programs, scripts and Store apps are accepted. Web links and shortcuts that point at anything else are refused, and so are files on a network drive.
- The name comes from the file name, without " - Shortcut". Rename it from its right-click menu or Edit Tool.
- A shortcut brings its arguments, working directory and its "Run as administrator" setting with it.
- Adding a program with the same arguments as a tool you already have asks first. The same program with different arguments is a different tool.
- Adding a tool while a category tab is selected puts it in that category.

## Store apps

- Apps from the Microsoft Store, like Xbox or Windows Terminal, can be tools too. Choose Browse Start Menu in the menu beside Add Tool (it opens Windows' list of every app in the Start menu, shell:AppsFolder), then drag the app onto the Tools page. A desktop shortcut made by dragging an app out of that folder works too.
- A Store app is started the way its Start menu entry starts it. If it's already open, most apps come to the front; apps that allow several windows, like Windows Terminal, open another one.
- Edit Tool shows the app's ID instead of a program path. Store apps have no working directory or file location and can't run as administrator, so those options aren't shown for them, and a batch Run as Administrator leaves them out.
- If the app is uninstalled, the tool shows MISSING. Install it again from the Microsoft Store, or remove the tool. Tools are checked each time you open the page, or bring TrayTrigger back from the tray on it, so an app uninstalled while TrayTrigger is running is marked then.
- Games aren't tools. A Game Pass or Microsoft Store game (or its .exe), or a Steam game's shortcut, dropped here isn't added: Scan for Games puts it in your Library instead.

## Scripts

- A .bat or .cmd script runs in Command Prompt, and a .ps1 script in Windows PowerShell. TrayTrigger always starts them that way, never with whatever program opens those files on your PC.
- PowerShell scripts run with the execution policy bypassed, as game scripts do. A script policy set by your organization still applies.
- Launch arguments go to the script. For .bat and .cmd they reach Command Prompt exactly as typed.
- The script's window shows while it runs and closes when it finishes. Put pause at the end of the script to keep it open.
- Tick "Hide window" in Edit Tool for a script that just does something quietly. What it prints goes to TrayTrigger's log, except for a script that also runs as administrator. A hidden script that waits for input (pause, Read-Host) keeps running unseen until you end it in Task Manager.
- Launching a script that's still running doesn't start it again; you get a "still running" notice instead.
- Run as Administrator works for scripts too.
- A .bat or .cmd script whose path contains a % sign isn't accepted, because Command Prompt would change the path.

## Categories, favorites and sorting

- Tools have their own categories, separate from game categories, and a tool can be in more than one, as a game can. Use Change Category..., from the right-click menu or beside Categories in Edit Tool: the tool's categories are chips, the first one first. Pick one your tools already use, or type a new one, and press Add. The x on a chip takes the tool out of that category; take out the first and the next one takes its place, and take them all out to leave the tool Uncategorized. A new category can't be called All, All Tools, Favorites or Hidden. Opened from Edit Tool, the button reads **Done**, and Save Changes keeps your choice.
- The tabs are All Tools, Favorites, then each category A to Z, and a tool shows on the tab of each category it is in. The List view's Category column and the Category sort use its first category. A category tab disappears when its last tool leaves it. To see the tools that start with games or close for them, tick Starts with games or Closes for games in the filter button.
- Click the heart on a tool to make it a favorite. In Large Icons and Small Icons the heart shows on a favorite, and on any other tool while you point at it.
- Sort the page by Name, Type, Category, Favorites First, With Games First (tools that start with games, then those that close for them, then the rest), Recently Used (the tools TrayTrigger started last, from the page, the tray, a hotkey or with a game), Recently Added, or Hotkey (tools with a hotkey first). The arrow button beside the sort box turns the order round, as on the Library page: Z to A, or oldest first. Favorites and the tools that go with games stay at the top either way, and tools never used stay at the end. The tray's Tools submenu keeps its own order, set in Settings. Tools added before 2.0.0 have no added date, so Recently Added lists them after the newer ones, A to Z. Search matches a tool's name, any of its categories, program path or Store app ID.
- Four views: Large Icons, Small Icons, List and Showcase. The page remembers the view, sort and tab you last used. In Large Icons and Small Icons a card grows slightly while you point at it, as the Library's posters do, unless Windows' Animation effects are off.
- The List view has columns, like the Library's Details List: Tool (point at a name to see where it starts from), Type (Program, Script or Store app), Category, With Games (Starts or Closes, and the collections it is limited to), Last Used and Hotkey, with a Launch button at the end. Click a column header to sort by it, and again to reverse it. Drag the line at a column's right edge to resize it, double-click the line to fit the column to what is in it, or right-click the header row for Size Column to Fit, Size All Columns to Fit and Reset Column Widths. In a window narrower than about 1100, Type and Hotkey are left out so the names keep their room. Double-clicking a tool still launches it.
- The Showcase view shows the picked tool large, as the Library's Showcase shows a game: its icon large and clear behind it, what it is and its category, its name, **Launch**, **...** (its right-click menu), and when you last used it, its hotkey and whether it starts or closes with games. The page's tools are in a strip along the bottom, in the tab, search, filters and sort you chose. A click picks a tool, and a click on the picked one, a double-click, Enter or **Edit Tool** opens Edit Tool (as below); Launch or Ctrl+Enter launches it; a right-click, the menu key or Shift+F10 opens its menu; Left and Right move along the strip, Up goes to Launch, and the wheel scrolls it. Ctrl+click, Shift+click and Ctrl+A select several, as in the other views, and only those are outlined.
- **Edit Tool** is laid out like Game Details, as a dialog or slid in: the tool's icon large and clear behind its name, its type and categories under it with its hotkey as a tag, then **Launch**, a heart for Favorites (saved with the rest, as Edit Tool's other changes are) and **...** with Open File Location and Remove from Tools. Under them are its Launch and With Games tabs, with when you last used it and whether it starts or closes with games beside them. Launch asks about changes you haven't saved first, then closes Edit Tool and starts the tool; Remove asks first, as it does from the tool's menu.
- Opened from the Showcase view (those, or Edit Tool... in the tool's menu), **Edit Tool** slides in from the right, as Game Details does over the Library's Showcase, with **Launch** at the top. Left at its edge, Esc or a click beside it slides it away, asking first about changes you didn't save (Cancel lets them go), and drag its left edge to make it wider or narrower (it shares Game Details' width). With a controller, LT and RT show the tool before or after.

## Changing several tools at once

- Ctrl+click or Shift+click tools to select several, or press Ctrl+A to select every tool on the page.
- Click anywhere that isn't a tool, or press Esc, to clear the selection. Changing the search or the category tab clears it too, so a tool you can no longer see is never changed by mistake.
- With two or more tools selected, a selection bar appears over the bottom of the list with Favorites, Change Category, More and Clear. Right-click any selected tool, or click More, for the batch menu: add or remove them from Favorites, turn Show in Fullscreen Mode on or off, change their category, or turn Run as Administrator on or off for all of them. Change Category sets the category you pick as each tool's first; categories added one tool at a time stay. With one tool selected, it opens that tool's own Change Category, with all its categories.
- Remove from Tools (or the Delete key) removes every selected tool after one confirmation. It is undoable for ten seconds from the toast at the bottom, the same as removing one tool.
- The favorite, Show in Fullscreen Mode and Run as Administrator items add or tick all of them, unless every selected tool already has it, in which case they remove or untick it for all.

## Launching

- Double-click a tool, press Enter (or Ctrl+Enter, as for a game) on it, use its hotkey, or pick it from the tray menu.
- A tool gets the same launch notice and launch popup as a game, and starts after the same short delay. The popup settings under Settings > Launching > Launching Games cover games and tools together.
- If the tool is already running, its window comes to the front instead of a second copy starting. A tool that only lives in the system tray has no window to show, so you get a short "already running" notice instead.
- For a tool with arguments, "already running" means the copy TrayTrigger started for that tool. Two tools that share a program, like Command Prompt running two different scripts, each start their own copy.
- If the program has moved or been uninstalled, the tool shows MISSING and launching it offers to locate the program. Tools are checked each time you open the page, or bring TrayTrigger back from the tray on it, so one uninstalled while TrayTrigger is running is marked then, and the tag goes once the program is back.

## Run as administrator

- Tick "Run as administrator" in Edit Tool for a program that needs admin rights but doesn't ask for them itself.
- Windows shows its own permission prompt each time. TrayTrigger never answers or skips it.
- Programs that always need admin, like MSI Afterburner, get that prompt even with the box unticked.

## Starting and closing with your games

- Edit Tool's With Games tab asks what to do with the tool when you launch a game: nothing (the default), start it, or close it. Choose "Start it" and the tool starts just before any game TrayTrigger launches, unless it's already running. Tick "Close it when the game exits" too and the copy TrayTrigger started is closed again once your last game has closed. A script or Store app can't start or close with games, so its Edit Tool has no Launch and With Games tabs.
- Choose "Close it" and the tool, say Discord or OneDrive, is closed just before any game TrayTrigger launches, so it isn't using memory and the graphics card while you play. Tick "Open it again when the game exits" too and it's started again once your last game has closed, unless you opened it yourself in the meantime.
- A tool that starts with games shows the Library's controller icon, in blue, on its card; one that closes for them shows a grey power symbol. The filter button lists either set on its own.
- The Starting and closing tools with your games topic has the details, including the permission prompts for a program that runs as administrator.

## Hotkeys

- Give a tool a global hotkey on Edit Tool's Launch tab. It's recorded the same way as a game's, and a combination a game, the window hotkey or another app already uses is refused.
- While Tools is turned off, tool hotkeys don't work, but they stay reserved so a game can't take one in the meantime.

## In the tray menu

- Tick "Show Tools in the tray menu" under Settings > Tray Menu to add a Tools submenu after your games. It's off by default, and the option only appears while Tools is on.
- The submenu is one flat list of every tool, with its own sort order setting. Categories and favorites aren't shown there.

## In Fullscreen mode

- Right-click a tool and choose **Show in Fullscreen Mode** to show it in Fullscreen mode; it's ticked while it does, and choosing it again takes the tool off. Edit Tool has the same checkbox, and the batch menu turns it on for several tools at once (or off, when every selected tool already has it).
- Fullscreen mode then has an **Apps** tab after the game tabs, laid out as the Showcase view is on the Tools page: the picked app large, and the apps in a strip, the ones opened last first. **X** or Launch starts it, **A**, **Enter** or a click on the picked app opens its Edit Tool with Launch at the top, **Menu**, **...** or a right-click opens its menu, and its window opens maximized (started from the Tools page, by its hotkey or from the tray menu, it opens as it always does).
- The search box narrows the apps as it does the games.
- The tab shows only while Tools is on and at least one tool is set to show. Tools can't be added from Fullscreen mode: pick them here, since not every tool works well with a controller. To see which ones you picked, tick Shows in Fullscreen mode in the filter button.

## Turning Tools off

Unticking "Enable Tools" hides the Tools page and the tray submenu, turns off tool hotkeys, and stops tools starting with your games. Your tools are kept in tools.json next to your game library, so turning it back on brings every tool back as it was. Resetting settings to defaults turns Tools back on and never deletes your tools.

> Removing a tool only removes TrayTrigger's shortcut to it. The program itself is never touched. For ten seconds afterwards, Undo on the toast at the bottom of the page puts it back where it was, as in the Library; the time stops while the pointer is over the toast or it has keyboard focus.

## If a tool fails to start

A tool that fails with Windows error 448, "untrusted mount point", while it works from a normal command prompt, usually means TrayTrigger was started in a restricted way. About > Help Topics > Troubleshooting has A tool fails with "untrusted mount point" (error 448), with the fix.
