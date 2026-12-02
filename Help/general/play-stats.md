# Play Stats

How much you played, on which days, and which games most. Open it from **Play Stats** in the sidebar.

## What it counts

- Every game you launch from TrayTrigger (the Library, the tray menu, a hotkey, the full-screen Library), from the moment the game is seen running until it exits. It's the same time that's added to the game's playtime on its card.
- Time a game spends suspended isn't counted.
- A game you start outside TrayTrigger, such as from Steam directly, isn't counted, because TrayTrigger doesn't see it start.
- Play Stats begins counting on the day you install the version that added it, and fills in once the plays Activity & History still remembers from before then (as far back as its **Keep** setting, 90 days unless you changed it). The top right of the page says since when. Playtime from before that isn't split into days.
- A session that runs past midnight is shared between the two days by how long it ran on each.
- Everything stays on this PC. Play Stats sends nothing anywhere.

## The page

- **Week, Month, Year, All Time** pick the span. **‹** and **›** step to the one before or after; the page opens on the current week, month or year each time you come back.
- **Time played**, at the top of the page: the total, how it compares with the period before ("▲ 21% vs October (31h 42m)"; while a week, month or year is still going, with the same days of the one before, such as "vs Nov 1 – 2"), how many days you played, your streak (the most days in a row you played in that span, or the run still going when it's the longest), how many sessions, how many games, and how long a session lasts on average. The game you played most is on the right, with **Game Details** to open it. When it has a banner on this PC (open its Game Details once to fetch it), the banner fills the top of the page behind all this, shaded exactly as at the top of Game Details, and the text at the top right sits on a dark chip so it reads on any banner; otherwise its poster sits beside its name.
- **Day by Day** (Week, Month) or **Month by Month** (Year, All Time): a bar for each day or month, each game in its own colour. The five games you played most in that span get a colour each; the rest are grouped as Other games. Point at a bar, or tab to it, for that day's games and times. Today's label is in the accent colour.
- **Top Games**: the games you played most in that span, with their time and sessions. Click one for its Game Details. The first eight show; **Show all** lists the rest. A **New** badge marks a game you played for the first time in that span, and the top of the card says how many there are. A game that had playtime before then isn't new, even from before Play Stats began.

## All Time

All Time's total and Top Games use each game's whole playtime, so they include the time it had before Play Stats began and match the playtime on its card. The chart, days and sessions start on the day Play Stats did. A note says so. A game you've removed from the library keeps the time Play Stats recorded for it.

## Backups

Play Stats is saved in playsessions.json beside your library, and **Back Up** in Settings > Diagnostics & Storage includes it. Restoring a backup brings it back.
