# Ask TrayTrigger: build notes (2.3.0-beta.1)

Built on `prerelease`, local commits only, on 2026-12-13. Nothing is pushed, tagged or released.
The design is in [command-box-design.md](command-box-design.md); this page covers what was built,
the decisions made without you, what to test, and what's left before it can ship.

## What's in the build

- **Settings › General › Ask TrayTrigger (experimental).** Five checkboxes, all off except learning and notes:
  - Use Smart Search (off; first built as "Use Ask TrayTrigger instead of Search"). While it is off, Search everything, Ctrl+K and the tray search are unchanged.
  - Use Smart Search (off). Both models ship with TrayTrigger; Ask runs only with them ("Getting ready" until loaded), and turns itself off with a note if they are missing or won't load. Ask's options show only while Ask is on.
  - Learn the words I use (on).
  - Ask notes (on).
  - Keep a list of what Ask didn't understand (off).
- **Ways in.**
  - The sidebar's Search button becomes Ask, with a chat glyph, and Ctrl+K opens it.
  - In Fullscreen mode, an Ask button sits beside the search button, and Y opens Ask.
  - The tray menu's search gets a last row, *Ask TrayTrigger: "…"*.
- **The panel** slides in from the right over a dimmed window. It has:
  - the thread of replies, with the box at the bottom;
  - grey completion text (Tab takes it);
  - lines grouped by kind, each saying what Enter does (Enter runs / Asks first / Opens / Shows it / Answer);
  - a context line ("This game: X (picked in the Showcase)" and "it": Y).
- **What it covers.**
  - Search everything's own results, which stay first when the words are just a game's name.
  - About 40 game commands, 4 tool commands, and every checkbox, choice and button on the Settings and System pages, read from the pages with their own labels.
  - System's tweaks and both profiles' switches.
  - Pages, tabs, cards and Help topics.
  - Answers from Play Stats, Activity & History, the library, this PC and Steam details.
  - 13 problem phrasings, the launch preview table, undo, "and doom?", chains, learning and use counts.
- **Safety tiers.**
  - Game and Windows changes show a card and wait for a second Enter.
  - TrayTrigger changes run on Enter and have Undo for 10 s.
  - Buttons other than Open…/Check for…/Copy…/Show…/Test… only open their place.
  - Lines the model suggests always ask first.
- **Matching model.** mdbr-leaf-ir (MongoDB, 2025; quantized ONNX plus its dense layer, 25 MB) runs on ONNX Runtime.
  It replaced all-MiniLM-L6-v2 on 2026-12-14 (trial: `.ask-model/bench/results.md`).
  - Asymmetric: Help's passages, the phrasings and the questions written ahead for them (AskQuestions.Settings.txt and
    the `[> …]` sections) are read ahead of time by snowflake-arctic-embed-m-v1.5, the larger model mdbr is aligned to,
    and ship as `Services/Ask/AskStoredVectors.bin` (256 numbers each, half precision). A user's PC reads what is typed
    (with mdbr's query prefix), the library and Activity. Text not in the file (a learned wording) is read by mdbr.
  - **After Help or a setting label changes, rebuild the file:** put arctic-embed-m-v1.5's `model.onnx` (int8) and
    `vocab.txt` in `.ask-model/arctic-m-v15`, then run the Debug exe with
    `--screenshot-ask-vectors Services\Ask\AskStoredVectors.bin` (about a minute). `AskStoredVectorsTests` fails until it is.
  - Games by description and Activity by meaning (2026-12-14): game texts (name, genres, play modes, Steam short
    description) and Activity lines are read on the PC by mdbr. Games use CSLS: each game's general pull (mean of its top
    10 scores against 30 probe descriptions) is taken off, so a vaguely-described game doesn't come up for everything.
    Games answer only words that describe a game (`DescribesAGame`), never what a game, launcher or the PC does
    (`SaysWhatHappens`, 2026-12-23: "games recompile shaders", "steam not detecting my games"), Activity only questions about the past
    (`AsksAboutThePast`); the 67 held-out questions' first lines were unchanged.
  - Taught wordings: with a game in them they carry over to other games (no model). By meaning only with the command
    model, mdbr-leaf-mt (`AskModel.Commands`, release `ask-model-mt-1`): mdbr-leaf-ir scores opposites alike.
  - Scores are moved onto the scale the cut-offs were set on (`AskModel.ScaleA`/`ScaleShift`), measured on the
    Dec 13 questions: unrelated questions and right answers land where MiniLM's did.
  - It loads while the panel is open and no game runs, and is let go when the panel closes.
  - Files are checked against pinned SHA-256 values.
  - Both ship beside the exe in `Models\ask` and `Models\ask-mt` (installer and portable zip). The release workflow runs
    `tools/Get-AskModels.ps1`, which fetches them from the `ask-model-2` and `ask-model-mt-1` releases into `.ask-model`
    and checks them against AskModel.cs; the publish passes `-p:RequireAskModels=true`, so it fails without them.
  - Load time (2026-12-15, `--screenshot-ask +model`): about 2.1 s on the first open after start (the phrasings are read
    once), then about 70 ms. The panel closes when a game starts, so the models aren't in memory while playing.
