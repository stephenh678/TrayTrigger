# System Responsiveness (profile)

System responsiveness is an MMCSS setting (the Multimedia Class Scheduler Service, the part of Windows that gives audio, video and games regular CPU time): the share of CPU time it keeps back for ordinary background work while a multimedia program or game runs.

## What it changes

Lowers the share of CPU time Windows reserves for low-priority background work, from the default 20 percent to 10 percent, while the game runs.

## Why it helps

- **What you'd notice:** usually little. Windows keeps less CPU time back for background tasks while you play, which leaves a bit more for the game.
- The Multimedia Class Scheduler Service keeps a slice of CPU back for background tasks so they are never starved. During a game that reserve is time the game could be using.
- Microsoft's documentation states that values below 10 are clamped back up to 20, so 10 is the lowest reserve Windows actually honours. TrayTrigger uses that value rather than the 0 that many guides suggest.

## Trade-offs

- Background tasks get less CPU during the session. Downloads, indexing, and similar work may run slower until the game exits.
- Effect depends on how much else is competing for the CPU. On an idle system it changes nothing.

> Requires administrator rights the first time it is applied. Aggressive tier only.

## Details

- Sets SystemResponsiveness=10 under HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile, and restores the previous value on exit. Windows' default of 20 goes back instead when there wasn't one TrayTrigger could read, or when it was already 10, left over from an earlier game TrayTrigger didn't get to finish.
- The value is never removed: without it, the Multimedia Class Scheduler doesn't start.
