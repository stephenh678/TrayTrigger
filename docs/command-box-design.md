# Ask TrayTrigger: design and research

Status: **design agreed (2026-12-13), revised the same day**: Ask replaces Search, opens as a panel from a sidebar button, and gains problem phrases, suggestions as you type, context, game facts and learning. Decisions in section 13. Nothing is built.

## 1. In one paragraph

Ask TrayTrigger **replaces Search**. One box, opened from an **Ask** button in the sidebar (the top bar in Fullscreen mode), Ctrl+K, the tray search or Y on a controller, finds games as Search does today and also **understands what you type and acts on it**, like an AI agent, with no AI in it. It covers **everything in TrayTrigger**: every setting, every game and every setting of every game, every tool, every System page tweak, every page and Help topic. It answers questions from TrayTrigger's own records (Play Stats, Activity & History, the hardware readout, each game's details) and understands **problems** ("my game stutters", "sound comes out of my TV"), not only commands. It suggests what you can do as you type, knows which game you mean by "this", learns your words, always shows what it is about to do, asks before anything that changes a game or Windows, can undo what it did, and says plainly when it doesn't understand. It is instant, offline, free and private, and a guard test keeps it from ever missing a setting added later.

What makes it the best of its kind is not one feature but the combination: **it knows what it changed on your PC and can prove it put it back**, it never acts on a misunderstanding, and it costs nothing to run.

## 2. What already exists, and where TrayTrigger is different

| Product | What it is | How it understands you | Cost to the PC | What it can't do that we would |
|---|---|---|---|---|
| NVIDIA G-Assist | Assistant in the NVIDIA App: GPU settings, game settings, diagnostics, peripherals, plugins | On-device language model | Needs an RTX card with 6 GB+ VRAM; uses 4.5-6 GB of free VRAM while answering, 7 GB on disk (10 GB with voice) | Knows nothing about your launches, what was changed and put back, or games outside NVIDIA's list; NVIDIA-only |
| Xbox Gaming Copilot | Game Bar widget: game tips, your Xbox account, achievements, play history | Cloud AI (Copilot), with screenshots in voice mode | Online, Microsoft account, 18+ | Doesn't change anything on your PC; answers can be wrong |
| Windows Settings agent | Type "my mouse pointer is too small" in Settings search, get the setting with a button | Mu, a 330M-parameter on-device model on the NPU | Copilot+ PCs only | Windows settings only; nothing about games |
| Playnite | Library manager with a keyboard launcher | Search plus `#` for menu commands, `/` for extension searches | None | No plain-language questions, no answers from records, no previews |
| Steam Big Picture, LaunchBox | Fullscreen front ends | Search by name | None | No commands at all |
| Home Assistant Assist | Smart-home voice control | Sentence templates matched locally (hassil), an AI only as a fallback | None for local matching | Not a game launcher; the model for our approach |

What nobody has: **an assistant that knows what it changed on your PC and can prove it put it back.** G-Assist and Copilot answer about the GPU or the game; TrayTrigger answers about *your* sessions from records it already keeps, previews a launch before it happens, and runs on any PC with no download. Home Assistant shows the matching approach works at scale without AI: templates first, fallback when nothing matches.

## 3. Rules it follows

1. **Shows before it does.** Every action appears as a result line saying exactly what will happen. Enter or A runs it.
2. **Three tiers** (section 6): *Do* (app-only, undoable: runs on Enter), *Confirm* (changes a game, Windows or needs admin: a second Enter on a preview card), *Open* (irreversible, secret or security-related: it only opens the place, with the setting outlined, as in-app links already do).
3. **Undo for everything it does.** `undo` reverses the last thing it did, and the result line has an Undo button for ten seconds, like removing a game today.
4. **Never guesses.** Two games that match equally, or wording it half-recognises, gives "Did you mean…?" choices. Nothing runs on a guess.
5. **Answers come with their source.** "From Activity, last night 10:16 PM". It never states a cause it can't see (the Stutter Check rule: detect and point, never diagnose).
6. **Search never gets worse.** Ask *is* the search now, so a game name still shows that game first, Enter still plays it, and results keep up with typing (section 5.3). Anything it doesn't understand is a normal search.
7. **Nothing leaves the PC, nothing is downloaded.** No model, no account, no new host to add to the "phone home" list.
8. **Secrets are never typed into it.** API keys stay on their setting; what you type is remembered in the Ask thread and recent searches, a key must not be.
9. **Same everywhere.** The sidebar button, Ctrl+K, the tray search box and Fullscreen mode (Y, on-screen keyboard) understand the same things; Desktop and Fullscreen look and act the same.
10. **Honest about its reach.** It changes what TrayTrigger can change and put back. It can't change settings inside a game (graphics presets, key bindings), and says so instead of pretending.
11. **Speaks up rarely.** At most one note at a time, only when it is useful (section 5.4), and one setting turns them off.

