# Hardware tiers: what TrayTrigger needs

The Your PC card on Game Details will compare this PC's processor and graphics card with a game's requirements from Steam. It needs a small table that puts each common desktop part in a broad performance tier. This page describes that table and the rules for reading it.

The table is in the project (2026-12-21); the comparison that reads it isn't built yet, so processor and graphics rows still show a grey dash. Its test cases are `TrayTrigger.Tests/Data/HardwareTiers.tests.json`.

## The file

`Services/Data/HardwareTiers.json`, UTF-8, bundled inside TrayTrigger and never downloaded.

```json
{
  "version": "2026-12-21",
  "tierBasis": "Average frame rate in games at 1080p and 1440p, from independent reviews.",
  "sources": [
    { "name": "TechPowerUp GPU Database", "url": "https://www.techpowerup.com/gpu-specs/", "checked": "2026-12" }
  ],
  "gpu": [
    { "name": "GeForce RTX 4060", "maker": "nvidia", "tier": 5, "vramGb": [8], "released": 2023,
      "aliases": ["rtx 4060", "geforce rtx 4060"] },
    { "name": "GeForce RTX 3060", "maker": "nvidia", "tier": 4, "vramGb": [8, 12], "released": 2021,
      "aliases": ["rtx 3060", "geforce rtx 3060"] }
  ],
  "cpu": [
    { "name": "Ryzen 7 9800X3D", "maker": "amd", "tier": 6, "released": 2024,
      "aliases": ["ryzen 7 9800x3d"] }
  ]
}
```

| Field | Meaning |
|---|---|
| `name` | The model as its maker writes it, without the brand ("GeForce RTX 4060 Ti", "Core i5-8400", "Ryzen 5 2600"). |
| `maker` | `nvidia`, `amd` or `intel`. |
| `tier` | Graphics cards 0 to 8, processors 0 to 6. Higher is faster. Tier 0 is the older parts and most built-in graphics: below the GTX 750 Ti, and below the Core i5-6600K by a clear step. `tierAnchors` names a part for each tier. |
| `familyFloors` | Top level: a processor family named with no model ("i5", "ryzen 5", "core 2 duo") and the tier it counts as: its oldest desktop chip. |
| `notFasterThan` | Optional: parts of the same line this one is not faster than, despite being newer. Turns off the same-line rule for those pairs. |
| `tierRange` | Optional, for a part that sits between two tiers: `[low, high]`. A requirement is judged at `high`, your part at `low`, so a close call gives a dash either way. |
| `vramGb` | Graphics cards only: every memory size the model was sold with. A model sold in two quite different versions is two entries (RTX 3060 8GB and 12GB, GTX 1060 3GB and 6GB, RTX 3050 6GB and 8GB). |
| `released` | The year. Used only to sort and to spot gaps. |
| `aliases` | Other ways the name is written, in lower case. TrayTrigger strips the brand words itself ("NVIDIA", "AMD", "Intel(R)", "(TM)", "Processor", "8-Core"), so aliases only need the model. |

## The rules for building it

- **Desktop parts only.** Laptop chips are left out on purpose. TrayTrigger never compares them.
- **One entry per model.** Variants are separate entries: Ti, SUPER, XT, XTX, X3D, F, K.
- **Tiers are wide.** Each tier is roughly 30 to 40% faster than the one below. Parts that are close share a tier. Nobody should argue over a few percent.
- **At least two independent sources per part.** For example, TechPowerUp's relative performance and Tom's Hardware's hierarchy, or a large review roundup.
- **When the sources disagree, use the higher tier.** A part placed too high only means fewer ticks. A requirement's part placed too low gives a false tick. For example, the GTX 1080 Ti belongs with the RTX 2080 and 3060 Ti, not with the RTX 3060.
- **Store tier numbers only.** Never copy scores or charts from a source. The tiers are our own judgement, informed by public results.
- **Processors are judged on games.** Use gaming results, not rendering or multi-core benchmarks.

## What to cover

1. The 40 to 50 most common graphics cards and processors in the Steam Hardware Survey.
2. The older parts that games keep listing in their requirements: GTX 750 Ti, 960, 970, 1050 Ti, 1060, 1070, 1080, 1660; RX 470, 570, 580, 5500 XT, 5600 XT; i5-2500K, 3570, 4460, 4590, 6600K, 7600, 8400; i7-4770, 6700, 8700; Ryzen 3 1200, Ryzen 5 1600, 2600, 3600; FX-6300, FX-8350.
3. Everything current: RTX 50 series, RX 9000, Arc B570 and B580, Core Ultra 200S, Ryzen 9000 including X3D.
4. Integrated graphics that requirements mention: Intel HD and UHD at tier 0, Iris Xe and Vega 8 spanning 0 to 1, Radeon 680M and 780M at tier 1.
5. Older parts that requirements still list, at tier 0: GTX 400 to 600, HD 5000 to 7000, GeForce 6000 to 9000, Radeon X-series and HD 2000 to 4000, Core 2, first to third generation Core i3 and i5, Phenom, Athlon 64 and II, FX-4000 to FX-8000.

