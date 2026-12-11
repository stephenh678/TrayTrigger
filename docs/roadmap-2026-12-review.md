# Roadmap review, December 2026

Written 2026-12-06 from a read of 15 recent game launchers on GitHub, and a second look at everything the
earlier roadmap (`docs/roadmap.md`, 2026-10-23) skipped, closed or held. **Options to review, not decisions.**
Nothing here is scheduled, and nothing moves off the declined list: `docs/roadmap.md` keeps its record, and an
item is only re-opened when the owner says "go".

How the research was done: README and release notes of each launcher, read on GitHub; not their code. The claims
are therefore what each project says about itself. Heronite is GPL-3.0, Irori and others have their own licences:
**ideas only, no code or wording copied.**

## Rules that still hold

- Proven benefits only; no performance numbers (FPS, 1% lows, "faster"); report, don't tweak, unless proven.
- Nothing interrupts a game, and anything left changed is put back.
- Source-agnostic: no crack, NoDVD, release-group or repack handling.
- Easy on, easy off: the control is the status. New settings are checkboxes with their grey text.
- Every outbound host is listed in README's "phone home" FAQ and SECURITY.md in the same work.
- Every change updates its Help page in the same work; the CHANGELOG and WhatsNew are written for players.

## The 15 launchers reviewed

| Launcher | Link | What it is |
|---|---|---|
| Heronite | https://github.com/RafaelGoulartB/Heronite | Rust, Windows and Linux; the most complete; Playnite import, status groups, Year in Review, Quick launcher |
| Irori | https://github.com/irori-app/irori | Rust, 19 languages; Ctrl+K search plus a global Quick Launcher |
| Efxlve Launcher | https://github.com/efxlve/efxlve_launcher | Overlay, achievements, cloud saves, Discord presence |
| Cove | https://github.com/bjoernhar10/Cove-Launcher | Status and notes per game, "what should I play?", controller glyphs |
| Gjallarhorn | https://github.com/KaeghanG/gjallarhorn | Couch mode, owned-not-installed, screenshots shelf, per-game GPU use |
| Universe | https://github.com/ilyasturki/universe | Linux, controller-first, HOME menu over a running game |
| Arcade | https://github.com/N4ssD/Arcade | Tauri; Surprise me, library check, break reminders |
| LUDARYX | https://github.com/gustavosdus/LUDARYX | Duplicates and main version, TV mode |
| Game Hub | https://github.com/AbyssalKaz/GameHub | Real disk sizes, search filters such as `size:>30gb` |
| Nemeton | https://github.com/megara-arevaco/nemeton | Save backups (Ludusavi manifest), achievements |
| Vitra | https://github.com/MindlZ/Vitra | Programs tab, Discord presence, controller throughout |
| Tokoru | https://github.com/drrakendu78/tokoru-launcher | 12-month heatmap, push to Steam as shortcuts |
| Igrolit | https://github.com/Do1qwr/igrolit | Needs its own server and accounts; nothing to take |
| DeckLauncher | https://github.com/dupreys/DeckLauncher | Big Picture look, Xbox Full Screen Experience bridge |
| Exodus Hub | https://github.com/henriquearsenio/exodus-hub | Closed source; emulator presets, power menu, on-screen keyboard |

Not reviewed on purpose: a run of high-star "bring your own game" port and launcher repos that look like lures, and
a launcher aimed at F95Zone/DLsite content (against the source-agnostic rule).

## Part A. New options from the review

Size: **S** a day or less, **M** a few days, **L** a week or more. "Seen in" names the launchers that have it.

