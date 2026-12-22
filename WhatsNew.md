# What's new

The short, player-facing notes the "What's new" window shows once after an update: one line per
feature, no internals. The full write-up for each release stays in CHANGELOG.md. Add a
`## x.y.z` section here for every stable release (betas use their stable version's section).

## 2.3.0

- **Smart Search** - Search now also answers and changes things: "play rdr2", "hdr on for this game", "what did I play this week", "my game stutters". It runs on your PC, and its answers come from Help and your own records, never made up. It is on by default, and Settings > General turns it off; a lightning bolt in the Search magnifier shows it is on.
- **Notes on each game** - Game Details has a Notes tab: your note on the game in sections (saves, mods, settings that work), and a journal of what happened, dated with the hours played, with one entry pinned on top. Links and folders open with a click, and search finds both.
- **Tweaks say what you'd notice** - System's tweaks and the Performance Profile options now say in plain words what you'd notice.
- **One look for search** - Search (Ctrl+K) now slides in from the right, the same as Smart Search, and finds every setting from Settings, System and About, which no longer have search boxes of their own. Chips above the box, one for each heading, narrow the results to that heading, and a small typo is fixed for you (hgas finds HAGS).
- **Tags and age ratings** - Game Details shows Steam's player tags and the ESRB age rating for each game, and the Library filters by them: type "co-op horror", or tick Age rating and Features in Filters.
- **When you play** - Play Stats now says which days and time of day you play most.
- **Steam games get the whole profile** - GPU preference, Auto HDR and the Defender exclusion now work for Steam games started from TrayTrigger, from their second launch.
- **Copy settings from another game** - Set a game up like another one in one go, DLSS Override included: Copy Settings From... on the game's menu lists what would change (or the other game's whole setup), you untick what you don't want, and Undo puts it back.
- **Reset a game to defaults** - Reset to Defaults... on the game's menu puts its settings back to how a new game starts, after asking, with Undo.
- **DLSS waits for Save** - The DLSS switch in Game Details' Settings tab now waits for Save like every other setting there.
- **Gaming Check** - System's new PC Checks tab looks at whether your PC is set up right for games, beside Stutter Check: your display, drives, drivers and Windows. Click any check to stop checking it.
- **Your PC on Game Details** - One card says whether your PC suits the game: the PC Checks and the game's requirements, with ticks and alerts, and a pill under the game's name sums it up.
- **Controller battery** - Fullscreen mode shows your wireless controller's battery beside the time, and a notification tells you when it runs low, never during a game.
- **The tray menu fits your screen** - it grows with your games up to the screen's height, and Exit TrayTrigger stays at the bottom.
- **Fixes** - A game run as administrator or with anti-cheat keeps its profile until it closes, Steam games on a sleeping drive no longer show as uninstalled, and a restored backup shows its theme and text size at once.

## 2.2.0

- **Fullscreen mode for the couch** - The full-screen Library now has button hints for your controller, the time, and a Power button to sleep, restart or shut down. Press F11 to open it, and Esc to go back to Desktop mode.
- **Showcase view** - The picked game's banner across the top with Play, and your games in a strip below. Fullscreen mode opens in it, and the Tools page has it too.
- **Apps in Fullscreen mode** - Right-click a tool and choose Show in Fullscreen Mode to put it on an Apps tab beside your games.
- **More from the controller** - LT and RT switch collections, Y searches with an on-screen keyboard in Fullscreen mode, and soft sounds play as you move. Settings > Controls shows every button and hotkey.
- **Out of the way while you play** - While a game runs, TrayTrigger frees the memory its pictures use and runs in Windows' efficiency mode, then puts everything back.
- **Crop your own artwork** - Choose which part of your poster or banner picture shows. Edit Game > Artwork > Adjust... changes it later.
- **Quicker search** - Search everything (Ctrl+K) lists the last few things you opened, and a right-click on a result plays, edits or favorites it.
- **More launchers kept out of the way** - The EA app, Ubisoft Connect, Rockstar and Amazon Games launchers are now minimized while your game starts.

## 2.1.0

