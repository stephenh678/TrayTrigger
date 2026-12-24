# Above Normal Process Priority (profile)

Each program in Windows has a priority class, which decides who goes first when programs want the processor at the same time. Programs normally run at Normal; Above Normal goes ahead of them.

## What it changes

Sets the game's own process to the Above Normal CPU scheduling class as soon as it starts.

## Why it helps

- **What you'd notice:** fewer of the worst stutters when a background program wants the CPU at the same moment as the game. The effect varies by game.
- When the game and a background process both want the CPU, the scheduler favors the game. Worst-case frame-time spikes caused by background work get shorter.
- This is a real Windows scheduling class, the same one Task Manager lets you set by hand.

## Trade-offs

- Community testing consistently finds Above Normal gives most of the benefit with low risk. Going further to High or Realtime shows little extra gain and can starve audio and input, so TrayTrigger stops at Above Normal.
- Applies once TrayTrigger has found the game's process. For Steam games that happens after Steam reports the game running and its process is found under the install folder, so there can be a few seconds at Normal priority while the game starts.

## Details

- Applied through the process priority class API after the game starts. Nothing to restore: the priority ends with the process.
- Aggressive tier only.
- A game protected by anti-cheat can refuse this, and so does a game running as administrator unless TrayTrigger runs as administrator too. The game runs as normal, and its Played row in Activity & History says "Above Normal priority couldn't be set" with the likely reason, naming the anti-cheat once TrayTrigger has seen it with the game. The power throttling exemption has the same limit.