| # | Option | Size | Seen in | Notes |
|---|---|---|---|---|
| A1 | **Quick launcher hotkey**: a global hotkey that opens Search everything (Ctrl+K) from anywhere, even from the tray | S | Irori, Heronite | TrayTrigger already has global hotkeys; this is one more, with the box focused. Easy off: blank hotkey. |
| A2 | **Pick for me**: a button in Ctrl+K and the tray menu that picks a game; pool is on screen, installed, never played, favourites, or a category | S | Heronite, Irori, Cove, Arcade | No new data. |
| A3 | **Library export** to CSV or JSON | S | Heronite (extension) | Local, no outbound calls; doubles as a readable backup. |
| A4 | **Couch bundle** for the full-screen Library: a Power menu (Sleep, Restart, Shut Down, Exit Full Screen); Windows' touch keyboard for the search box; on-screen button glyphs that follow the controller (A or ✕); optional switch to full screen when a controller connects | M | DeckLauncher, Exodus Hub, Cove, Gjallarhorn, Heronite, Irori | The strongest consensus. Do as one piece. The touch keyboard needs a test on a plain desktop PC. |
| A5 | **Per-game status and notes**: Want to play, Playing, Finished, Abandoned, plus a notes box; Backlog becomes a saved filter | M | Cove, Heronite | Nothing like it today. Notes must go in backups and Activity as appropriate. |
| A6 | **Import from Playnite** (library, playtime, favourites, collections) | M | Heronite, Cove | The adoption feature for switchers. Check Playnite's data format first. Heroic and GOG Galaxy could follow. |
| A7 | **Hidden games PIN** | S | Heronite | Works by mouse, keyboard and controller. |
| A8 | **Filters from data TrayTrigger already has or can read**: age rating, play modes (co-op), Steam player tags | M | Heronite, Gjallarhorn | RAWG already supplies ESRB and play modes; tags need Steam's store data. |
| A9 | **One card for the same game in several stores** with a chosen copy for Play and per-copy playtime; folds in a "library check" for duplicates | L | Heronite, LUDARYX, Arcade, Cove | Biggest data-model change in the list. |
| A10 | **Launch-failure hint**: when a game closes right after starting, say why and offer the fix | M | Heronite, Cove | Needs a look at what TrayTrigger already knows from its launch log and exit codes. |
| A11 | **Year in Review and a 12-month play heatmap** on Play Stats | M | Heronite, Tokoru | Local, no performance numbers. Optional share card. |
| A12 | **HowLongToBeat** on Game Details | S-M | Heronite, Tokoru | New outbound host: README and SECURITY.md in the same work. |
| A13 | **A shelf of your own screenshots and clips** per game (Game Bar, NVIDIA) | M | Gjallarhorn, Cove | Matching a capture to a game is the hard part. |
| A14 | **Owned but not installed** on the Steam tab, from the public profile | M | Gjallarhorn, DeckLauncher, Heronite | Steam only; no password. Epic, GOG and EA need sign-ins, so they are out. |
| A15 | **Play-time reminder** (a gentle "you have played 3 hours") | S | Arcade | Opt-in, off by default. |
| A16 | **Register as the Windows 11 Xbox Full Screen Experience home app** | L | DeckLauncher | Needs an MSIX bridge, a certificate and admin; releases are unsigned (SignPath rejected). Blocked on signing. |
| A17 | **Push games to Steam as non-Steam shortcuts** | M | Tokoru | Niche; for Steam Deck-style setups. |

### Not recommended (outside TrayTrigger's job)

Store sign-in and download managers (Epic, GOG, Amazon installs), an add-on or extension system, a mod store,
Steam friends and chat, Steam Workshop, Wine and Proton, a sandbox, ReShade/RenoDX management, translations into
other languages, a Wi-Fi/Bluetooth/volume panel, and cloud sync of the library. Each is large or off-purpose.

## Part B. Earlier skipped, closed or held: a second look

"Original reason" is from `docs/roadmap.md` and the owner's decisions. "Lean" is a suggestion, to be argued with.

| # | Item | Original reason | What is different now | Lean |
|---|---|---|---|---|
| B1 | **Dock and handheld scenes** (item 9, skipped): on an external display or the charger, switch display, refresh rate, audio device and power plan, and put them back | Skipped; TDP needs a kernel driver | Per-game display and audio is built with crash-safe put-back; full-screen Library and controller support exist; 5 of 15 launchers target handhelds | **Revisit.** Best fit for what TrayTrigger already is. Leave TDP out. |
| B2 | **Save backup through Ludusavi** (item 5, skipped): "saves stay out of TrayTrigger" | A decision about scope | 4 of 15 launchers do it (Heronite, Nemeton, Efxlve, Cove); it is the top reason people trust a launcher | **Revisit, optional.** Call Ludusavi after a session, per game, off by default; never write a save engine. Restores are where the risk is. |
| B3 | **Achievements** (declined) | Scope | 8 of 15 show them; Steam's public profile needs no API key | **Smaller version:** Steam-only, read-only tab beside Media, as Media is Steam-only. No unlock notices, no overlay. |
| B4 | **Library tiering** (closed): which games to move off the SSD | Telling SSD from hard drive could not be checked | Size on Disk exists; Game Hub, Heronite and Cove show storage by drive | **Smaller version:** a Storage view by drive and folder using sizes already counted; no SSD claim, no advice. |
| B5 | **Browse online art picker** (held 2026-10-31): SteamGridDB banner/poster picker | Not necessary | DeckLauncher, Game Hub, Heronite all have one | **Revisit small:** a picker inside the existing artwork chooser, explicit filters. |
| B6 | **Game recipes** (item 3, skipped) | A recipe says "Aggressive" with no meaning on another PC | Still true for sharing | **Smaller version:** "Copy settings from another game" on this PC only. Do not revive sharing. |
| B7 | **Rich Presence** (item 8, closed): nobody asked | Thin benefit | Vitra, Efxlve, Irori have it | **Keep closed** unless a player asks; revisit if the request arrives. |
| B8 | **Emulators** (declined) | Scope | 6 of 15 launchers have them (Heronite, Cove, Exodus Hub, Irori, Gjallarhorn, Universe) | **Identity question for the owner.** TrayTrigger tunes Windows per game; an emulator is a game with an exe and a ROM folder. A "ROM folder as a launcher" is the smallest version. Otherwise keep closed. |
| B9 | **In-game overlay** (declined) | Scope, and "nothing interrupts a game" | 5 of 15 launchers have one | **Keep closed.** On Windows it means injecting into a game, which anti-cheat dislikes. |
| B10 | **Controller remapping** (declined) | Scope | Heronite and Irori have it | **Keep closed.** Companion tools already start AntiMicroX or similar with a game; make that easier to find in Help. |
| B11 | **Keep a launcher out of the way** (held 2026-11-29) | Battle.net has its own setting | Gjallarhorn does something like it in couch mode | **Keep held**; revisit only if another launcher keeps popping up. |
| B12 | **HTPC media apps** (held 2026-11-27) | The apps lack controller support | Unchanged | **Keep held.** |
| B13 | **Several launch actions per game** | Scope | Scripts, companion tools and profiles now cover it | **Done in practice.** |
| B14 | **Session stats and A/B benchmarks** (declined: no performance numbers) | Owner's rule | Gjallarhorn charts GPU temperature, power and VRAM per session | **Keep closed.** The rule stands. |
| B15 | **Standby-RAM purger, background-app suspending, network QoS/DNS, I/O and memory priority, more NVIDIA flags, DXVK/dgVoodoo presets** (declined) | No proven benefit | No independent evidence found in this review | **Keep closed.** |
| B16 | **AMD parity** (declined) | Scope | Not examined | Worth a short check: which per-game options exist for NVIDIA only. |
| B17 | **Battery rules and role-based presets** (declined) | Scope | Dock scenes (B1) would carry the charger case | **Fold into B1.** |
| B18 | **Still declined by name**: launch-in command, Steam/GOG wrapper, late attach, closing launchers globally, muting other apps, Clear Shader Cache button, shader pre-compiling | Various | Nothing seen in the 15 launchers argues for them | **Keep closed.** |
| B19 | **Requirements "Meets it"** (dropped), **settings switches** (rejected), **fixed-gap card grids** (rejected) | Taste or no data | Unchanged | **Keep closed.** |