- **Docs.** Help › Smart Search (`Help/general/smart-search.md`), CHANGELOG and What's New `## 2.3.0`, THIRD-PARTY-NOTICES, SECURITY.md, and the README's phone-home answer.
- **Tests.**
  - `AskEngineTests`: phrasings, names, dates, tiers, undo, context, learning, chains, and every "what can I ask" example.
  - `AskModelTests`: the real model from `.ask-model`, skipped when the files are absent.
  - The full suite: 3,984 passed.

## Decisions made while you were away

1. **One commit for stages 1 to 5.** The engine, catalogue, answers, problems, preview and conversation share files, so they couldn't be split honestly. The model is its own commit, and these notes and the last fixes are a third.
2. **Settings are read from the pages, not listed by hand.** Every Settings and System checkbox, choice and button becomes a command with its page label. A checkbox is flipped through its automation peer, as a click would, so its handlers and saving run unchanged. A new setting is understood without touching Ask.
3. **Buttons on the pages only open their place by default.** Only buttons whose label starts Open, Check for, Copy, Show or Test are pressed. Everything else (Reset, Delete, Import, Apply Performance Preset…) is outlined on its page instead.
4. **Words shared by many labels don't count.** Examples are "game", "show", "tray", "menu" and "library". "hdr on for this game" no longer offers "…opens the game menu".
5. **No game picked means asking.** "hdr on for this game" with no game picked, selected or running answers "Which game? None is picked" instead of guessing.
6. **Y opens Ask in Fullscreen mode while Ask is on.** The search, sort and views bar stays on its button. In the panel, the controller's Up/Down choose, A runs or presses, and B or Y closes. Typing still needs a keyboard; the welcome card's suggestion buttons and the lines can be used with the pad.
7. **Model thresholds come from measured scores.** Unrelated text scored 0.15–0.25 and near wordings 0.46–0.92. Phrasings with a game slot start about 0.45 by the slot alone. The cut-offs are 0.45, and 0.55 for phrasings with a game. Example measurements:
   - "get rid of rdr2" → "remove {game}" 0.92
   - "the sound is in the wrong place" → speakers problem 0.66
   - "my frames keep hitching" → nothing (0.24): the model doesn't know "hitching".