- **Play Stats** - A new page shows how much you played each day, week, month and year, and which games most.
- **Trailers and screenshots** - Game Details has a Media tab with a game's Steam trailers and screenshots, played and shown right there, full screen with F or a controller's View button.
- **New in Activity & History** - New entries have a dot until you read them, the bell shows how many, and Mark All as Read clears them.
- **Cloud saves finish first** - When TrayTrigger closes a game's launcher after you play, it now waits 10 seconds so your cloud save can finish uploading.
- **Tools, like your games** - The Tools page's List view sorts and sizes its columns like the Details List, every tool you add, change or remove shows in Activity & History, and a removed tool can be put back with Undo.
- **More than one category** - Add a game to more categories with Change Category, and it shows on each of their tabs.
- **Collections from Game Details** - A game's Settings show its category and collections, with a button beside each to change them.
- **Your setup at a glance** - About > This Install shows what TrayTrigger is set to do on this PC, and each figure takes you to its setting.
- **A more consistent look** - Buttons, hearts, list columns and wording now match across every page and dialog, with one Play button everywhere, one Add button at the top of the Library and Tools, and a game's Settings show one tab at a time.
- **Clearer when something goes wrong** - A problem shows in red on the page's status line, in plain words, and a name or number that can't be used is explained under the box without losing what you typed.
- **Safer put-back and restore** - A game's Defender exclusion that couldn't be removed is offered again after a restart, and a damaged backup is refused instead of half-restored.

## 2.0.0

- **Play from the couch with a controller** - Pick and play games with an Xbox or PlayStation controller, wired or Bluetooth, or a handheld's own controls: the D-pad moves, A opens a game, X plays it, and LB and RB switch categories. Turn it on in Settings > Library & Art.
- **Full-screen Library** - Your games as big posters for a TV or a handheld, with Game Details as a card on top. Press F11, choose it from the tray menu or press View on the controller, and TrayTrigger comes back full screen when your game exits.
- **Amazon Games and itch.io** - Scan for Games now finds games from both apps, with their own badges, categories and filters, alongside the other eight stores.
- **A redesigned System & Performance page** - One tab at a time, a Hardware Specs tab with live readings in tiles across the top, and a single on/off switch on every tweak that shows whether it's on.
- **A redesigned Settings page** - One tab at a time, clear headings on every card with each button beside what it acts on, and a new Launchers tab for your launchers and scanning.
- **Quicker with the keyboard** - The arrow keys, Home, End and Page Up and Page Down move between games in every view, and Tab moves from group to group instead of stopping on every button.
- **Your PC beside the requirements** - Game Details shows your own processor, graphics card, memory and free space under each of a game's PC requirements, and warns where your PC falls short.
- **Sort and size the Details List** - Click a column to sort by it, drag its edge to resize it, and use the new arrow beside the sort box to reverse any order. Size on Disk and Performance Profile are new sorts too.
- **Repair a game from its page** - Game Details' ... menu opens the game in its launcher, where its Verify, Repair and Uninstall live.
- **A wider, sharper banner** - Game Details' banner now runs the full width of the page, at full resolution on large screens.
- **Categories and collections on one line** - Collections sit beside the category tabs, and arrows scroll the tabs when there are more than fit.

## 1.8.1

- **Search moved** - The search button is now at the bottom of the left bar, above Activity. Ctrl+K still works.
- **Tools work after an update** - Programs a tool starts no longer fail on folder links after TrayTrigger updates itself.

## 1.8.0

- **Collections** - Group games your own way (Co-op, Kids) from a game's right-click menu > Change > Collections. A row of collections below the category tabs narrows the Library to one.
- **Tools for a collection** - Edit Tool can start or close a tool only for the games in a collection, such as Discord with your multiplayer games.
- **Show category tabs** - Settings > Library can hide the category row if you have a lot of categories.
- **Launch your last game (Ctrl+Alt+L)** - One shortcut plays the game you played most recently, or brings it forward if it's already running. Change it in Settings > General.
- **Game updates don't confuse it** - If a launcher updates a game as it starts, TrayTrigger now waits for the game itself instead of treating the update as the game and ending early.
- **Play from a shortcut or button** - Right-click a game and choose Create Shortcut, or run `TrayTrigger.exe --play "Game"` from a Stream Deck, Task Scheduler or a streaming host. The game starts through TrayTrigger with its profile.
- **Play Without Changes** - Start a game once with none of TrayTrigger's settings, to see whether a problem is TrayTrigger's. It's in the game's right-click menu, or Shift+click the game in the tray menu.
- **Epic's new launcher** - Scan for Games now finds games installed by the new Epic Games Launcher as well as the classic one.
- **Rockstar Games Launcher** - Scan for Games now finds and launches games installed with the Rockstar Games Launcher.
- **Rockstar games on Epic** - Games like Red Dead Redemption 2 that start through another launcher now get their settings on the game itself.
- **Last played stays right** - A game's "Today" or "Yesterday" now updates when the day changes, even if TrayTrigger has been left running in the tray overnight.

## 1.7.7

