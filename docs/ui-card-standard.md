# Card standard (every page and dialog)

One look for every card on Settings, System & Performance, About, Activity & History and Play Stats, and one set of
rules for pages and dialogs as a whole (the 2.1.0 consistency baseline). The rules marked *(test)* fail the build when
broken (`TrayTrigger.Tests/CardHeaderTests.cs`, `ConsistencyGuardTests.cs`, `NoteBarTests.cs`).

## Pages and dialogs

- A page's title and the line under it are `PageTitle` and `PageSubtitle`; a dialog window's title is `DialogTitle`.
  Game Details and Edit Tool have the name large over their picture (a game's banner, a tool's icon) instead. *(test)*
- A page's header has one shape: the title line holds the title (and a count beside it, as on the Library and Tools)
  with the page's action or status on its right; the subtitle runs under them across the width. *(test)*
- A split button (Game Details' Play, the Library's Add Game, Tools' Add Tool) is `SplitAccentHalf` beside
  `SplitAccentDropHalf`: the main half does the usual thing, the ▾ half opens a menu of the other ways, under the
  whole button, and Alt+Down or F4 on the main half opens it too (`SplitButtonMenu`). *(test)*
- A menu a button opens stays inside the window: under the button (above it for a selection bar), lined up with its
  left edge, or its right edge near the window's right (`ButtonMenu.Open`). A popup under a box or a swatch (a page
  search's results, the colour picker) follows the same rule (`ButtonMenu.InsideTheWindow`). A right-click menu opens
  at the mouse. *(test)*
  A message box (`ModernDialog`) has its question in `CardTitle` beside its icon. *(test)*
- A card on a page is `PageCard`: one look and one gap between cards, kept in App.xaml, not copied into a page. *(test)*
- A card in a dialog (Game Details, Edit Game, Edit Tool, the theme editor) is `DialogCard`. *(test)*
- Every checkbox, dropdown and text box has a style (`ModernCheckBox`, `ModernComboBox`, `ModernTextBox` or one based
  on them). App.xaml has no default for them, so one without is drawn as Windows' plain control. *(test)*
- Grey text that wraps, and the line under a dialog's title, is `DescriptionText` (secondary) or `HintText` (muted).
  *(test)* A view's own text style is based on the shared role it extends (`BasedOn`), not a copy of its setters.
- A tag or badge (Playing, Not installed, a count, a status) has `TagPadding`, or `TagPaddingCompact` on a small
  poster. *(test)*
- A divider between rows inside a card is `RowDivider`, in the card's hover shade.
- Where a control sits is the same on every page *(test)*:
  - The title line's right end holds the page's one main action (Add Game, Add Tool) or a status, never a filter, a sort
    or a tab.
  - Under the header are the tabs; under them, on a page with a list, one row: the filter box, the sort, the filter
    button, then the view buttons and Fullscreen mode. A page with no filter box (Play Stats) has the filter button right
    after its tabs.
  - A section's Refresh is at the right end of the section's own line (System).
  - A box that filters is `SearchBox`, with its clear x, in a dialog too.
  - In a dialog's footer the Help link is at the left end; a count sits beside Cancel, and the main button is last.
- Ctrl+Tab steps through the tabs of every page (`PageTabs`, MainWindow.StepsPageTabs), and Ctrl+F goes to the page's
  filter, or opens Search where there is none. *(test)*
- An empty page or list ("No games match", "Nothing to show yet", "Hidden by your filters") is `EmptyStateIcon`,
  `EmptyStateTitle` and `EmptyStateText`, with a button under them when there is something to do. *(test)*
- A big figure in a tile or hero (Hardware Specs' live readings, Play Stats' top game) is `TileValue`; a figure in a
  row of figures is `StatValue`, a size down.
- Every floating panel (flyouts, menus, toasts, the search) casts the one shadow, 16 / 4 / 0.5. *(test)*
- A toast at the bottom of a page is `FloatingToast`, with `FloatingToastIcon` and `FloatingToastText` (one line, cut
  short past 420). A page sets only its Visibility, and its Margin where it doesn't sit 14 above the bottom. *(test)*
- A progress bar is `MeterBar` (how full or busy: Hardware Specs' tiles, a drive, the update download), `LoadingBar`
  (under a message while something loads) or `LoadingBarCompact` (beside a line of text). *(test)*
- A Details List's pinned column header (Library, Tools) is `ListHeaderBar`, whose padding lines each heading up with
  its column. *(test)*
- An icon set from code is a name in `Views/Glyphs.cs`, by its Segoe name, never the character or an escape. *(test)*
- A dialog's footer buttons (the ones Enter and Esc press) are one size, `ButtonPaddingDialog`, as wide as their words
  (no `MinWidth`), 8 apart. *(test)*
- A card's title inside a dialog (Edit Game, Edit Tool, the theme editor, Game Details' Overview) is `CardTitle` in
  Title Case, never a capitals `CardLabel`. A smaller heading inside one of those cards is `CardSubLabel`.
- Text is `Normal` or `SemiBold`; never Bold or Medium. A badge's words are `BadgeText`. *(test)*
- A label ends in "..." only when it opens something in TrayTrigger that asks for more before it acts (a dialog, a
  file picker: Browse..., Save Report..., Change Match...). A button that opens a web page, Windows Settings or another
  page of TrayTrigger has none, and isn't called "Open ..." either when it opens Windows Settings (Graphics Settings,
  Power Settings, Core Isolation Settings; "Open" is for folders, files and web pages) *(test)* (Get Free Key, Display Settings, App Hotkeys), nor does the main half of a split
  button (Add Game, Add Tool). A yes/no confirmation does not ask for more, so Reset to Defaults, Restart, Shut Down, Remove from Library, Delete Collection
  and Delete Theme have none; a window that only shows something (Game Details) has none either.