8. **Exe size.** ONNX Runtime adds about 26 MB to the single-file exe: 179 MB in 2.2.0, 205 MB now. Its native `onnxruntime.dll` (20 MB) is most of that. If that's too much, it could be downloaded with the model instead; that wasn't done. Since 2026-12-18 `onnxruntime.dll` and `onnxruntime_providers_shared.dll` ship beside the exe, not inside it (TrayTrigger.csproj's KeepOnnxRuntimeBesideExe, two lines in setup.iss): bundled, they were unpacked to %TEMP% and loaded only when Smart Search first opened, so a temp cleanup in between let Windows load its own older System32 copy and the models failed. The model load's log line says which onnxruntime.dll was loaded.
9. **Two guard tests were widened**, both with a comment:
   - Sentence case now allows "Ask" and "Search", the features' names.
   - The modes guard skips `Services/Ask/AskText.cs`, whose folding table lists old names people type ("big picture", "couch mode") so they find Fullscreen mode.
10. **Ask's own Settings card is hidden from its Find lines** unless "ask" is typed. Its description holds example questions, so it matched most of them.

## Parity with Search everything

Smart Search (Ask) replaces Search everything while it's on, so anything Search everything does, Smart Search must do too; on top of that it answers, runs commands and learns. A change to Search everything (`Views/GlobalSearchOverlay*`, `Views/GlobalSearch.cs`, `Views/SearchResultMenus.xaml`, `RecentSearches`) lands in Smart Search in the same work.

- Shared, so it can't drift: the results (`RunGlobalSearch`, with its groups and caps), choosing one (`ChooseGlobalHit`), the right-click menus (`SearchResultMenus.xaml`) and the recent picks (`RecentGlobalGroups`, `RememberChoice`).
- One difference on purpose: Smart Search shows Recent only before anything is asked (and again after Clear), so a conversation keeps its room. Search everything has no conversation, so it always shows Recent.
- Guarded by `SearchParityGuardTests`: a new hook on `GlobalSearchOverlay`, a new key its box handles, a new menu, or a new `GlobalHitKind` fails the build's tests until Smart Search has it and the test's list names it.
- What the guard can't see is checked by hand: how a row looks (title, detail, snippet, group heading), a new setting Search honours, and what happens on a pick (focus, closing, kept as recent).

## What to test (publish\bin\TrayTrigger.exe)

The build is a local test build: `publish\bin\TrayTrigger.exe`, version 2.3.0-beta.1, with the model files in `publish\bin\Models\ask`. Your installed TrayTrigger wasn't touched.

1. Close the installed TrayTrigger and start the test exe.
2. Turn the feature on:
   1. Go to Settings › General › Ask TrayTrigger.
   2. Tick Use Smart Search.
   3. Check that the sidebar button now says Ask.
3. Ctrl+K, and try:
   - `rdr2`: the game first, as in Search.
   - `play rdr2`.
   - `play witcher?`: the timeline.
   - `profile aggressive for <game>`: a card, then Enter.
   - `undo`.
   - `controller off` then `undo`.
   - `theme abyssal`.
   - `what did I play this week`.
   - `is my pc back to normal`.
   - `my game stutters`.
   - `hags off`: shows the row.
   - `mouse acceleration off`: a card.
   - `what can I ask`.
4. Pick a game in the Showcase and try `hdr on for this game`. The line under the box names the game.
5. Check learning:
   1. Type something vague.
   2. Pick the second line.
   3. Type the same words again: it comes first.
   4. Check that Settings lists it and Forget works.
6. Try the matching model:
   1. Tick the matching model; the note under it says it's on once Ask has opened.
   2. Try `fire up <game>`, `get rid of the hdr thing` and `show me the settings`.
   3. Check that a suggestion asks first.
7. In Fullscreen mode, press Y. Check that Up/Down/A work in the panel, and that B closes it.
8. In the tray menu's search, type `stats this week`. The Ask row opens the window with it.
9. Finish a game and look for the dot on the Ask button. Opening Ask should have "is my pc back to normal" typed.

## Before it can ship

- **Model releases.** `ask-model-2` (mdbr-leaf-ir) and `ask-model-mt-1` (mdbr-leaf-mt) are the build's source; keep
  them. A new model means a new release, its tag in `tools/Get-AskModels.ps1` and its checksums in AskModel.cs together.
  `ask-model-1` (MiniLM) is no longer used and can be deleted.
- **Decide on the exe size.** See decision 8.
- **No pictures in Help or README yet.** Capture mode `--screenshot-ask <prefix> [+model] "<text>" …` (Debug) makes them, and writes `<prefix>.txt` with every line offered. A text ending in `!` presses Enter only on answer or confirm lines.
- **Not built:**
  - voice input (left for later, as decided);
  - batch commands over `{games}` ("hide all epic games");
  - an "after a game" summary card beyond the dot.
