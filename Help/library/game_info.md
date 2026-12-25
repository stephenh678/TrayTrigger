# Where game info comes from

The Game Details window (click a game card) is the page for one game. It opens on a header with the game's hero banner behind its name, running the width of the window and fading into the page under the tabs (Steam's wide hero banner art, or SteamGridDB's when you have given TrayTrigger a key and Steam has none; a blurred poster until it arrives or if there is none), its store and genres on one quiet line (with a small tag for how Steam's players rated it, such as 91% positive, one for its ESRB age rating, such as Rated M, which shows what the rating is for when you point at it, and a Playing tag while the game runs), with a **Play** button (the arrow beside it has Play Without Changes), a heart that adds the game to your Favorites or takes it out, and a **...** menu (Open in the game's launcher for its Verify, Repair and Uninstall, the store pages, an itch.io game's page on itch.io, Copy Settings From for another game's settings, Reset to Defaults to put them back to how a new game starts (see Copying settings from another game), and Remove from library). Under it are the tabs, **Overview**, **Media**, **Settings** and **Notes**, with how long you have played, when you last played and the game's performance profile on the right of the same line. **See It in Play Stats**, under the last session on the Overview, opens Play Stats on this game, all its playtime month by month.

- **Overview** is what the game is and what TrayTrigger does for it; see The Overview below.
- **Media** is the game's trailers and screenshots from its Steam store page; see Media below.
- **Settings** is where you edit the game: its artwork, title, category and collections, launch options, profile, display and scripts. Everything under "Edit Game" in this help is on this tab. Right-click a game and choose Edit Game, or press Settings, to open it. There is no separate Save button: your edits are kept as you move between tabs, and closing the window, Play, or Remove while edits are open asks whether to save them: **Save** (or Enter) saves and goes on, **Don't Save** throws them away, and **Cancel** (or Esc) takes you back to the page. If a value can't be saved, the page stays open on Settings with the reason under that field.
- **Notes** holds your own note on the game, in sections (mods, save locations, settings that work), and a journal of dated entries with the hours played (where you got to, what you tried). Web addresses and folders in them are links. See Notes on a game and A game's journal.

## Media

The Media tab shows the trailers and screenshots on the game's Steam store page. The tab is always there: while Steam is being asked it says so, and if there's nothing to show it says why (Steam has none for the game, or the game isn't matched to a Steam listing, or Steam couldn't be reached; the Overview says which, with Steam as its source, and its Change Match can find the listing). A game whose Steam info was saved by an older TrayTrigger, from before this tab, is asked for again when you open the tab, even with the refresh interval at Never.

- **Trailers** come first, one row of them; **Show All** shows the rest. Each shows a still from the trailer and its name. Pressing one plays that trailer over the page, with its sound, in a viewer that works like the screenshots' one: Left and Right (or the controller's D-pad) step to the other trailers, Space (or the controller's A) pauses and resumes, and Esc, the controller's B, Close or a click outside the trailer closes it. The trailer's own bar seeks, sets the volume and goes full screen: the trailer then fills the whole screen. The viewer's **Full Screen** button, double-clicking the trailer, F, or the controller's View button (the one that turns Fullscreen mode on and off) does the same. In full screen, Previous and Next stay at the sides, Left and Right (or the D-pad) still step to the other trailers, and **Back to Window**, F, View, Esc or the controller's B leaves full screen. It plays in WebView2, the Edge engine Windows has; on a PC without it, the trailer plays in your web browser instead. If WebView2 crashes (another program's overlay can do that), the trailer starts again by itself; if it crashes a second time, it plays in your browser. Either way it streams from Steam's video servers (Steam has no link to a single trailer: its store page plays its own featured one). A trailer that can't be played opens the game's Steam store page instead.
- **Screenshots** follow, eight at first; **Show All** shows the rest. Press one to see it large, over the page. Left and Right (or the controller's D-pad) step through every screenshot, and Esc, the controller's B, Close or a click outside the picture closes it. **Full Screen**, double-clicking the picture, F or the controller's View button fills the whole screen with it, as with a trailer: Previous, Next and the arrows still step, and Back to Window, F, View, Esc or B puts it back. Both viewers show their keys under the caption.
- Nothing is downloaded until you open the tab, and then only what it shows: a small copy of each picture, kept with the posters and banners so the tab opens at once next time. A full-size screenshot is downloaded when you open it, and isn't kept. Removing the game's last library entry removes what was kept for it, along with anything kept for a Steam listing no game in your library is linked to any more. Trailers aren't kept: they stream from Steam, and what the viewer held of them while playing is cleared when you close it (or, if TrayTrigger closed while one played, when it next starts).
- The pictures come from Steam's own image servers, the same ones the posters and banners come from. A trailer's page is written beside them, with the small open-source player that plays it (hls.js) and its licence; the page is removed when the viewer closes (when it opened in your browser, once it's a day old: the next time a trailer opens there, or TrayTrigger starts).

## The Overview

On the left: the synopsis, the **Your PC** card, and the three newest Steam news posts (with a PATCH tag on patch notes and a link to the rest).

### Your PC

One card for whether this PC suits the game. Every line takes the same marks: a green tick when it's fine, the amber alert when it isn't, and a grey dash where TrayTrigger doesn't judge.

- **PC Checks** - a line each for Stutter Check and Gaming Check, from their last run on the System page's PC Checks tab. A check that found something names up to three of its findings. **Open PC Checks** closes Game Details and opens that tab. Before the checks have run, **Run PC Checks** runs them. These lines are the same on every game.
- **This Game's Requirements** - Steam's list one line per part: OS, Processor, Memory, Graphics, DirectX, Network, Storage and Sound card, with any notes underneath. **Minimum** or **Recommended** picks the list. Under each line, "Yours" shows this PC's part: your Windows, processor and core count, the memory installed, the graphics card games use and its memory, the newest DirectX that card runs, whether you're on the internet, and your default playback device.
- **A tick** means your PC has at least what the line asks for: memory, video memory, DirectX and Windows, and a processor or graphics card clearly ahead of the ones the game names. **Network** gets a tick when Windows says this PC is on the internet (the same answer as the taskbar's network icon; TrayTrigger sends nothing to check), and the amber alert when it isn't. **Sound card** gets a tick when Windows has a playback device. **The amber alert** means it is sure to fall short: less memory or video memory, a graphics card without the DirectX version asked for (a card that runs DirectX 12 at all counts as DirectX 12), or Windows 10 where the line asks for Windows 11 only.
- **The processor and graphics card** are compared by broad performance tiers kept inside TrayTrigger (nothing is looked up online). Yours gets a tick when it is a clear step ahead of the strongest part the line names, when the game names yours, or when it is a newer generation of the same line (an i5-7600K where the game asks for an i5-6600K). A line naming no model, like "Quad-core 3.0 GHz" or "Intel Core i5", counts as a floor your processor beats when it is from about 2015 or later. Anything closer gets a **grey dash** with the reason under it: "Too close to call", a model TrayTrigger doesn't know, or a laptop, whose chips run well below the desktop ones of the same name. It never gives the amber alert for a processor or card, only for video memory that is short. Many games also run fine below their minimum.
- **Storage** shows the drive the game is installed on, for example "D: · hard drive · 12 GB free", with the amber alert when it's on a hard drive, nearly full, failing or logging drive errors, the same drive checks as PC Checks. A game its launcher says isn't installed shows the free space on your roomiest drive instead. A game with no requirements from Steam shows its drive on a line of its own.

A check you turned off on the PC Checks tab doesn't count here either.

**The pill** under the game's name sums up the card: "No PC issues found" with a green tick, "2 PC issues" in amber, or "PC checks not run". It counts the amber lines, with the requirements always counted from the minimum list. Click it to bring the card on screen.

Your PC's parts are read on this PC and never sent anywhere: the hardware once per run, the free space, internet connection and playback device each time you open Game Details. A game whose Steam text has no lines the card recognizes shows that text as it is.

On the right, in this order:

- **Details** starts with the scores and the ESRB age rating as badges, with what the rating is for under them (from Steam; point at the rating for all of it). Then the developer and publisher (one row when they are the same company), when it was **Released**, and **On disk**: how big the game is and the drive it is installed on. Below a line are the tags Steam's players use most for the game (up to five, leaving out any the genres or play modes already say), with the store's features (play modes such as Single-player, HDR and anti-cheat) on one line under them, then the links: the Steam Store page, PCGamingWiki, SteamDB and the developer's website, each only when the game has one. The size on disk is counted on this PC from the game's own folder, once in the background for the Library's Size on Disk sort or when the page opens, and counted again after you play the game or once a week. It is left out when the folder cannot be found or is too big to be one game; nothing is sent anywhere. The links open in your browser.
- **Your Setup** is one card with a row for each area TrayTrigger changes for the game: Performance (always), DLSS while TrayTrigger holds an override, and Display and sound, Scripts and Launch when something is set for the game. Each row says what it is doing now and has a button (**Edit Performance**, **Edit Scripts** ...) that opens the settings for it, scrolled to the right card and outlined. Anything not listed is at its default: an area left alone has no row, and its tab on Settings is still there. The rows read the game as it is saved.
- **Last Session** is the game's most recent session as Activity & History wrote it, kept to three lines (when it ran, the profile, and that everything was put back). **See This Game in Activity** closes the page and opens Activity & History with the game's name in the filter box, so the list shows just this game; **See It in Play Stats**, under it, opens Play Stats on this game. For a game with no session on record, the card says why instead: it hasn't been played from TrayTrigger yet, or Activity & History no longer has that session (it keeps the last 90 days unless you changed its **Keep** setting).

The text on the Overview can come from one of two sources. Which one, and how fresh it is, are on the About card: its **Steam** or **RAWG** menu switches the source (RAWG only with a key), refreshes the info now, changes which listing the game is matched to, and opens this help.

## Steam

Used for any game linked to a Steam App ID. Steam is the richer source: it alone has the review summary, player tags, PC requirements and patch notes. The age rating comes from Steam, or from RAWG while RAWG is selected; it is the US ESRB rating, and a game without one shows none rather than a guess. Tags and ratings saved before this version are added in the background, about 50 games in one request. Games from GOG, EA, Epic, Ubisoft, Battle.net, Rockstar and Amazon are often on Steam too, so they get Steam info even though they launch through their own client.

## RAWG

RAWG (rawg.io) is a community games database that covers titles Steam doesn't list: Game Pass exclusives, Epic exclusives, Battle.net games such as Hearthstone and StarCraft II, Roblox, Fortnite, console ports and many indies. When enabled, it supplies developer, publisher, release date, synopsis, genres, play modes, Metacritic, an ESRB rating, RAWG's own community rating, and a link to the game's rawg.io page: "Data from RAWG" under the text, and Open the RAWG Page in the details window's ... menu.

- Paste a free API key into the RAWG box in Settings > Library & Art, or in the Welcome when TrayTrigger first opens. Pasting it switches "Use RAWG for non-Steam game info" on. See SteamGridDB and RAWG keys.
- Until RAWG is enabled, the menu says RAWG needs a key, and every game shows Steam.

## The Steam | RAWG switch

With RAWG enabled, the menu beside **About the Game** (it shows the source in use, Steam or RAWG) switches between the two.

- Games with no Steam App ID open on RAWG automatically. Games with one open on Steam.
- Pick the other one in the menu to switch. The choice is remembered for that game and used the next time you open its details.
- The text fields, play-mode chips and score badges follow the selected source, and so do the store links: Steam Store Page and Open the Steam Store Page while Steam is selected, Open the RAWG Page (the game's rawg.io page) while RAWG is selected. Steam-only sections (review summary, PC requirements, news) hide while RAWG is selected.
- Cover art and sorting never change with the switch.

## PCGamingWiki

The **PCGamingWiki** link in the Details card (and the ... menu) opens the game's page on pcgamingwiki.com, where the PC fixes are: ultrawide and FOV support, frame cap and save game location. A Steam game opens its page directly; any other game opens the wiki's search for its name, which lands on the page when the title matches. It shows for every game and does not follow the Steam | RAWG switch. The button itself downloads nothing: the link opens in your browser.

## The HDR available tag

When Steam lists a game as **HDR available**, its details show that tag after the play modes. It helps with the game's HDR choice in its Performance settings: a game with HDR of its own wants HDR on, and Auto HDR is for games without it. The tag comes from the developer's Steam store page, so a game without it may still have HDR; RAWG has no such flag, so games shown from RAWG never have it. Details downloaded before this tag existed show it after their next refresh.

## The anti-cheat tag

After you launch a game, its details window shows an **Anti-cheat: Name** tag beside the play-mode tags when TrayTrigger saw an anti-cheat service run with it (Easy Anti-Cheat, BattlEye, Riot Vanguard, RICOCHET and the like), and the game's row in Activity & History says the same. The tag is there so you know which games not to expect tools like Suspend to work with. It comes from the game's last launch, so a game you have not launched since this was added has none yet.

## What RAWG adds to the library

- Category. When "Automatically categorize games from store genres" is on, a game Steam cannot categorize gets RAWG's main genre instead: one with no Steam listing, one whose Steam page has been delisted, or one whose Steam page lists no genre. This only fills a game that is still Uncategorized; a category you set yourself is never overwritten. A new RAWG key runs this pass over the library as soon as it checks out.
- Background enrichment. Games with no Steam App ID are matched to RAWG in the background, the same pass that matches Steam games, so categories fill in without opening each game. Right-click > Refresh Poster & Game Info re-fetches a game's RAWG entry.
- Poster art. RAWG's official title is used as the SteamGridDB search term for games with no Steam poster, which finds art the scanner's folder name often misses.
- Ambient art. While RAWG is selected, its screenshot is the blurred backdrop behind the poster, and stands in for a game that has no poster at all. It is never saved as the poster.

## Matching and Change Match

Both sources are searched by the game's name, and the result whose title is closest to that name is kept, subject to the confidence threshold in Settings. The match is remembered so later opens skip the search.

- The title is the game's name as your Library shows it, not the store's spelling. About the Game and the Details card show which Steam listing or RAWG entry the game matched; point at "Change Match" to see the Steam App ID it used.
- If it matched the wrong game, or nothing was found, click "Change Match", search by title, and pick the right entry. The pick is remembered for the game.
- Changing the Steam match sets the game's Steam App ID, so its title details, genre and poster art follow the new listing. This is the same as Change Match... in Edit Game's Online Match card. How the game launches does not change.
- Changing the RAWG match updates the RAWG text and, if the game is still Uncategorized, its category.

## How fresh the info is

Both sources are saved to disk beside the poster cache, so Game Details opens instantly and works offline. The line above "About the Game" shows when the copy on screen was last fetched, with a Refresh link that fetches it again right away.

- Settings > Library & Art > "Refresh game info" sets how old a saved copy may get before the window quietly fetches a new one in the background. The default is every 3 days. "Never" leaves it to you.
- Steam news, review counts and RAWG ratings change over time, so a longer interval means fewer requests and slightly older numbers. Text, genres and art rarely change.
- If a background refresh fails (offline, quota, bad key) the saved copy stays on screen.
- Right-click > Refresh Poster & Game Info and Change Match always fetch fresh info.
- "Clear Cached Game Info" under the setting forgets every game's saved details. Posters and banners are kept.
- Removing a game from the library also deletes its saved details, poster and icon once the ten-second undo has passed, or straight away if you dismiss its message. Anything another game in the library still uses, such as a second entry for the same Steam game, is kept.

> RAWG needs a free API key from rawg.io/apidocs. The key is stored encrypted in your settings file and only sent to RAWG. RAWG's terms require the "Data from RAWG" link shown under the synopsis whenever their data is on screen.