- A count in a message is a real plural ("1 game", "3 games": `EnglishText.Count`), never "game(s)", and a message
  ends in a full stop, never "!". *(test)*
- A day and time is "Today, 8:00 PM", "Yesterday, 9:12 AM", "Mon, 6:00 PM", "Sep 28, 2025"
  (`ActivityViewModel.FormatWhen`), with a small first letter inside a sentence ("Checked today, 10:31 PM"). *(test)*
- What TrayTrigger undoes is "put back", never "reverted"; the parts of one line are separated by "·"; "•" only starts a
  list's line; spelling is American ("color"). *(test)*
- A mouse-over of one sentence has no full stop; one of several sentences ends each. *(test)*
- A box that narrows the list in front of you says "Filter ..."; "Search ..." looks somewhere else (every page, a store).
- A field's label in Edit Game and Edit Tool is Title Case ("Working Directory", "Sound Output"); a page's status beside
  its title is a sentence ("Saved in real time", "Up to date").
- Steam's number for a game is "Steam App ID" in everything a user reads. *(test)*
- What says an action found nothing fits how it started: a toast when the work ran on its own or in the background
  (Scan for Games: "No new games found."), a message box when the user's own action needs advice to try again
  (dropping a folder with no games in it says to drop the game's own folder).
- A row that says a menu or list is empty is plain words, no brackets ("No games match", "No recently played games").
- An action is a button. A link only opens Help or a web page, with one exception: in your own note on a game (Game
  Details › Notes, `Views/NoteText.cs`, `Views/NoteCardContent.cs`), a path is a link (or, alone on a line, a button) to its folder, since it is where you said to go; it only ever
  opens Explorer, never runs anything (`Services/NoteLinks.cs`). Otherwise: a name or a figure that opens
  something (a game's time played) is plain, with a button beside it or nearby (See It in Play Stats). Search everything
  and Smart Search follow this too, with the rest of their standard in `docs/search-standard.md`.
  *(test: `ConsistencyGuardTests`, `AskReplyRulesTests`)*
- One action has one name everywhere: Select All and Deselect All, Choose... (a picture), Open the PCGamingWiki Page, Check for Updates, Scan for Games, Release Notes, Open the Steam Store Page (in a
  menu or as a button; "Steam Store Page" in Game Details' list of links).

## Where Help links go

- **Pages made of cards** (Settings, System, About): in each card's header line (below).
- **Other pages** (Library, Tools, Activity & History, Play Stats): at the end of the line under the page's title, and
  not repeated in a card or an empty state. *(test)*
- **Edit Game and Edit Tool**: in a line right under each card's title, "·" between several. A card whose links
  depend on what it shows (Cores and HDR) shows a link only with its setting.
- **Inside a flyout or a dialog's footer**: the filter flyout's own link, the status line's while several games or tools are
  selected ("How selecting works", "Changing several tools at once"),
  and every dialog with a Help page: Collections, Change Category, Change Match, Choose Game Executable, Game
  Launchers Found, Add Games from Folder, Scan for Games and Script Test Run. The theme editor, laid out like a page,
  has its link under its title.
- A Help link names what it opens: "How Tools work", "About HDR", "Getting the free keys", never "Learn more"
  (only the tweak and profile rows on System keep their own "Learn more"). One Help page has one "How ..." label
  wherever it is linked. *(test)* An "About ..." label uses the name as the app shows it ("About Display and
  Sound", "About CPU Cores"; "About restore points" for Windows' own feature).
- A link that names one part of a long page opens there: `CommandParameter="general/overview#setting-a-hotkey"`
  opens the page at its "Setting a hotkey" heading. *(test: the heading must exist)*

## Header band

- Every card starts with a header band (`CardHeaderBand`): an icon (`CardHeaderIcon`), a title
  (`CardHeaderTitle`) and a line under it (`CardHeaderDescription`). *(test)*
- The line says what the card covers, for a player, in a sentence or two. A Help link
  ("How ... works") ends that line.
- The hardware cards on Hardware Specs (Graphics, Processor, Motherboard, Memory, Displays, Storage,
  Windows & Power, Network) have the band with no line: what's in them says what they are. *(test)*
- The old bold `CardTitle` with no band is not used on these pages. *(test)* Edit Game and the
  About page's feature list keep it on purpose.
- Those cards say each fact as a labelled row (`SpecRowTemplate`): what it is, its value, and a green tick
  only where the value can be right or wrong. What is wrong is a warning `NoteBar` under the rows, and a
  row Windows gives nothing for is left out.
- Not cards, so no band: the live tiles at the top of Hardware Specs, the loading placeholder,
  About's TrayTrigger banner, and the floating toasts.
- Titles are Title Case.
- The line under the title starts with a sentence; a Help link only ends it. *(test)*
- **Help links live in the header line**, after the sentence, separated by "·" when there are
  several ("How Suspend works", "About the beta channel", "Getting the free keys"). Never under a
  setting or in a row of their own in the card body. *(test, Settings and System)* The exceptions,
  by the owner's choice: each tweak and profile row's own "Learn more" on System, and About CPU
  Cores under the core layout it explains.
- No badges in the header (the ADVANCED badge on Game Launch Scripts was removed). A count or
  status on the right ("9 tweaks · 4 on") is fine.

## Inside a card

- No box inside a card. A list or row that belongs to a setting is indented under it (Steam's
  library folders inside Steam's row on Launcher Integrations); a row of its own is separated by a
  thin line, its buttons on the right (the debug log, Data Storage). *(test)*
- About's tiles (This Install's figures, Key Features' features) are one look, `AboutTile`: a darker box, no outline (an
  outline is a button's), 6 apart, two to a row, what is so on this PC in `StrongText`. They are to read: pointing at one
  says where the thing is or is changed, and an action in a tile is a button of its own. *(test)* Before drawing a new
  tile or box on any page, use the one that page or its other tabs already have.
- Sub-headings inside a card (`CardSubLabel`) are Title Case ("What It Lists", "In the Performance
  Preset"), never capitals, with a short "·  explanation" beside them, or a muted line right under
  them when they need more ("Ignored Games"). *(test)*
- Setting labels and checkboxes are sentence case ("Start with Windows", "Show / hide window
  hotkey"): a capital only for the first word, a name (Steam, Windows, Tools) or a badge's own text
  (HIDDEN tag). *(test, Settings)*
- A list of on/off settings of the same kind (the launchers on Launcher Integrations, the tweaks on
  System) is one row each: its name (and logo), its grey description, an On/Off switch on the right,
  a thin line between rows. Not a stack of "Enable X" checkboxes. *(test)*
- A list in a card (`ItemsControl` with an `ItemsSource`) has an `ItemTemplate`: search reads the rows of a tab
  you haven't opened from that template and the row's data, so every row is found from a fresh start. A setting
  that is a list's rows (a tweak, a profile switch) is given to Smart Search from its data, named by the card the
  page shows. Check a new setting with the dev check `--test-search-coverage` (MainWindow.SearchCoverage.cs). *(test)*

## Capitals, in short

| What | Case | Example |
|---|---|---|
| Card title | Title Case | Game Titles & Categories |
| Sub-heading in a card | Title Case | Scan Locations |
| Setting label, checkbox | Sentence case | Automatically scan on startup |
| Page section label above the cards | Capitals | PERFORMANCE TWEAKS |
| Badge | Capitals | NOT INSTALLED |

## Buttons and settings

- Buttons sit in the card's body, beside what they act on: a result, a count, a setting. Never in
  the header band, and no checkbox or dropdown there either. *(test)*
- A card with one action and nothing else puts the action at the right of a short line saying
  what it does (Reset Settings, Data Storage).
- The grey text under a setting is kept in full; the header line is the summary, the setting text
  is the detail.

## Links and actions

- Link-style text opens Help or a web page and sits in the card's header line ("Get more scripts").
- Anything that does something is a button (`ModernOutlineButton`, Title Case label): Open Scripts
  Folder, New Script..., Open in Editor, Reset to 100%, Open Backups Folder, Copy Details, Refresh, Show All,
  Randomize, the filter's Clear, Game Details' Edit Performance and See It in Play Stats, the launch popup's
  Locate Executable.... Link style is `HelpLinkButton`, a style based on it, or accent-coloured words on a ghost
  button. *(test, every page and dialog)* The other links: a hotkey's name on About, which opens it, and a game's
  time played in Game Details, which opens its Play Stats.

## Notes and warnings

- A note (`NoteBar`, the box with an icon) appears only when something applies: a warning, a
  problem, what Windows answered, a limit of one setting ("NVIDIA GPUs only"). Every note has a
  condition. *(test)* Something true for everyone, all the time, is grey text, not a note (the tray
  icon's drag tip, "System-wide, always on until you put them back").

- A note under a setting is a `NoteBar`, not coloured text: Info for what is so ("NVIDIA GPUs
  only"), Tip for a suggestion, Warning for what may go wrong or didn't work. *(test)*
- Plain warning-coloured text is kept only for badges and two short lines that sit right beside
  what they're about: a hotkey that couldn't be registered (About) and a requirement this PC falls
  short of (Game Details). *(test)*

## When something doesn't work

- A failure reads one way: it starts "Couldn't ..." ("Couldn't create the shortcut."), and a
  message-box title the same ("Couldn't Delete the Theme"). "Can't" is for what isn't possible at
  all ("Can't Use This Picture", "Built-in themes can't be deleted"). Never "Could not", "Failed
  to", "Unable to", "Cannot" or "Something went wrong". *(test)*
- It is in TrayTrigger's own words, never .NET's exception text. The log line beside it keeps the
  exception; the message ends "The log has the details." when there is more there. A network
  failure says "Check your internet connection and try again." *(test)*
- On a page's status line (Library, Tools, System, Settings) a failure is shown with `ShowProblem`,
  so the `StatusLine` style puts it in the problem colour, as Edit Game's footer does. Every status
  line takes that style. *(test)*
- Nothing a person pressed fails silently. A link, folder or Windows page opens through `ShellOpen`,
  which says "Couldn't Open It" when Windows won't open it (pass `quiet: true` only for a first try
  that has a fallback). Other failure lines, such as the update window's, are in the problem colour
  too. Driver and parser text (an NVAPI status, a JSON error) goes to the log, not on screen.
- A name or number that can't be used is said under its box in the `FieldErrorText` style, and the
  dialog stays open with what was typed: "Type a title for the game.", "A Steam App ID is a number,
  like 1245620. ..." Prompts start "Type ...". The style hides itself when empty and a screen reader
  announces the text when it appears (`LiveText.Announce`, which the `StatusLine` style also sets).
  A hotkey box's "already in use" line takes the same style, with an amber foreground for a warning.
  *(test)*
- A status line is a sentence: it ends with a full stop, or "..." while something is running, and a
  game, tool or collection it names is in quotes ("Launched "Hades"."). *(test)*
- A game's store details are its **game info** ("Refresh Poster & Game Info", "Refresh All Game
  Info"), never "metadata". *(test)*
- A message box that refuses something is titled for what happened ("Can't Restore Right Now"),
  not with the action's name.

## Text size

- Clean at 130% text size: run `--test-layout-audit <out.txt> --text-scale 130` (or
  `tools\Audit-Layout.ps1`) after a layout change.