## How TrayTrigger will use it

- **Graphics card:** a green tick only when yours is at least **one tier above** the requirement **and** has at least the video memory asked for. Amber only when video memory is short. Otherwise a grey dash with its reason.
- **Processor:** a green tick only when yours is at least **one tier above**. Never amber. A dash when the game's line asks for more cores than yours has ("6 cores", "Six-Core"). Chips at the top of a tier that nearly match the next one up carry a tier range (i7-7700K, i9-9900K, i3-12100, i9-12900K, Ryzen 7 7700X, Ryzen 9 7950X3D and others), so those close calls get a dash. The gap was two tiers until 2026-12-21; measured on the same games, one tier with these ranges gave no tick to a slower chip.
- **Same line, newer generation:** inside one tier, a newer generation of the same line and class also gets a tick, when its suffix is at least as high: an i5-7600K over an i5-6600K, an RTX 4060 over an RTX 3060, a Ryzen 5 3600 over a Ryzen 5 2600, a GTX 750 Ti over a GTX 650 Ti. The lines are Intel Core i3/i5/i7/i9 (not the HEDT chips like the 5820K, or T models), Ryzen 3/5/7/9 (not the 4000 and 8000 series, G or X3D), GeForce GTX/RTX by class and Radeon RX by class. Suffix order: none/F < K/KF < KS; none < X/XT; none < Ti or SUPER < Ti SUPER; none < GRE < XT < XTX. It never goes against the table: a part the table puts in a lower tier (RX 6500 XT under RX 5500 XT) gets no tick. Checked against benchmark scores, it found 627 new pairs; the two where the newer card isn't faster are listed in `notFasterThan` (GTX 1050 vs GTX 950, RX 560 vs RX 460).
- **Processor line with no model:** judged as a floor. A family named alone ("Intel Core i5", "Ryzen 5 or equivalent", "Core 2 Duo") is the tier in `familyFloors`: the family's oldest desktop chip, so "i5" is tier 0 and "Ryzen 5" tier 1. Otherwise a line asking 2 or 4 cores ("Quad-core 3.0 GHz") or only a clock up to 3.5 GHz ("2.4 GHz") is tier 0. Yours ticks at one tier above, with at least the cores asked. A generation in the line ("8th gen i5", "i5-6xxx") or more than 4 cores asked gives a dash. Clock speeds are never compared. Across the 417 games, every such line asks 3.0 GHz or less, and a hand check of all 247 found no tick a 2015-or-later chip doesn't earn.
- **Your exact part named:** a green tick (with enough video memory), whatever the tiers: the game says it's enough.
- **Two or more options listed** ("Core i5-8400 / Ryzen 5 2600"): compared with the **faster** of the ones recognised.
- **A line naming a model the table doesn't know**, alone or beside known ones: a grey dash. A line naming no model ("DirectX 11 graphics card"): a grey dash.
- **Video memory needed** comes only from the game's line ("4 GB VRAM", "with 2GB of RAM"), never from the table.
- **Laptops:** always a grey dash, also judged by the PC itself (Windows says when it's a laptop), since older laptop cards don't say "Laptop" in their name. Amber for short video memory still applies.
- **Built-in graphics with no memory of its own:** amber when the line asks for video memory.

## Reading the names

Before matching, both the game's line and this PC's names are put in one form:

- Lower case; "(R)", "(TM)", ®, ™ and punctuation become spaces, and runs of spaces become one.
- A space between a prefix and its number: "GTX1060" → "gtx 1060", "RX580" → "rx 580", "HD5450" → "hd 5450", "GTS450" → "gts 450", "Ryzen5 1600" → "ryzen 5 1600".
- A space before a joined suffix: "3060Ti" → "3060 ti", "6600XT" → "6600 xt", also SUPER, XTX and GRE.
- "GeForce 760" or "GeForce 1050 Ti" without GTX reads as GTX.
- In processor lines, "R5 1600X" reads as "Ryzen 5 1600X" (four digits; "R7 370" with three is a Radeon card).
- A Ryzen without its class gets it from the model's second digit: "Ryzen 1300X" → "ryzen 3 1300x", "Ryzen 2400G" → "ryzen 5 2400g", "Ryzen 2700" → "ryzen 7 2700" (1–3 → 3, 4–6 → 5, 7–8 → 7, 9 → 9). A model that doesn't exist then stays unknown and gets a dash.
- "GTX 2070", "GTX 3060" and other GTX names on RTX-only numbers read as RTX.
- A Radeon without its family: "Radeon 6700 XT" → "rx 6700 xt"; "Radeon 7970" → "hd 7970"; "Radeon 290X" → "r9 290x". A bare number ending in 00 ("Radeon 6800") is both an HD series and an RX card, so it stays unknown.
- "Phenom ll" (two L's) reads as "Phenom II".
- A family alone, like "Core 2 Duo" or "3rd gen i3", is not a model.
- Names match only as whole words, longest first, so "rtx 4070" never matches inside "rtx 4070 ti super" and "titan x" never matches "titan xp".
- This PC's graphics card picks its version by the video memory measured: Windows names both RTX 3060s plain "RTX 3060".

## Measured on real data (2026-12-21)

Requirements from 417 popular Steam games, read by the app's own parser, and the 174 card names in Steam's hardware survey:

- Graphics lines: 76% name only models the table knows, 17% name no model, 5% name one it doesn't. Processor lines: 57%, 39% and 2%. What's left unknown is series names ("HD 4800 series", "GTX 900"), laptop chips, and models that don't exist ("i7-9800K", "Ryzen 5 2700"): all correctly a dash.
- Every current desktop card in the survey matches. The ones that don't are 2000s cards, the RTX 2050 (a laptop chip) and generic built-in names like "AMD Radeon Graphics", which get a dash.
- A hand check of the ticks found none a part didn't earn. Every size in a graphics line was the card's video memory.
- Ticks for sample PCs, on the lines that can be compared: an RTX 3060 with a Ryzen 5 5600X gets 86% of graphics lines and 87% of processor lines; an RX 6600 with a Ryzen 5 3600, 75% and 67%; a GTX 1650 with a Core i5-9400F, 18% and 60%.
- A hand check of 70 processor ticks added by the one-tier gap found none given to a slower chip.
- Pairs check: options listed side by side in one line (a GTX 1060 / RX 580) sit in the same tier or one apart, except where publishers pair loosely. Arc A380/A750/A770, the Core i5-10400 to 11400 family and the RTX 2070 SUPER were moved to two-tier ranges because of it. In only 2 of 424 games does the minimum part out-tier the recommended one, and both are the game's own odd pairing.
- Benchmark check: each part's tier was compared with Tom's Hardware's gaming rankings (41 graphics cards, 29 processors) and PassMark (217 graphics cards; its processor single-thread score was read but isn't a gaming measure). No graphics card is off by more than half a tier in both sources. Tom's agrees within half a tier on all 29 processors. TechPowerUp blocks automated reading, so it wasn't used.
- Reference set: `TrayTrigger.Tests/Data/HardwareTiers.reference.json` has 150 real lines, each labelled by hand for three PCs (GTX 1650 + i5-9400F, RX 6600 + Ryzen 5 3600, RTX 4070 + i3-12100F), judged from game performance and not from this table. Against it: graphics 107 ticks, none wrong, 11 amber, none wrong or missed; processors 105 ticks, 3 where your exact chip is one of the options but the other option is faster (the publisher still names yours, so the tick stands). The rest are dashes, never a wrong answer. After the old parts and reading rules above were added, 79% of deserved graphics ticks and 85% of deserved processor ticks are given, with the same-line and no-model rules (62% and 58% before the old parts, reading rules and same-line rule). What's still missed is parts in the same tier as yours and lines naming no model.

Run the same check after big changes to the table or the reading rules.

## Test cases to include

A list of pairs with the answer you expect, used as unit tests. It should include the traps:

| Yours | Required | Expected |
|---|---|---|
| RTX 4060 8 GB | GTX 1070 8 GB | ✓ |
| RTX 4060 8 GB | RTX 3060 12 GB | ⚠ video memory |
| RTX 4060 | RTX 3060 Ti | — (same tier) |
| RTX 3060 Ti | GTX 1080 Ti | — (same tier) |
| RX 7800 XT | GTX 1070 | ✓ (another maker) |
| Ryzen 7 9800X3D | Core i5-8400 / Ryzen 5 2600 | ✓ |
| Ryzen 5 5600X | Core i5-8400 | ✓ (one tier above) |
| Core i3-10100 | Core i7-6700K | — (too close) |
| Core i3-12100F, 4 cores | Ryzen 5 2600 Six-Core | — (the line asks for six cores) |
| Ryzen 7 7700 | Ryzen 7 5800X3D | — |
| Core Ultra 7 265K | Core i7-8700 | ✓ |
| RTX 4060 Laptop GPU | GTX 1060 | — (laptop) |
| GT 1030 | GTX 750 Ti | — |
| Ryzen 5 3600 | Core i5-2500K | ✓ (tier 2 against tier 0) |
| GTX 1650 | GTX 650 | ✓ |
| RTX 3060 8 GB | GTX 1070 | — (the 8 GB version is a tier lower) |

## Upkeep

Add new desktop parts when they launch, a few times a year, and update `version`. A part that's missing only costs a dash, never a wrong answer.
