# Windows Defender Exclusion for Game Files (profile)

## What it changes

Adds the game's exe to Microsoft Defender's real-time scanning exclusions when the game launches, and removes it again when the game exits.

## Why it helps

- Real-time scanning inspects files as the game reads them. During shader compilation and heavy asset streaming that can cause CPU and disk hitches on some games.
- Excluding the exe for the session removes that overhead without leaving a permanent hole in your protection.

## Trade-offs

> This narrows antivirus coverage for that file while the game runs. It is a security decision, not just a performance one, which is why it stays off even under Aggressive until you turn it on.

- Each apply and remove goes through an elevated PowerShell command, so expect a UAC prompt at launch and again at exit.
- For a Steam game, TrayTrigger starts it through Steam, which doesn't say which program in the game's folder is the game. So the first launch from TrayTrigger skips this, and the launch details say so. TrayTrigger notes the game's program while it runs and uses it from the next launch on, as long as it's still in the folder Steam has the game installed in. A game you start from Steam itself isn't tracked.
- If the exe was already excluded before the session, TrayTrigger leaves that exclusion in place on exit.
- If the exclusion can't be removed when the game exits (for example, you decline the UAC prompt), Activity & History shows it as not put back, and **Put Back** there tries again. TrayTrigger keeps a record of it, so if it closes first, it offers to remove it the next time it starts.

## Details

- Uses Microsoft's supported Add-MpPreference and Remove-MpPreference cmdlets. Tamper Protection blocks direct registry changes to the exclusion list, so this is the only reliable route.
- Aggressive tier only. Opt-in.