## 4. How it works (no AI)

```
typed text
  -> normalise        lower case, strip ™®, "turn on" = "enable" = "switch on", numbers and roman numerals, gaming slang
  -> suggest          as each letter is typed: the commands, answers, games and settings that the text so far could become
  -> match phrases    phrasebook templates with slots: "{setting} {on|off}", "hdr {mode} {game}", "how long {game}";
                      problem phrases: "{game} stutters", "sound comes out of {device}"
  -> resolve slots    game and tool names (fuzzy, plus your learned words), settings (from the catalogue), dates; "this", "it" from context
  -> plan             one or more actions, each with a preview line
  -> show             result lines above search; confirm card for Confirm-tier
  -> run + record     through the same code the buttons use; push onto the undo stack; note in Activity
  -> remember         the subject and last action, for "it", "that", "and doom", "undo"
```

- **The catalogue is the source of truth.** One registry lists every command: its phrases, slots, tier, preview text, run and undo. Settings commands are generated from the same metadata as the Settings page (label, card, binding), so a renamed setting renames its command.
- **Phrasebook.** Templates in the style of Home Assistant's hassil: alternatives `(turn|switch) on`, optional words `[the]`, slots `{game}`. Kept as data, tested as data.
- **Game and tool names.** Exact, then starts-with, then word initials with digits and roman numerals (`rdr2` = Red Dead Redemption 2, `ds2` = Darksiders II), then the part before a colon (`doom` = DOOM: The Dark Ages), then a small typo allowance (Damerau-Levenshtein 1 for names over 5 letters). Ties and near-ties (Outer Wilds and The Outer Worlds) always go to "Did you mean…?", never a pick; play history only orders the choices, most recently played first.
- **Dates.** A small hand-written parser for the handful TrayTrigger needs: today, yesterday, last night, this/last week, month, year, a month's name, "on Dec 9", "since Monday". Microsoft.Recognizers.Text does this in every language but is a large dependency for an English-only app.
- **Conversation memory.** The last subject (game, tool, setting, period) and the last action. `and doom?` repeats the last command for another game; `undo` pops the stack; `play it` uses the subject. The thread lasts until TrayTrigger closes, so `undo` still works after the panel is closed and opened again.
- **Suggestions as you type** (the piece that makes it feel intelligent). Every catalogue entry, game, tool, setting and Help topic is indexed by its phrases; each keystroke shows the best few things the text could become, with the rest of the words filled in grey. `hd` offers "HDR on for DOOM", "HDR off for…", "Is HDR on?", "How HDR per game works". People pick instead of guessing wording, so the phrasebook's limits rarely show.
- **Context.** "This game", "it" and an unnamed game mean, in order: the game whose page is open, the picked game in Showcase, the selected game, the game running. A label above the box always shows it ("This game: The Witcher 3"), and a subject carried over from the thread ("and doom?", "play it") expires after 5 minutes without use, so a follow-up hours later can't change the wrong game. Undo is not affected by the expiry. "This page" and "here" mean the open page. Whether a controller is in use decides which hints and chips show.
- **Learning, on the PC only.** Picking "Did you mean Red Dead Redemption 2?" after typing `red` teaches that `red` means that game for you. Commands you use often rise in suggestions. Details, safeguards and how TrayTrigger improves for everyone: section 4a.
- **Gaming words.** A synonym list maintained as data: fps cap = frame cap, vsync and g-sync = variable refresh, overlay, ultrawide, "big picture" = Fullscreen mode, "boost" = performance profile, and so on.
- **Optional matching model later.** Section 4b. Not needed for anything else in this document.

## 4a. Learning

**On each PC, automatically.** When Ask doesn't understand what you typed and you then pick what you meant (from the suggestions or "Did you mean…?"), it saves that pairing: your wording and the command. Next time the same wording goes straight to it. This is remembering examples, not training: each pairing is one more example to match against, learned instantly and at no cost. With the matching model (4b), a saved example also covers similar wording ("frames jumping around" after learning "my frames are all over the place").