## Suggested order

Built in 2.1.1-beta.1 (2026-12-06), from outside this list: Recent searches, right-click menus on game and tool results, Get in touch on About, and the launcher-window minimize.

1. **2.1.1** (small, all in Search everything's family, with Recent searches already built): A1 Quick launcher
   hotkey, A2 Pick for me, A3 Library export, A7 Hidden games PIN.
2. **2.2.0, the couch release:** A4 couch bundle, B1 dock and handheld scenes, A10 launch-failure hint.
3. **2.2.x, keeping track of what you play:** A5 status and notes, A6 Playnite import, A8 filters, A11 Year in Review,
   B4 Storage view.
4. **Later, decide when the time comes:** B2 Ludusavi, B3 Steam achievements, A9 one card across stores, B5 art
   picker, A14 owned-not-installed, B8 emulators.

## Decided 2026-12-07: the couch bundle (A4) goes in 2.1.1

Built ahead of the order above, at the owner's word, after a look at Heronite's console mode (ideas only).

- **Tools first:** a tool can be in more than one category, as a game can (built and committed 2026-12-07).
- **Layout:** keep the full-screen poster grid. No single-row hero layout.
- **Top bar:** the category tabs with LB and RB beside them, a clock (Windows' 12/24-hour format), and a Power
  button beside it, reached with Up. Power offers Sleep, Restart..., Shut Down... (both ask first) and Exit Full
  Screen. Menu keeps opening the game's own menu, as in the Library.
- **Bottom hints:** follow the last input used. A controller shows its own glyphs (Xbox or PlayStation, automatic,
  no setting); a keyboard shows the keys that already exist; a mouse or touch hides the hints. With no controller
  connected only the keyboard hints, or none, ever show.
- **Y is Search:** puts the cursor in the search box and opens Windows' touch keyboard.
- **Controller card** in Settings: whether a controller is connected, and a drawing of what each button does.
- **Settings > Controls tab** (decided 2026-12-07): one tab, after Library & Art, for what you press. Hotkeys (from General), Game and Tool Hotkeys and Keyboard & Mouse (from About > Shortcuts, which is gone), and the Controller card with its on/off checkbox (moved from Library View). It belongs in Settings because the hotkeys are set there and the controller is turned on there.
- **Not now:** a Confirm-button swap (Automatic is enough), switching to full screen when a controller connects
  (later), and tools in full screen. On tools only one thing is fixed: full screen never shows every tool, only a
  chosen few, probably behind an "Apps" button beside Power; how they are chosen is still open.
- **Still out:** the in-game overlay, screenshots or shortcuts read during a game, volume keys, and the controller
  as a mouse on the desktop (B9, B10).

## Questions for the owner

1. Is **B8, emulators**, part of TrayTrigger's identity, or are they another launcher's job?
2. Is **B2, save backup**, still "saves stay out", or would an optional Ludusavi call be acceptable?
3. Should the next beta be the small 2.1.1 set, or go straight to the couch release?
4. **A16** needs code signing; is that worth reopening after SignPath's rejection?
