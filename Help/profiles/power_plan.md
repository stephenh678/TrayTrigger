# "Ultimate Plan - TrayTrigger" Power Plan (profile)

A power plan is a set of Windows settings for how the processor and other parts trade speed against power and heat: how fast the processor runs, how quickly it slows down when idle, and when parts sleep.

## What it changes

Switches Windows to the "Ultimate Plan - TrayTrigger" power plan when the game launches and back to your previous plan when it exits. The plan keeps the CPU at full clock, disables core parking, and turns off PCIe and USB power saving. On a dual-CCD Ryzen X3D (7950X3D, 9950X3D, 7900X3D) core parking is left as Balanced has it, because AMD's V-Cache driver parks the cores without the extra cache to keep a game on the ones with it.

## Why it helps

- **What you'd notice:** fewer hitches when the action suddenly picks up, without the heat and power cost of running the plan all the time.
- The default Balanced plan clocks cores down and parks them during quiet moments. Ramping back up takes several milliseconds, which shows as a hitch when the game suddenly needs the CPU.
- Keeping everything awake gives steadier frame times on systems that show that kind of stutter.

## Trade-offs

- While the game runs, idle power draw and heat are higher. On a laptop, battery drains faster. The moment the game exits you are back on your normal plan, so none of that applies at the desktop.
- On battery the plan is not applied: Windows stays on whatever plan it was using, and the game's row in Activity & History says "Ultimate Performance power plan, on battery to save power" under Skipped. The check is made once, when the game launches; plugging in later does not switch it on.
- This is the same plan the permanent Performance Tweak uses. Prefer this session-scoped version unless you have a reason to run it all day.

## Details

- Uses powercfg to create the plan on first use by duplicating Windows' hidden Ultimate Performance scheme, then activates it with powercfg /setactive.
- The previous plan's GUID is saved in the session snapshot and restored on exit or after a crash.
