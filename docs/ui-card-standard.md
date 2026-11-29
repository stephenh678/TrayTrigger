# Card standard (Settings, System & Performance, About)

One look for every card on these pages. The rules marked *(test)* fail the build when broken
(`TrayTrigger.Tests/CardHeaderTests.cs`, `NoteBarTests.cs`).

## Header band

- Every card starts with a header band (`CardHeaderBand`): an icon (`CardHeaderIcon`), a title
  (`CardHeaderTitle`) and a line under it (`CardHeaderDescription`). *(test)*
- The line says what the card covers, for a player, in a sentence or two. A Help link
  ("How ... works") ends that line.
- The hardware cards on Hardware Specs (Graphics, Displays, Processor, Memory, Storage, Network,
  Windows & Power) have the band with no line: what's in them says what they are. *(test)*
- The old bold `CardTitle` with no band is not used on these pages. *(test)* Edit Game and the
  About page's feature list keep it on purpose.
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
- Sub-headings inside a card (`CardSubLabel`) are Title Case ("What It Lists", "In the Performance
  Preset"), never capitals, with a short "·  explanation" beside them, or a muted line right under
  them when they need more ("Ignored Games"). *(test)*
- Setting labels and checkboxes are sentence case ("Start with Windows", "Show / hide window
  hotkey"): a capital only for the first word, a name (Steam, Windows, Tools) or a badge's own text
  (HIDDEN tag). *(test, Settings)*
- A list of on/off settings of the same kind (the launchers on Launcher Integrations, the tweaks on
  System) is one row each: its name (and logo), its grey description, an On/Off switch on the right,
  a thin line between rows. Not a stack of "Enable X" checkboxes. *(test)*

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
  Folder, New Script..., Open in Editor, Reset to 100%, Open Backups Folder. *(test, Settings)*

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

## Text size

- Clean at 130% text size: run `--test-layout-audit <out.txt> --text-scale 130` (or
  `tools\Audit-Layout.ps1`) after a layout change.
