# Play Stats

How much you played, on which days, and which games most. Open it from **Play Stats** in the sidebar.

## What it counts

- Every game you launch from TrayTrigger (the Library, the tray menu, a hotkey, Fullscreen mode), from the moment the game is seen running until it exits. It's the same time that's added to the game's playtime on its card.
- Time a game spends suspended isn't counted.
- A game you start outside TrayTrigger, such as from Steam directly, isn't counted, because TrayTrigger doesn't see it start.
- Play Stats begins counting on the day you install the version that added it, and fills in once the plays Activity & History still remembers from before then (as far back as its **Keep** setting, 90 days unless you changed it). The top of the filter button's list, at the top right of the page, says since when. Playtime from before that isn't split into days.
- A session that runs past midnight is shared between the two days by how long it ran on each.
- Everything stays on this PC. Play Stats sends nothing anywhere.

## The page

- **Week, Month, Year, All Time** pick the span. **‹** and **›**, under them, step to the one before or after; the page opens on the current week, month or year each time you come back.
- **Time played**, at the top of the page: the total, how it compares with the period before ("▲ 21% vs October (31h 42m)"; while a week, month or year is still going, with the same days of the one before, such as "vs Nov 1 – 2"), how many days you played, your streak (the most days in a row you played in that span, or the run still going when it's the longest), how many sessions, how many games, and how long a session lasts on average. Under those, a line says when you usually play, such as "You play most on Fridays and Saturdays, usually in the evening (6 pm to midnight)." It names a day or two when you play much more than on others, and a quarter of the day (late night, morning, afternoon or evening) that holds at least 40% of your time, going by when your sessions ran. It shows once the span has 10 sessions, and leaves out a day or a time that doesn't stand out. The game you played most is on the right, with its time, sessions and share of your time, and **Game Details** beside them to open it. When it has a banner on this PC (open its Game Details once to fetch it), the banner fills the top of the page behind all this, shaded exactly as at the top of Game Details, otherwise its poster sits beside its name.
- **The filter button** at the top right, the same as the Library's, picks the games to count. It lists the span's games first, with their time, then every other game you've played; the number on the button says how many are ticked. Type in the box at the top to find a game by name; a game you ticked stays ticked while the box hides it, and the box empties when the list closes.
  - Tick one game and the whole page is about that game alone (its time, days, streak, sessions and chart), and on the right its whole playtime. Clicking a game in Top Games or in the chart's legend does the same.
  - Tick several and the page adds up just those: the total, the chart (each game keeps its colour), Top Games, and the most played of them on the right.
  - **Clear** goes back to all games, and so does leaving the page. Your picks stay as you change the span, so "Elden Ring in October" takes a few clicks.
  - A game's Game Details opens it here too: **See It in Play Stats** under its last session. So does Search everything (Ctrl+K): type the game's name. Both open on All Time, that game alone.
- **Day by Day** (Week, Month) or **Month by Month** (Year, All Time): a bar for each day or month, each game in its own colour. The five games you played most in that span get a colour each; the rest are grouped as Other games. Point at a bar, or tab to it, for that day's games and times. Today's label is in the accent colour.
- **Top Games**: the games you played most in that span, with their time and sessions. Click one to see only that game; right-click it for its Game Details. The first eight show; **Show All** lists the rest. A **New** badge marks a game you played for the first time in that span, and the top of the card says how many there are. A game that had playtime before then isn't new, even from before Play Stats began.

## All Time

All Time's total and Top Games use each game's whole playtime, so they include the time it had before Play Stats began and match the playtime on its card. The chart, days and sessions start on the day Play Stats did. A game you've removed from the library keeps the time Play Stats recorded for it.

## Backups

Play Stats is saved in playsessions.json beside your library, and **Back Up** in Settings > Diagnostics & Storage includes it. Restoring a backup brings it back.
