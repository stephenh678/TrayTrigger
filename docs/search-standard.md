# Search standard (Search everything and Smart Search)

One standard for both searches: what they find, how a choice lands, and how an action looks, so moving from one to
the other changes nothing but the answers. It sits under the card standard (`docs/ui-card-standard.md`), which covers
every page and dialog; where they meet, this follows that one. Agreed 2026-12-16, replacing the separate "Smart Search
reply rules" (2026-12-15).

## Both searches

- **One drawer:** Smart Search's panel, the same look, size and keys for both; the box at the bottom, the results above
  it under group headings, each with its kind's icon (`GlobalSearch.GlyphOf`). *(test: `SearchParityGuardTests`)*
- **The drawer's parts** (agreed 2026-12-19, from the mockups): each result is a bordered row with a chevron
  (`SearchRowTemplate`, a reply's game rows too); above the box, filter chips that are the section headings (agreed 2026-12-19):
  All, then one chip per heading in the results, named as the heading and in its order, with its count, so they add up
  to All and a chip lists exactly the rows under its heading (`SearchDrawer.FillChips`), outlined in the game chip's look
  (`SearchChipButton`), shown only with two headings or more; on one line, those that don't fit behind a last "+N" chip
  that shows them all (All and the chosen chip always kept); under the box the keys as key pills (`SearchDrawer.FillKeys`, Settings' shortcut look). Smart Search adds,
  under the chips, a chip for the game "this game" means and why ("Modern Warfare 4 · Showcase") and one for what
  "it" means, each with an x that forgets it until the panel next opens; and under its title a green shield with
  "Runs on this PC. Answers come only from Help and your own records, never made up."

- **They find the same things:** Smart Search lists every group Search everything does (Games, Notes, Tools, Settings,
  System, About, Help, Activity, Play Stats) after its own lines, from the same code (`GlobalSearch.Find`). A change to
  what Search everything finds is a change to Smart Search too. *(test: `SearchParityGuardTests`)*
- **Help is a page each:** each Help page whose name holds the words is its own line, the one with the words as typed
  first. Search everything lists them under Help; Smart Search lists them as its own Help lines. About's Help Topics
  index is found only by its name. *(test: `GlobalSearchTests`)*
- **A choice lands on the setting:** its page and tab, scrolled to and outlined, on the line with the words as typed
  ("game mode" is Windows Game Mode), from a fresh start as well. *(test: `GlobalSearchTests`, `--test-search-coverage`)*
- **Every word a page shows is searched**, a description built of runs (a tweak's, ending in Learn more) included,
  Learn more itself left out. A plural typed finds the word as written ("logs" finds Diagnostic Logging and Reading
  the log), marked and landed on as found; the words as typed still rank first (`CardSearch.Matches`, `AsFound`).
  Punctuation and spaces between words don't matter there either ("autohdr", "auto-hdr", "vcache").
  *(test: `CardSearchTests`)*
- **Everything a page offers is found:** Smart Search reads every page of cards (Settings, System, About) for its
  switches, choices and buttons, and the page bars with something to do or set (Library's Add Game, Tools' Add Tool and
  view and sort, Activity & History's history and bell, Performance Tweaks' Refresh); a game's settings are its own
  commands, each landing on its setting (script options, the Steam switches and main display included). A button that
  only opens, shows, checks or copies is pressed; one that adds, changes or deletes is shown on its page, outlined.
  What's New is a Help page built from WhatsNew.md, a section per feature, so a feature is found by its note.
  Left out, each for its reason: page tools (filters, sort buttons, Save, Browse, tab buttons), one entry's actions
  (an Activity row, a collection), the steps inside a dialog that is itself found (Edit Theme's Randomize, the pickers'
  Use), and Fullscreen mode's Power menu, which a search box shouldn't reach.
  *(test: `SearchReachabilityGuardTests`, `AskGameSettingLandingTests`, `AskPhraseTableTests`, `WhatsNewHelpTopicTests`;
  before a release `tools/Test-SearchInventory.ps1`, which reads every page, dialog and right-click menu and lists any
  control neither search reaches)*
- **A page with no cards is found by its words:** Play Stats and Activity & History each have a line for the page
  ("activity", "what changed"), as well as Play Stats' games and Activity's entries with the words.
  *(test: `GlobalSearchTests`)*
- **A game or tool is matched the same everywhere it is searched by name:** every word in its name or category, a name
  starting with the first word first, then a name with every word, then the rest (`TraySearch.Match`, used by Search
  everything, Smart Search's list and the tray menu's search). Words are read the same in every box, the Library, Tools
  and Activity filters included (`SearchQuery`): case, accents, punctuation and roman numerals don't matter
  (pokemon, baldurs, spiderman, dark souls 3; a run-together word starts where a word does and stays in one field), one word can be a name's initials (rdr2, gta) as Smart Search reads
  them, and a word of five letters or more one typo off counts only when nothing matches as typed.
  *(test: `TraySearchTests`, `GlobalSearchTests`, `SearchQueryTests`)*
- **Enter presses a button only when it is named** (agreed 2026-12-22): its verb alone ("copy", "report") offers it under
  Did you mean; with what it acts on ("copy diagnostic info") it runs. A label of only common words after the verb
  ("Scan for Games") is named by the verb. *(test: `AskEngineTests.Enter_PressesAButton_OnlyWhenItIsNamed`)*
- **A typo is fixed before both searches the same way** (agreed 2026-12-19, `AskSpelling`, through
  `MainWindow.SpellSearch`): toward TrayTrigger's own words only (games, tools, settings, pages, Help, Smart Search's
  words), never a dictionary. A known word, a word that starts a known one (still being typed), a word of three letters or
  fewer, or with a digit or an apostrophe is never touched; four letters: two swapped; five or more: one typo; two words
  equally close: no guess. The drawer says "Showing results for …" above the results, with a button that searches as
  typed; fixed words that find nothing fall back to the words as typed. Check with `--test-spelling <in.txt> <out.tsv>`.
  *(test: `AskSpellingTests`)*
- **A game's own note is searched as its own group** (agreed 2026-12-19): Notes, after Games, a game whose note or one of
  its journal entries holds every word, once, by the game's name, with where and the words around them in the grey line
  (`Note: “…”`, `Journal, Dec 15: “…”`; `GlobalSearch.NoteSnippet`, `MainWindow.NoteItems`; the ## and - marks left out);
  choosing it opens Game Details on Notes, and it is kept in Recent as its game. The Library's filter box reads notes too,
  and notes' words count as known to the typo fix. Words are read as in every box (accents, punctuation, numerals), and a
  plural finds its singular. *(test: `GameNotesTests`)*
- **One search for Settings, System and About:** those pages have no search box of their own; Search everything and
  Smart Search find their cards, and Ctrl+F there opens the search. Only Library, Tools and Activity have a box, a
  filter, which keeps what has every word somewhere in it, as every search matches (`TraySearch.HasEveryWord`).
  *(test: `SearchTabGuardTests`, `TraySearchTests`)*
- **Every group lists up to ten** (`GlobalSearch.MaxPerGroup`), the same in both searches, since Smart Search lists
  Search everything's groups; the list scrolls. Games add "Show all N games" past ten. *(test: `GlobalSearchTests`)*
- **The tray menu's search** lists games and tools, then one last row that searches everything for the words: Smart
  Search while it is on, else Search everything. With no match it is the only row, so Enter still goes somewhere.
- **Recent picks are one list:** the same five, the same x and Delete, Clear Recent, and Remember recent searches.
- **A game or tool has the same right-click menu** in both. *(test: `SearchResultMenuTests`, `SearchParityGuardTests`)*
- **Actions:** every action is a button. The one Enter takes is the filled one, marked ↵; the others are outlined, in
  the order below. A link only opens Help or a web page (Read in Help, Open Driver Page), as everywhere in TrayTrigger.
  A result row is a result, not an action. *(test: `AskReplyRulesTests`)*

## Smart Search's replies

Every reply follows these rules, so people learn the layout once. `AskReply` (Services/Ask/AskModels.cs) builds them,
`AskPanel.AddReply` draws them, and `AskReplyRulesTests` checks every reply the examples and common questions reach.

1. **Same order every time:** source line, the answer as the title, a short body, one row of actions, then an optional
   grey "Also:" line.
2. **Six source kinds**, in the app's own names (`AskSourceKind`):
   - `From Help · topic`
   - `From your records · page` (Play Stats, Activity & History, Library)
   - `Setting · Page › Card`, or for a game's setting `Setting · GameName › Display`
   - `Game · name`
   - `Page · Page › tool` (System › PC Checks › Stutter Check)
   - `Smart Search` for its own replies (welcome, What can I ask, Which game do you mean, routines, Do you mean)
   - Short news (`AskReply.Status`) has no source: see rule 11.
3. **The title is the answer in words** ("HDR is on"). A question only on a card that asks before acting (a confirm
   card, "Do you mean X?").
4. **Colour:** only a leading Yes or No in the title (green or yellow), and yellow warning lines. Never a whole title.
5. **No links inside sentences.** One row of at most three actions: the Enter action first, then buttons, then a link
   to Help or a web page (see Actions above). The one exception: a game's own note ("notes for witcher") is shown as the
   Notes tab shows it, with its pinned and newest journal entries, its web addresses and paths links (`AskReply.NoteLine`,
   `Views/NoteText.cs`).
6. **Enter opens what the source line names:** Setting → Show Setting, Records/Page → Open *page*, Game → Open Game
   Details, Help → Read in Help (or Show More, rule 10); a list of your games the Library's filters can show → Show in Library (rule 14). Smart Search's own replies have no Enter action. Right after a change (an Undo, or
   `JustDid`) there is none, so a double Enter does nothing. On a confirm card Enter confirms.
7. **Fixed words, in Title Case** as every button in TrayTrigger is: Show Setting, Show in Library, Open *page*, Open Game Details, Read in Help, Show More, Turn On, Turn Off,
   Change, Switch to *choice*, Run *tool*, Play, Undo, Cancel. A few more are allowed where nothing above says it (Play
   Without Changes, Put Back Now, What It Changed, Close Game, Force Close Game, Suspend, Resume, Check for a New Driver,
   Check for Updates, Verify Files, Follow Its Profile); a new one is added to the test's list and here.
8. **A setting acts in Smart Search as it does on its page** (agreed 2026-12-19): named and set as the page shows it
   ("Disable Mouse Acceleration ... is on", never a "Disable" turned round), changed at once with no confirm card and no
   Undo, as the page's switch or list does. **Its card is the same however it is asked** ("power throttling", "is it
   on?", "enable it" while on, "power throttling off"): Show Setting, the page's On/Off switch top right
   (`AskReply.Switch`, the ToggleSwitch look), then Show More when Help has its page (rule 10). A click on the switch
   changes it and draws the card again in its place ("... is now off"), the switch there to flip it back. A card left in the thread reads its setting again when the panel opens or takes focus (`AskSwitch.Read`), so it follows a change made on the page; a command
   with an on or off ("hags off") makes the change on Enter, its reply that same card. Only what isn't a setting and
   its page confirms (force closing or removing a game, a button that adds or deletes) still asks first. A
   choice's card lists its choices, and offers the others as buttons: the one other as its own button, two or more
   behind **Change**, which shows them (Switch to Optimized) in the reply's place; a pick is made at once. A list longer than three (fonts, a
   run of sizes, CPU cores, which depend on the processor) is chosen by typing or on its page. A game's settings
   (profile, HDR, DLSS Override) follow the same rule, and so does a problem a setting fixes ("notifications pop up"
   offers Do Not Disturb's switch). Guarded by `SettingCards_OfferShowSwitchAndHelp_AlikeEveryWay`,
   `GameSettings_OfferTheirChoicesAndHelp`, `GameSettings_ChangeAtOnce_AsTheirPageDoes` and
   `SystemTweaks_ChangeAtOnce_NamedAsOnTheirPage`.
9. **"Also:" items say their kind**, each a button, the kind muted after the name: "Glossary · Help", "Enable HDR ·
   setting". Never in brackets: a name can end in its own ("Enable Auto HDR (profile) · Help").
10. **Help in the chat first, everywhere.** A reply that leads to Help (a setting's card, a problem's advice) offers
    **Show More**, which opens Help's words out in the reply's place; the opened reply has **Read in Help** where Show
    More was, for the Help window. A Help answer ("help hdr", "how does HAGS work") quotes Help: when the quote leaves some
    out, its Enter is **Show More** (`AskReply.EnterInstead`) and Read in Help follows as a link; the opened reply's Enter
    is Read in Help. With nothing left out, Enter is Read in Help. The Help window opens only from Read in Help, and
    every Show More is built by `AskCatalogue.ShowMore`. Guarded by `HelpLinks_AreShowMoreFirst_Everywhere`.
11. **Short news is one grey line** with no card parts and no actions (Undone, Opened, Already undone).
12. **Never words to type for what a button can do.** "Say “check for updates”" is a Check for Updates button; "say
    “profile optimized”" is Change. Words to type are only for what only you can give, such as a game's name ("Which
    game do you mean?"). An empty answer says so once, in its title, with no "0 sessions" under it. Guarded by
    `NoReply_AsksYouToTypeWhatAButtonDoes`.
13. **Every problem's reply offers the Help that covers it**, as Show More, besides its setting or check; when its row
    already has three actions ("doom won't start": Play Without Changes, Verify Files), on its "Also:" line as Help.
    Guarded by `EveryProblem_OffersItsHelp`.

14. **Your games in a list are rows.** A reply that lists your games (co-op, anti-cheat, biggest, not played, no
    profile, hidden) shows each as Search shows a game: its icon, its name and a grey line (the answer's own detail,
    such as its size, else its category), with the same hover and right-click menu; a click opens its Game Details.
    Enter opens the Library, as rule 6 says for a records answer, whatever the count (`AskReply.GameRow`). When every
    condition of the list is one of the Library's Filters (a store feature, no profile, not installed, hidden, never
    played, favorite, rated for kids), Enter is **Show in Library** and opens it showing the same games: All Games
    (Hidden for hidden games), All Collections, an empty filter box and just those ticks, saved like any ticks, with
    the Filters badge and Clear to undo them (`AskReply.ShowInLibrary`). A list with a condition no filter has
    (anti-cheat, size, not played in N months, a description), or with no games, keeps Open Library. Guarded by
    `ListsOfYourGames_AreRowsThatOpenGameDetails` and `ListsThatAreFilters_ShowTheSameGamesInTheLibrary`.

- **Undo** stays until the next reply; a setting has none, its switch or choices change it back (rule 8).
- **Exception:** "What can I ask?" may be long, its examples each a button that types the question into the box.