- **Search everything (Ctrl+K)** - One search for games, tools and settings from any page; pick a result and TrayTrigger takes you there.
- **Find any setting** - The search on Settings, About and System lists matches from every tab and outlines the one you pick.
- **A filter button on Tools** - The same filter as the Library, with saved filters, now on Tools too.
- **Every hotkey in one place** - Settings > Controls lists each game's and tool's hotkey and opens it to change.
- **Polished all over** - Buttons and menus use the same words everywhere (Put Back for anything TrayTrigger changed), Edit Game only offers Discard Changes when there's something to discard, and pages are tidier and line up the same way.

## 1.7.6

- **Hero banners** - Click a game and its page opens on a big hero banner with the game's name, a Play button, and your playtime, last played and profile. Banners and fresh game info load in as you open each game, so the first visit may take a sec. Overview is the game; Settings is Edit Game right there in the same window. Save keeps you on the page, and Cancel puts everything back how it was.

- **A cleaner Overview** - Game details up top (with size on disk and quick links to the store page, PCGamingWiki and SteamDB), then Your setup and what TrayTrigger did last session and put back. The Steam rating sits right on the hero banner, and the system requirements sit at the bottom.

- **Your art, your call** - The new Artwork tab has the hero banner, poster and icon, each Automatic or Custom: pick a picture or just drop one on the card. Online match replaces Look Up and tells you what a new match will change.

## 1.7.5

- **Display and sound per game** - In Edit Game's new Display & Sound tab, pick a resolution, refresh rate, monitor, sound output or microphone for a game. TrayTrigger sets them when it starts and puts them back when it ends, even after a crash.
- **Backups** - Back Up can include your Activity & History, and Back up automatically (off until you turn it on) keeps the last few for you.
- **A fuller Activity & History** - It records games that didn't launch, edits you make in Edit Game with the old and new values, and removals and undos. Right-click a row to copy it, show only that game, or remove it.
- **Fixes** - Steam games stay Steam games, Play pressed on a running game just brings it forward, a game running as administrator or started by a .bat keeps its profile, Esc on the "Some settings are still changed" prompt stays open, and closing TrayTrigger no longer ends in an error window.
- **Security and reliability** - The updater only runs an installer it has verified, links built from saved game data are checked before they open, and a number of smaller problems that could leave a setting changed or a tool hanging were fixed.

## 1.7.0

- **A new theming engine** - You asked for more control over how TrayTrigger looks, so themes are now far more than a color swap. A theme sets the shape and roundness of tags, buttons, cards and posters, and its own text size and font, on top of its colors. Edit theme has a Corners card, a live preview that slides out beside it and Randomize for a new starting point, and Import theme... adds a theme file made elsewhere. The new Abyssal theme shows what's possible.
- **Text size and font** - Make all of TrayTrigger's text larger or smaller and pick any font you have installed, in Settings > Appearance. A theme can have its own too.
- **Restore Settings Now** - Done tweaking mid-game? Right-click a running game, in the library or the tray, and put Windows back as it was while the game keeps running.
- **Auto HDR per game** - Turn Auto HDR on or off for a single game in Edit Game, or opt in through the Optimized profile.
- **Smarter Stutter Check** - It now spots a missing or tiny paging file, and a stopped AMD V-Cache optimizer on the 7900X3D, 7950X3D and 9950X3D.
- **And more** - An anti-cheat tag in Game Details, a message and a `crash.log` if TrayTrigger can't start, dialogs that remember their size, and no more dropdowns changing as you scroll past them.

## 1.6.2

- **Introducing Themes** - TrayTrigger can now look the way you like. Pick Dark, Light, Green, Amber or Purple, or let Auto follow Windows, in Settings > General > Appearance. Want something of your own? Edit theme... lets you choose the colors and a background picture.
- **Find any game faster** - The library filter does a lot more now. Narrow your games by launcher, by when you last played them, by the settings they use, or by what needs attention, like a missing poster. Tick as many as you like, and the top of the flyout tells you how many games are left. Found a view you like? Save current... names it, so it's one press away next time.
- **PCGamingWiki, one click away** - A game's details window has a new PCGamingWiki button. It opens the game's page on the wiki, where you'll find fixes, settings tips and where its saves are kept. If a game isn't on Steam, it searches the wiki for its name.
- **More control over DLSS Override** - DLSS Override keeps your games on NVIDIA's newest DLSS. Now you can choose how it's set up: use NVIDIA's recommended preset, or pick Default to leave the choice to the game. The card's Last run line also tells you which DLSS features each game picked up.
