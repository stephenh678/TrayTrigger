# Gaming Check

## What it does

Checks whether this PC is set up right for games: the display, the graphics card, the drives, Windows and its updates, and anything else that could stop a game or slow it down. It works exactly like Stutter Check, which sits above it on the System page's **PC Checks** tab, and the two never repeat each other: a check whose main effect is hitching is in Stutter Check, and any other is here.

It only reports. Nothing changes until you press a button, and it needs no administrator rights.

## What needs a look

- **Drive space** - a drive that holds games or Windows with little room left: under 20 GB free, or under 10 % with less than 100 GB free. Shader caches, the paging file and patches all need room.
- **Monitor refresh rate** - a monitor running below the fastest rate it offers at its resolution.
- **Main monitor's connection** - on a desktop PC, the main monitor plugged into the motherboard instead of the graphics card. Second monitors are left alone, and laptops aren't checked.
- **PCIe lanes** - a graphics card on fewer lanes than it supports.
- **Resizable BAR** - off on a card that can use it.
- **Battery and Energy Saver** - the PC running on battery, or Windows' Energy Saver on. Both hold games back.
- **Memory Windows can use** - several GB of the memory installed held back as hardware reserved, which usually means a stick isn't seated right or the BIOS isn't mapping all of it. What built-in graphics keeps for itself doesn't count.
- **Drive health** - a drive that Windows says may be failing. USB drives aren't checked.
- **Hardware errors** - errors Windows logged again and again in the last week: the graphics driver restarting, a drive not answering, or a PCI Express card resending data. One on its own is ignored.
- **Intel stability fix** - on the 13th and 14th-gen desktop chips Intel named, whether the BIOS has the fix for the voltage fault that wears them out.
- **Windows still supported** - a Windows version Microsoft no longer updates.
- **Antivirus programs** - two or more switched on at once.
- **Controlled folder access** - Windows Security's ransomware protection on. It blocks apps it doesn't trust from writing to Documents, where many games save, so a game can fail to save or crash. Not checked while another antivirus is in charge.
- **Intel Application Optimization** - on a Core Ultra or 14th-gen K CPU, whether Intel's APO is installed.

## What TrayTrigger can fix

- **Variable refresh rate** and **Windowed game optimizations** - two Windows settings for smoother games, on when they are supported. Fix it applies the tweak of the same name, which you can undo on the Performance Tweaks tab.

## What is only worth knowing

These are marked INFO and never turn the ring amber, because for many people they are fine as they are.

- **Core Isolation** - reported, never changed: it is a security boundary.
- **Secure Boot** - off. Some games with anti-cheat, such as Battlefield 6, won't start without it.
- **TPM 2.0** - none turned on. Anti-cheat in some games, such as Valorant and Call of Duty, needs it. It's a BIOS setting (fTPM on AMD, PTT on Intel).
- **Windows waiting to restart** - an update needs a restart to finish.
- **Wi-Fi and VPN** - the internet goes through one of them. It matters for online games only.
- **Graphics driver age** - a driver more than six months old.
- **Ryzen BIOS age** - a BIOS from before AMD's 2022 fix for a Ryzen fault that freezes the PC for a second or two.
- **Memory and video memory size** - under 16 GB of memory, or 8 GB or less of video memory.
- **Background apps** - lighting, sound-effect and cloud apps running now, and whether OneDrive syncs your Documents folder, where many games save.
- **G-Sync** - switched off in the NVIDIA driver.

A check that can't be made on this PC is left out rather than shown as a problem, so the count is what was actually checked.

## Turning a check off

Click any line in the list at the bottom of the card to stop checking it. The green tick becomes a grey dash and **not checked**, in the same place; click it again to check it again. A result that needs attention has **Don't Check** beside its button, which moves it to the end of that list.

A check that is off isn't run and isn't counted. TrayTrigger remembers it, and Reset Settings turns every check back on. Stutter Check works the same way.

## Details

- Both checks run together: a few seconds after TrayTrigger starts, when you open the System page with a result more than ten minutes old, and when you press Run Again on either card. They never run by themselves while a game is running.
- Drive health is Windows' own reading of each drive's self-check, and the errors come from Windows' System log.
- The Wi-Fi and VPN check asks Windows which connection it would use. Nothing is sent.
- Game Details' **Your PC** card sums up the last run for every game, and checks the game's own drive.
- **Copy Results** puts the list on the clipboard, and the same lines are in Copy Diagnostic Info.
- When Gaming Check finds something that can also feel like stutter, such as a slow refresh rate or a nearly full drive, Stutter Check says so under its results.