Safeguards:
- It learns only when you went ahead with the choice and didn't Undo it within the Undo window.
- Learned wording only *suggests* or runs Do-tier commands. Confirm-tier commands still show their preview card, however confident the match; Open-tier ones still only open the place.
- Settings lists everything learned (wording, what it means, when), with Remove and Clear all. Learned wording is stored beside settings, included in backups, and never sent.
- Learned wording for a game that is removed from the library is dropped with it.

**For everyone, by hand and with consent.** Nothing is collected. A user who turns on the record of missed phrasings (decision 4) can review it and send it through Feedback, like a bug report. Good phrasings go into the phrasebook (and the model's examples, if there is one), and every user gets them in the next update.

## 4b. Optional matching model

If Ask ever needs to understand wording the phrasebook can't, the step is a small **sentence-matching model**, not a chat model: something like all-MiniLM-L6-v2 (about 23 million parameters, about a 90 MB file, Apache 2.0), run with ONNX Runtime on the CPU in a few milliseconds. It turns wording into a meaning fingerprint and finds the nearest catalogue phrase or learned example. It can only pick from the catalogue, so it can't make anything up, and the existing resolver still fills in the game, setting or date.

- **Optional, off by default.** A Settings option ("Understand more ways of asking") downloads it when turned on, so TrayTrigger's installer (about 53 MB today) doesn't double. Ask works fully without it.
- **Only when needed.** It runs only when the phrasebook finds no match.
- **Decided from evidence.** Ship stages 1-3 without it. If the opt-in records of missed phrasings show many reasonable wordings Ask should have understood, it earns its place; if misses are mostly typos or things TrayTrigger can't do, adding phrases is cheaper and better.
- **Not planned:** a chat model (Qwen, Phi, Llama: 0.4-2.5 GB, 1-3 GB of memory while loaded, can pick the wrong command confidently), training a TrayTrigger model as Microsoft did with Mu (best fit, but retrained and retested whenever commands change), or Windows' Phi Silica (Copilot+ PCs only).
- A download host for the model would be added to the README "phone home" list and SECURITY.md with it.

## 5. Where it appears and how it looks

### 5.1 Opening it

| Place | How |
|---|---|
| Desktop mode | An **Ask** button in the sidebar's bottom group, above search and power, with the app's own hover and focus ring; filled while the panel is open. Ctrl+K opens the same panel. |
| Fullscreen mode | An **Ask** button in the top bar beside search and power; Y opens it with the on-screen keyboard. A to run, B to close. |
| Tray menu | Its search box is Ask: games as today, commands and short answers in the menu; a longer answer opens the panel in the window. |

No floating button: on a PC it would cover the bottom-right poster, the Showcase strip or a dialog's buttons, and a controller can't reach it.

### 5.2 The Ask panel

It slides in from the right, as Game Details does, over whatever page is open. Above the box, the context label shows which game "this" means. It keeps a thread: what you typed, what it answered or did, with each preview's buttons and each Undo still there. Its header reads "Ask TrayTrigger · on this PC, no AI". Under the thread: suggestion chips, then the box. "What can I ask?" opens a page of examples by area.

Suggestion chips when the box is empty (recent searches stay too):
- A game running: Suspend · What's changed? · Put back now · Close game
- Just after a game: Is my PC back to normal? · How long did I play?
- A game picked: Play · Preview · Its profile · Its stats
- Otherwise: Play last game · Stats this week · Stutter Check

### 5.2a The launch preview

`play {game}?` and Preview on a game's menu show a timeline, not a list: three columns, **Before**, **While playing**, **After**, one row per thing that changes (power plan, HDR, cores, DLSS, display, sound device, each app closed or started, each script). Each row shows its value at each step, so "After" matching "Before" shows put-back at a glance. Rows TrayTrigger doesn't put back (a system tweak, a tool left running by choice) say so in the After column. Buttons: Play, Play Without Changes, Edit.

### 5.3 Replacing Search

Ask takes over Search everything (Ctrl+K), the tray search and Fullscreen mode's search. It must keep everything they do today:

- Typing a game or tool name shows it first, instantly; Enter plays or launches it, as now.
- Settings cards, System cards, About, Activity and Play Stats are still found by their words, with the same jump-and-outline when chosen.
- "Show all N games matching…", recent searches (and their setting), right-click on a result, and the library's own filter box are unchanged (the filter box is not replaced: it filters the grid in place).
- Results appear within one frame of a keystroke on a 1,000-game library; a test enforces it.

### 5.4 When it speaks up

At most one note, in the panel and on the button's badge, never a popup:
- After a game: "Everything from The Witcher 3 was put back", or which setting wasn't.
- A new Problem in Activity: the problem and what to do about it.
- A game launched for the first time: "Give it a profile?"

Settings > General has "Ask TrayTrigger notes" to turn them off.

## 6. Coverage: everything in TrayTrigger

Tiers: **Do** = runs on Enter, undoable. **Confirm** = preview card, second Enter. **Open** = opens the place with the setting outlined. Every row also answers "is X on?" / "what is X?" as a read-only answer.

### 6.1 App settings (Settings page)

| Card | Settings | Phrases (examples) | Tier |
|---|---|---|---|
| Window & Tray Icon | Start with Windows; Start minimized to tray; Always show icon in tray (and open Taskbar Settings); Left-click opens the game menu; Show what's new after an update; Remember recent searches | `start with windows off`, `tray icon always on`, `left click menu on` | Do |
| Appearance | Theme; theme background picture; font; text size; reset font; reset text size; import theme; open themes folder; edit theme; delete theme | `theme abyssal`, `font segoe`, `text size 115`, `background picture off` | Do; delete theme = Open |
| Tools | Enable Tools | `tools off` | Do |
| Updates | Check on startup; pre-release (beta) updates; Check for Updates | `betas on`, `check for updates` | Do |
| Launcher Integrations | Find games for each of the ten stores; refresh Steam folders | `epic off`, `find itch games on`, `refresh steam folders` | Do |
| Scan for Games | Scan on startup; notify when a scan finds games; Scan for Games; add scan location; ignore a folder | `scan`, `scan on startup off` | Do; folders = Open (needs a folder picker) |
| Game Titles & Categories | Search official titles online; matching sensitivity; categorize from store genres; add every store genre; show category tabs | `category tabs off`, `matching strict` | Do |
| Art & Info Sources | Use SteamGridDB; use RAWG; refresh interval; refresh all game info; refresh all posters; clear cached info | `refresh all posters`, `rawg off` | Do; API keys = Open; clear cache = Confirm |
| Library View | View mode; vertical posters; details on hover; each poster detail (category, heart, hidden, last played, logo, not installed, playing, playtime, title) | `showcase view`, `list view`, `poster playtime off`, `hover details on` | Do |
| Hotkeys | TrayTrigger's hotkeys; every game's and tool's hotkey | `hotkey for doom`, `what's the suspend hotkey` | Answer; changing one = Open (needs the recorder) |
| Controller | Use a game controller; controller sounds | `controller on/off`, `sounds off` | Do |
| Tray Menu | Search box; Recent section and its size and sort; Favorites section and its size and sort; group by category and sort; Tools in tray and sort; game icons; compact menu | `tray recent 8`, `compact tray on`, `tray icons off` | Do |
| Launching Games | Minimize to tray on launch; keep launchers minimized; launch popup; popup on every launch | `launch popup off`, `keep launchers minimized on` | Do |
| Game Launch Scripts | Enable scripts; default scripts on; default pre/post paths, arguments, wait, timeout, cancel on failure, hidden, as administrator; test, open scripts folder | `scripts off`, `default scripts off`, `open scripts folder` | Do; paths and "as administrator" = Open |
| NVIDIA DLSS | DLSS overlay indicator; Put Back All | `dlss indicator on`, `put back all dlss` | Confirm (admin) |
| Diagnostic Logging | Verbose logging; open log; clear log; open folder; copy diagnostic info; save report | `debug on`, `open log`, `copy diagnostics` | Do; clear log = Confirm |
| Data Storage | Open data folder; open cache folder | `open data folder` | Do |
| Backup & Restore | Include activity; back up now; restore; automatic backups, how often, how many | `back up now`, `auto backup weekly` | Do; restore = Open |
| Reset Settings | Reset to defaults | `reset settings` | Open |
| Activity & History (its own page) | Keep history for; what the bell shows; mark all as read; the All, Problems, Changes and Activity tabs; copy a line or details; show in log | `bell problems only`, `keep history 30 days`, `mark all read`, `show problems` | Do; Clear History = Open |
| Profile for New Games (System) | Default profile for new games | `new games aggressive` | Do |

### 6.2 Games (right-click menu, Game Details, Edit Game)

`{game}` is any game by fuzzy name; `{games}` is several (`doom and witcher`), a category (`all rpg`), a collection (`co-op games`) or the current selection, as select mode does today.

| Area | Commands | Tier |
|---|---|---|
| Play | Play; Play Without Changes; preview (`play witcher?`); play last (`play last`, `continue`); play a random game from a filter (`play something co-op`) | Do (launching is what the user asked) |
| While playing | Suspend/resume; close game; force close; put back settings now; what's changed | Do; force close = Confirm |
| Open | Game Details; its Media, News, Settings tab; Edit Game on any section; open file location; PCGamingWiki; Steam store page; open in Steam; SteamDB; verify game files | Do |
| Library | Favorite/unfavorite; hide/unhide; rename; change category; change collections; create, rename or delete a collection or category; Steam badge instead of Local; create shortcut | Do; rename = Do with Undo; deleting a collection = Confirm |
| Media | Watch a trailer, show screenshots, next and previous, full screen, store page from a trailer; minimum or recommended requirements | `watch witcher trailer`, `witcher screenshots`, `next`, `recommended requirements doom` | Do |
| Performance | Profile Off/Optimized/Aggressive; CPU cores (Auto, all, performance, V-Cache, frequency, first CCD) and delay; HDR and Auto HDR; DLSS Override on/off and preset | Confirm (changes what the next launch does) |
| Display & Sound | Identify monitors; monitor, make main display, resolution, refresh rate, keep mouse on screen, dim other screens; sound output, microphone | Confirm |
| Launch | Launch directly or through the store; close launcher after; run as administrator; arguments; working directory; executable; convert to local game; locate executable | Confirm; paths and executables = Open |
| Artwork and info | Refresh poster and info; look for poster, hero banner or icon again; fetch by Steam ID; use automatic; choose or adjust a picture; change match; Steam App ID; update title/genre/poster from match | Do for refresh and automatic; pictures, match and IDs = Open (need a picker) |
| Scripts | Scripts on; pre/post paths; same script for both; wait, timeout, cancel on failure, hidden, as administrator; skip default scripts | Confirm; paths and as administrator = Open |
| Remove | Remove from Library | Confirm (Undo as today) |
| Batch | Every row above for `{games}` where the batch menu already allows it | Same tiers, one preview listing every game |

### 6.3 Tools

Launch; favorite; show in Fullscreen mode; category; rename; icon; program path, app ID, arguments, working directory; run as administrator; hide window; with games: do nothing, start (unless running), wait before game and seconds, close when game exits, close every copy, open again after; only for collections; open file location; remove. Tiers as for games: launch and favorites Do, with-games behaviour Confirm, paths and icons Open.

### 6.4 System page

| Area | Commands | Tier |
|---|---|---|
| Each of the 23 tweaks | HAGS, mouse acceleration, windowed optimizations, VRR, Auto HDR, sticky keys, MPO, fullscreen optimizations, Game Mode, timer resolution, visual effects, network throttling, Nagle, Delivery Optimization, Game Bar captures, telemetry sweeps, Game Bar overlay, drivers from Windows Update, foreground boost, Ultimate plan, NVIDIA shader cache, DirectX shader cache; `is hags on`, `hags off` | Confirm, with the tweak's own trade-off line and admin/restart notes on the card. **Core Isolation / Memory Integrity = Open**: it is a security feature |
| Performance Preset | Apply; Put Back; restore point first | Confirm |
| Stutter Check | Run; copy results; each "Fix it" | Run = Do; Fix it = Confirm |
| Performance Profiles | Each Optimized/Aggressive tweak on/off | Confirm |
| Hardware | Answers: CPU, cores, GPU, VRAM, driver version, memory, drives, displays, HDR support, PCIe link; refresh; get driver | Answer / Do |
| Windows tools | Task Manager, Device Manager, DxDiag, Graphics Settings, Startup Apps, Display Settings | Do |

### 6.5 Answers (read-only)

| Source | Questions |
|---|---|
| Play Stats | `stats this week/month/year/all time`; `how long {game}`; `{game} in November`; `most played this month`; `longest streak`; `when did I last play {game}`; `busiest day`; `played yesterday` |
| Library | `how many games`; `games not played in 6 months`; `biggest games`; `{game} size`; `which store is {game} from`; `games with no profile`; `what's {game}'s profile`; `hidden games`; `not installed` |
| Activity & History | `what changed last night`; `what did {game} change`; `is my pc back to normal`; `problems`; `unread`; `what happened with {game}` |
| Now | `what's running`; `is anything suspended`; `what will {game} change` (= preview) |
| Hardware and Windows | `my gpu`, `driver version`, `is hdr on`, `how much memory`, `which tweaks are on` |
| TrayTrigger | `version`, `is there an update`, `what's new`, `where are my backups`, `last backup` |
| Help | `how do I …`, `what is …`: the best Help topic of the 78, opened at the heading |

### 6.6 Navigation and app actions

Open any page, tab or card by name, and every "How … works" Help link (Library, Tools, Play Stats and its Week/Month/Year/All Time and previous/next period, Activity, System and its four tabs, Settings and its seven tabs, About and its tabs, each Help topic); Fullscreen/Desktop mode; Add Game, Add Folder, Add Tool, Browse Start Menu; view modes and sort for Library and Tools; filters (`show co-op`, `show not installed`, `clear filters`); select mode; What's New; website, store, RAWG, itch.io and PCGamingWiki pages; feedback (ask, report, suggest); Star on GitHub; expand or collapse the sidebar; Sleep, Restart, Shut Down (Confirm); Exit TrayTrigger (Confirm).

### 6.6a Problems it understands

The phrases that make it feel like it understands, each mapped to what TrayTrigger already has. It points, it never diagnoses.

| You type | It shows |
|---|---|
| my game stutters / {game} is choppy | Stutter Check (run or last result), that game's profile and its last session from Activity |
| {game} won't start / crashes on launch | Its last launch problem from Activity, Play Without Changes, the anti-cheat note if one is detected, Verify Game Files for Steam |
| sound comes out of my TV / wrong speakers | That game's sound output and microphone settings |
| screen looks washed out / colours look grey | HDR and Auto HDR for that game, and the Help on HDR |
| game opens on the wrong monitor | That game's monitor and "make main display" settings |
| mouse leaves the game window | Keep the mouse on the game's screen |
| my PC is still in performance mode | `is my pc back to normal`, and Put Back Settings Now if a game is running |
| launcher pops up / Steam window in the way | Keep launchers minimized, close launcher after the game |
| Discord / browser running while I play | That game's tools: close for games |
| game is slow / low fps | Its profile and CPU cores, Stutter Check; no performance promises |
| fan is loud / laptop gets hot | Its profile, with a plain note on what a profile changes and that TrayTrigger doesn't control fans |
| notifications pop up while I play / Teams banners over my game | Do Not Disturb While Playing, whether it is on, and its Help |
| controller doesn't work in TrayTrigger | Settings > Controls, the controller diagram |
| where did my game go | Hidden games, not-installed filter, Scan for Games, the ignored folders |

### 6.6b Facts about each game

Answered from what TrayTrigger already fetches for Game Details: Steam's features (controller support, HDR available, achievements, cloud saves, single-player and co-op), Metacritic and review score, developer and release date, install size and drive, requirements beside your PC, the detected anti-cheat, the DLSS version found, playtime and last played.

`does witcher support hdr` · `which games have controller support` · `games with anti-cheat` · `what dlss version is doom on` · `can my pc run {game}` (requirements beside your PC, as Game Details shows) · `co-op games I haven't played`

A game without a Steam listing has fewer facts; the answer says what isn't known instead of guessing.

### 6.7 Left out on purpose

| Not done | Why |
|---|---|
| Typing API keys or passwords | Commands are remembered in recent searches; keys stay on their setting (Open) |
| Reset settings, clear history, delete a theme, restore a backup | Irreversible: Open only |
| Turning off Core Isolation / Memory Integrity | Security feature: Open only |
| Anything not in TrayTrigger (Windows settings at large, settings inside a game, game files, other apps' settings) | TrayTrigger only claims what it can put back; Ask says so when asked |
| Guessing causes ("your stutter is caused by…") | Stutter Check stays diagnostic only |
| Performance numbers ("this will give you 10% more FPS") | No measured-results claims |
| Column widths in list views, window size and placement, "seen this" flags | Layout and internal state, not settings anyone asks for by name; on the guard test's exclusion list |

## 7. The "nothing left out" guarantee

A guard test, like the existing ConsistencyGuardTests and FocusRingGuardTests:

1. Every `CheckBox`, `ComboBox`, `Slider` and command `Button` in SettingsView, SystemView, GameEditPanel, ToolEditDialog and the right-click menus has a catalogue entry, or is on a short, reviewed list of exclusions with a reason.
2. Every `AppSettings` property a user can change has a command.
3. Every Help topic is reachable by `help {topic}`.
4. Every catalogue entry has at least three phrasings in a table-driven phrasing test, and every slot type has typo and initials cases.

A new setting without a command fails the build, so coverage can't drift.

## 8. What TrayTrigger doesn't record yet

| Needed for | Missing today | Small fix |
|---|---|---|
| "What else was running?" | Activity doesn't list other running apps per session | Store up to 10 process names seen at launch (names only, on the PC) |
| "What did the last Stutter Check say?" after a restart | The report lives in memory only | Save the last report to a file |
| `undo` across commands | Each button has its own undo, no shared stack | An undo stack inside the command box only |
| Aliases (`cod`, `bf6`) | No aliases | Initials cover most; learned words (section 4) cover the rest |
| Learned words and favourite commands | Nothing to store them in | A small file beside settings, in backups, listed in Settings with Remove and Clear all (4a) |
| Game facts like HDR or controller support for non-Steam games | Steam features only | The PCGamingWiki facts card built locally in October 2026 (never merged) could supply them, opt-in |
| Speed on large libraries | Search filters lists on each keystroke | A prebuilt index of every phrase, updated when the library changes |

## 9. Honest limits

- It understands the phrasebook and close variants, not anything at all. The real AI assistants understand more and get it wrong more; this understands less and never acts on a misunderstanding. "Did you mean…?" and the fallback to search carry the difference.
- English only, like the app.
- It can't change what lives inside a game: graphics presets, key bindings, in-game HDR sliders.
- Typing with a controller is slow; chips and suggestions carry most of it. Voice input (Windows' own speech recognition, no AI added) is possible later, after testing how well Windows' offline recognition works.
- Phrasings come from what we imagine people type. After the first beta, the phrasings that fell through to search (kept only on the PC, and only if the user turns that on) show what to add.

## 10. Build in stages

Each stage ships on its own. Suggestions as you type and problem phrases are in the first stage, because they are what make it feel intelligent.

1. **Ask replaces Search.** The panel and sidebar button (top bar in Fullscreen mode), Ctrl+K and tray search opening it, everything Search does today, the phrase index, suggestions as you type, the catalogue with Do/Confirm/Open tiers and the undo stack, settings and navigation commands, play/favorite/hide, the first problem phrases, the guard test.
2. **Answers and facts.** Play Stats, library, hardware, game facts (6.6b), Help.
3. **What happened? and Preview.** Activity answers, `is my pc back to normal`, `play {game}?`, the running-apps and Stutter Check additions from section 8, the rest of the problem phrases.
4. **Every setting of every game and tool, and System tweaks.** The Confirm cards for every row in 6.2-6.4, batch included.
5. **Conversation, context, learning and routines.** `it`, `that`, `and …`, chains, "this game", learned words, notes (5.4), built-in routines (`couch time`, `back to desktop`). Your own named routines come later.

## 11. Testing

- The guard test (section 7).
- Table-driven phrasing tests: thousands of input lines to expected commands, including typos, initials, ties and things that must fall through to search.
- Every Do command undone leaves settings.json byte-for-byte as before.
- Confirm cards never run without the second Enter, checked from keyboard and controller.
- Speed: results within one frame of a keystroke on a 1,000-game library.
- Search parity: every search case in today's GlobalSearch and TraySearch tests still passes through Ask.
- A screen reader announces each answer and the suggestion list.
- Beta testers (family first), with the opt-in record of missed phrasings showing what to add.
- The capture recorder films each stage for Help and the site.

## 12. Help pages to write with it

A new Help/general/smart-search.md (what you can type, problems it understands, tiers, undo, learning, notes, privacy), replacing the Search everything part of overview.md, with links from traymenu/overview.md and each page's Help where a command exists. The What's New line and README "Also in the box" when it ships.

## 13. Decisions (2026-12-13)

1. **Name: Ask TrayTrigger.** It has its own name for Help, the site and What's New.
2. **Play needs no confirm.** "play witcher" starts it, like pressing Play; "play witcher?" shows the preview.
3. **System tweaks use the Confirm card,** with the tweak's trade-off, admin and restart notes. Core Isolation / Memory Integrity stays Open only.
4. **Missed phrasings: opt-in, on the PC.** Off by default; when on, kept in a local file the user can read, copy into a bug report or clear. Nothing is sent.
5. **No `--do` on the command line for now.**
6. **Routines: built-in first** (stage 5); your own named routines later.
7. **It replaces Search** (Ctrl+K, tray search, Fullscreen mode's search), keeping everything Search does (5.3).
8. **A sidebar Ask button opens a panel** that slides in from the right and keeps a thread; in Fullscreen mode the button is in the top bar. No floating button. The label is "Ask", not "Ask AI".
9. **It should feel like AI and cover every setting of every game**: problem phrases, suggestions as you type, context, game facts and learning are part of the design, not extras.
10. **From the Gemini review:** a visible context label with a 5-minute expiry for carried-over subjects; the launch preview as a Before / While playing / After timeline; near-ties always ask. Voice input: possibly later.
11. **Learning (4a):** each PC learns its user's wording automatically and privately, with the safeguards listed; TrayTrigger as a whole improves only through phrasings users choose to send, added in updates.
12. **Matching model (4b): optional, off by default,** decided after stages 1-3 from the missed-phrasing records. No chat model.

## Sources

- [NVIDIA G-Assist](https://www.nvidia.com/en-us/software/nvidia-app/g-assist/) and [requirements update, 6 GB VRAM, 40% less memory](https://wccftech.com/nvidia-app-project-g-assist-update-smooth-motion-rtx-40-lower-vram-usage-dlss-overrides/); [G-Assist guide: VRAM and disk needs](https://freakyjolly.com/nvidia-g-assist-guide/); [how its local model and tools work](https://figure.rocks/blog/nvidia-g-assist-is-not-just-a-chatbot-how-its-local-slm-tools-plug-ins-and-mcp-actually-work); [Windows Central test](https://www.windowscentral.com/hardware/cpu-gpu-components/nvidia-project-g-assist-tested)
- [Gaming Copilot on Windows PC](https://news.xbox.com/en-us/2025/09/18/gaming-copilot-xbox-pc-mobile/); [Gaming Copilot page](https://www.xbox.com/en-US/gaming-copilot); [PC Gamer on its answers](https://www.pcgamer.com/software/ai/microsofts-new-gaming-copilot-ai-tool-promises-to-be-your-personal-gaming-sidekick-but-it-mostly-seems-to-do-the-work-of-a-google-search-with-the-potential-for-hallucinations/)
- [Mu and the agent in Windows Settings](https://blogs.windows.com/windowsexperience/2025/06/23/introducing-mu-language-model-and-how-it-enabled-the-agent-in-windows-settings/); [Settings agent requirements](https://learn.microsoft.com/en-us/windows/configuration/settings/agent)
- [Home Assistant intent recognition](https://developers.home-assistant.io/docs/voice/intent-recognition/); [hassil](https://github.com/home-assistant/hassil); [local first, AI fallback](https://jackjourneyman.github.io/Custom_sentences_and_intents_in_Home_Assistant/llm)
- [Playnite keyboard launcher](https://github.com/JosefNemec/PlayniteDocs/blob/main/docs/manual/features/keyboardLauncher.md); [Playnite in PowerToys Command Palette](https://microsoft.github.io/CmdPal-Extensions/extensions/werdscopez7347.playnitecmdpal/)
- [Microsoft: confirmation vs undo](https://learn.microsoft.com/en-us/windows/apps/design/basics/commanding-basics); [Raycast best practices](https://developers.raycast.com/information/best-practices); [Superhuman: building a command palette](https://blog.superhuman.com/how-to-build-a-remarkable-command-palette/)
- [Acronym matching in palettes](https://forum.obsidian.md/t/support-lazy-acronym-style-search-in-command-pallette-and-maybe-quick-switcher/108855); [fzf-style scoring](https://pkg.go.dev/github.com/blitui/blit/internal/fuzzy)
- [Microsoft.Recognizers.Text.DateTime](https://www.nuget.org/packages/Microsoft.Recognizers.Text.DateTime)
- [all-MiniLM-L6-v2](https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2); [ONNX Runtime](https://onnxruntime.ai/)
