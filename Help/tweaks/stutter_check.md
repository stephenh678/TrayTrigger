# Stutter Check

## What it does

Runs the checks every "my game stutters" thread tells you to go through, in one click, and sorts the results into what needs a look, what TrayTrigger can fix, and what's fine. It only reports: nothing changes until you press a button, and nothing it finds in another app is ever edited or closed.

It is the first card on the System page's **PC Checks** tab, and Game Details' **Your PC** card sums up its last run for every game. **Gaming Check**, under it, looks at the rest of the PC: the display, the graphics card, Windows and its updates.

## What it checks

- **Overlay apps running** - Discord, the NVIDIA App overlay, RivaTuner (RTSS), Medal, Overwolf and the Xbox Game Bar. One is normal; two or more at once is the most common cause of stutter in the fix threads.
- **Browser and chat apps holding video memory** - Chrome, Edge, Brave and Discord with hardware acceleration on, and how much GPU memory they hold right now. On a card with 16 GB or more it is only worth knowing (INFO), since there is room to spare.
- **Memory speed** - RAM running below its rated speed, which means XMP or EXPO is off in the BIOS.
- **Memory sticks** - a single stick in a board with room for more, which runs on one memory channel. Memory soldered to the board, and boards with one slot, are left out.
- **Games on a hard drive** - library games installed on an HDD rather than an SSD.
- **Shader cache** - the NVIDIA driver's cache capped, or Windows cleanups set to delete the DirectX shader cache. A game recompiling shaders as you play is the most-cited cause of stutter in the fix threads. Fix it applies the tweak.
- **Hardware-Accelerated GPU Scheduling, Game Bar recording, Game Mode** - the System tweaks that matter for stutter. Fix it applies the tweak, which Put Back can undo. Game Mode is the contested one: Microsoft recommends it on, and some threads blame it for hitching in particular games, so try it the other way for a game that still stutters. On a dual-CCD Ryzen X3D, though, leaving it off can cost a game its place on the V-Cache cores.
- **Power plan** - whether the Ultimate plan is on, or switched to while a game runs.
- **Windows Search** - whether the indexer is busy right now. It is only worth knowing: it finishes by itself.
- **AMD V-Cache optimizer** - on a dual-chiplet X3D CPU (7900X3D, 7950X3D, 9950X3D), whether AMD's V-Cache optimizer service is running. It keeps games on the cores with the extra cache. Single-chiplet X3D CPUs (5800X3D, 7800X3D, 9800X3D) don't need it and aren't checked.
- **Paging file** - Windows with no paging file, or a custom one under 4 GB. Without one Windows can't use memory beyond your RAM, and some games hitch or crash when they run out. The default, Windows-managed setting is reported as fine.
- **Graphics card sensor tools** - MSI Afterburner or HWiNFO running on a PC with an NVIDIA card. On some cards, reading the power sensors causes a small hitch each time.
- **Known Windows and NVIDIA fixes** - whether this PC has two fixes already released: Windows' October 2026 update (KB5127648) for stutter while the mouse moves, and NVIDIA driver 581.94 for games slowed by a Windows update in October 2025.
- **Wallpaper slideshow accent color** - a wallpaper slideshow with "Automatically pick an accent color from my background" on. Windows recolors the taskbar and every window at each change, and a game running then hitches. Open Color Settings goes straight to the switch.
- **Forced HPET timer** - Windows made to count time with the HPET by an old tweak (bcdedit useplatformclock), which shows up as uneven frame times. The row gives the command that undoes it.

A check that can't be made on this PC - no dedicated GPU, HAGS not supported, the indexer not running - is left out rather than shown as a problem, so the count is what was actually checked.

## Turning a check off

Click any line in the list at the bottom of the card to stop checking it: the green tick becomes a grey dash and **not checked**. Click it again to check it again. A result that needs attention has **Don't Check** beside its button. A check that is off isn't run or counted, and TrayTrigger remembers it.

## The buttons

- **Stutter Check runs by itself** a few seconds after TrayTrigger starts, and again when you open the System page if the last result is more than ten minutes old, so the card always has a verdict. Gaming Check runs with it. It never runs while a game is running, and a Fix it or the preset re-runs it.
- **Run Again** (and the Refresh at the right of the Performance Tweaks heading) reads everything again. It takes a second or two and runs nothing with administrator rights.
- **Copy Results** puts the whole list on the clipboard, ready for a forum post or a bug report. The same lines are in Copy Diagnostic Info.
- **Fix it** applies one of the tweaks below, with its usual prompt if it needs one.
- **Here's how** opens the page for that app or setting.
- **Don't Check** stops checking that one thing.
- The buttons that start with **Open** open the Windows setting.

## Details

- Overlay apps are found by their running processes. Steam's overlay only exists while a game runs, so it isn't counted.
- Hardware acceleration is read from each browser's Local State file and Discord's settings.json; the files are only read. GPU memory per process comes from the same Windows counters Task Manager's Details tab shows.
- Windows Search counts as busy when SearchIndexer uses more than about 3 % of the CPU over a short sample.
