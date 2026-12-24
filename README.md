<p align="center">
  <img src="Assets/app_icon.png" width="96" alt="TrayTrigger icon">
</p>

<h1 align="center">TrayTrigger</h1>

<p align="center">
  <img src="Assets/readme/tagline.png" width="640" alt="Launch from the tray. Let Windows adapt to the game.">
</p>

<p align="center">
  <strong>An open-source game launcher for Windows. Launch from the tray, and let Windows adapt to the game.</strong><br>
  Steam, Epic, GOG, Xbox, Battle.net and more in one tray menu. Each game starts with its own HDR, CPU cores,<br>
  power plan, DLSS and companion apps, with store clients kept out of the way. Quit, and those settings revert.
</p>

<p align="center">
  <img src="site/assets/walkthrough.gif" width="800" alt="A walkthrough: the library of games from every launcher, in Showcase and as posters; Smart Search answering a question and turning on a game's HDR; Fullscreen mode on a TV, with games and apps picked by controller; Stutter Check and Gaming Check with every check they make, and the Windows tweaks; the Optimized and Aggressive profiles; a game's page with its details, trailers, screenshots, notes and journal; one game's own profile, CPU cores, HDR and DLSS; the launch popup; the Activity row showing what changed and that it was put back; the tray menu; and Play Stats, with when in the week and day you play">
</p>

<p align="center">
  <img src="https://img.shields.io/github/v/release/stephenh678/TrayTrigger?style=flat-square&label=release" alt="Latest release">
  <img src="https://img.shields.io/github/downloads/stephenh678/TrayTrigger/total?style=flat-square&label=downloads" alt="Downloads">
  <img src="https://img.shields.io/github/license/stephenh678/TrayTrigger?style=flat-square" alt="License">
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6?style=flat-square" alt="Platform">
  <img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square" alt=".NET 10">
</p>

<p align="center">
  <a href="https://github.com/stephenh678/TrayTrigger/releases/latest"><strong>⬇ Download for Windows</strong></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/stephenh678/TrayTrigger/releases/latest">Portable ZIP</a>
  &nbsp;·&nbsp;
  <a href="https://stephenh678.github.io/TrayTrigger/">Website</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/stephenh678/TrayTrigger/wiki">Wiki</a>
  &nbsp;·&nbsp;
  <a href="#faq">FAQ</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/stephenh678/TrayTrigger/discussions">Discussions</a>
</p>

<p align="center">
  Windows 10/11 &nbsp;·&nbsp; Free &nbsp;·&nbsp; Open Source (MIT) &nbsp;·&nbsp; No account &nbsp;·&nbsp; No telemetry
</p>

<p align="center">
  <img src="Assets/LauncherLogos/steam.png" height="40" alt="Steam" title="Steam">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/epic_games.png" height="40" alt="Epic Games" title="Epic Games">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/gog_galaxy.png" height="40" alt="GOG Galaxy" title="GOG Galaxy">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/ea_app.png" height="40" alt="EA app" title="EA app">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/ubisoft_connect.png" height="40" alt="Ubisoft Connect" title="Ubisoft Connect">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/xbox.png" height="40" alt="Xbox / PC Game Pass" title="Xbox / PC Game Pass">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/battlenet.png" height="40" alt="Battle.net" title="Battle.net">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/rockstar_games.png" height="40" alt="Rockstar Games Launcher" title="Rockstar Games Launcher">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/amazon_games.png" height="40" alt="Amazon Games" title="Amazon Games">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/itchio.png" height="40" alt="itch.io" title="itch.io">&nbsp;&nbsp;
  <img src="Assets/LauncherLogos/local_games.png" height="40" alt="Local games" title="Any executable or shortcut">
  <br>
  <sub>Scans all ten, plus anything you drop on the window.</sub>
</p>

---

## Find your reason

Start with the one thing you change by hand before every session.

| If you... | TrayTrigger |
|---|---|
| Juggle too many launchers | Puts ten stores in one tray menu. Launchers start minimized and close after the game. [Launchers](https://stephenh678.github.io/TrayTrigger/#launchers) |
| Have a Ryzen X3D or an Intel hybrid CPU | Puts a game on the 3D V-Cache cores or the P-cores, for that game only. No Process Lasso rules. [CPU cores](https://stephenh678.github.io/TrayTrigger/#performance) |
| Play on an HDR or OLED display | Turns HDR on for the game that does it well and off for the one that doesn't. No more Win+Alt+B. [HDR per game](https://stephenh678.github.io/TrayTrigger/#performance) |
| Sim race or fly | Starts SimHub, CrewChief or TrackIR with the game and closes them when you're done. [Companion apps](https://stephenh678.github.io/TrayTrigger/#sim-racing) |
| Want a feature that isn't there | Runs your own PowerShell before and after any game, and says what it did. [Your scripts](https://stephenh678.github.io/TrayTrigger/#scripts) |
| Chase stutter | Runs the usual checklist in one click, checks that your PC is set up right for games, and shows every tweak's real state. [Stutter Check and Gaming Check](https://stephenh678.github.io/TrayTrigger/#stutter) |
| Want to know where the week went | Shows how much you played, when, and which games. It stays on your PC. [Play Stats](https://stephenh678.github.io/TrayTrigger/#play-stats) |
| Play from the couch | Picks and starts games and apps with an Xbox or PlayStation controller, in Fullscreen mode on the TV or a handheld. [Fullscreen mode](https://stephenh678.github.io/TrayTrigger/#couch) |

---

## How it works

The launch is the trigger. Pick a game, and everything you chose for it happens around it.

**1. Launch.** Pick a game from the tray menu, the library, its own hotkey, or a shortcut or Stream Deck button that runs `TrayTrigger.exe --play "Game"`. It starts through its store's client, or directly.

<p align="center">
  <img src="site/assets/library-showcase.jpg" width="800" alt="The library in Showcase view: the picked game's banner with Play, the other games in a strip below, and category tabs and collections on one row">
</p>

**2. Set up.** TrayTrigger notes how Windows is set, then applies the game's profile: power plan, HDR, GPU preference, CPU cores, DLSS Override. Your tools close or start, and your script runs.

<p align="center">
  <img src="site/assets/closeup-profile.png" width="544" alt="A game's Performance Profile set to Aggressive, with the changes it lists">
</p>

**3. Play.** TrayTrigger stays a tray icon, frees the memory its pictures use and runs in Windows' efficiency mode until you're done. Suspend a game with Ctrl+Alt+P for a cutscene you can't pause, or close it from the tray.

**4. Put back.** When the game exits, every per-game setting goes back and is checked. Closed tools return, and the launcher closes if you asked. After a crash, it happens on the next start; anything that needs your permission asks first.

### Every launch, on the record

Each game's Played row in Activity & History lists what the profile changed, what it skipped and why, the cores the game ran on, what your script said it did, and the tools it closed and started.

<p align="center">
  <img src="site/assets/closeup-played.png" width="800" alt="A Played The Witcher 3 row in Activity and History: what the profile changed, what was put back, what the script and tools did">
</p>

### Ask for it in your own words

**Ctrl+K** opens Smart Search. It finds your games, tools, settings and Help pages, answers questions such as "what did I play this week" or "what is HAGS", and does what you ask: "play rdr2", "turn HDR on for Witcher 3". Answers come only from Help and your own records. It runs on your PC with small language models that come with TrayTrigger, and nothing you type is sent anywhere. Prefer the plain search? Untick **Use Smart Search** in Settings > General. [What you can ask](https://github.com/stephenh678/TrayTrigger/wiki/Smart-Search)

<p align="center">
  <img src="site/assets/smart-search.png" width="508" alt="Smart Search answering 'how long have i played red dead' from your records, then turning HDR on for The Witcher 3">
</p>

### A page for every game

Click a game for its **Game Details** page: a hero banner, your play time and the Steam rating at the top, then what the game is, with its tags and age rating, your PC beside its requirements with what the PC Checks found, its trailers and screenshots, what TrayTrigger changes for it, and a Settings tab to change it, all in one window.

<p align="center">
  <img src="site/assets/game-details-overview.jpg" width="800" alt="Game Details for The Witcher 3: a hero banner with the title, Play, play time and the 96% positive Steam rating, then the game's description, a Your PC card with both PC checks fine and a tick beside each requirement this PC meets, the latest news, its details and Your Setup">
</p>

The **Notes** tab holds what you want to remember. Your Note keeps what stays true, such as builds, mods, save folders and settings that work. Your Journal keeps dated entries with the hours you had played, so you know where you left off.

<p align="center">
  <img src="site/assets/game-details-notes.jpg" width="800" alt="The Notes tab for The Witcher 3: a pinned journal entry, Your Note in sections, and Your Journal with four dated entries and the hours played by then">
</p>

### Check your PC

**Stutter Check** runs the usual stutter checklist in one click: overlays, memory below its rated speed, games on a hard drive, missing Windows and NVIDIA fixes, and more. **Gaming Check** looks at whether the PC is set up right for games: a monitor below its fastest refresh rate, a nearly full or failing drive, repeated hardware errors, Secure Boot and TPM for anti-cheat, and more. They change nothing by themselves; **Fix It** applies a tweak you can undo.

<p align="center">
  <img src="site/assets/closeup-gaming.png" width="800" alt="Gaming Check on a sample PC: 23 of 25 checks fine, a display running at 60 Hz of its 165 Hz, and variable refresh rate off with a Fix It button">
</p>

### See how much you played

**Play Stats** shows a week, a month, a year or all time: your time each day by game, your streak and your top games. **When You Play** charts your weekdays, the time of day and how long your sessions run.

<p align="center">
  <img src="site/assets/play-stats.jpg" width="800" alt="Play Stats for November: 38 hours 59 minutes played, the most played game over its banner, and a Day by Day chart split by game">
</p>

### Play from the couch

Press **F11**, choose Fullscreen Mode from the tray menu, or press **View** on a controller (once it's turned on in Settings > Controls). Fullscreen mode is made for a TV or a handheld: the picked game's banner across the screen, your games in a strip below, and button hints that match your Xbox or PlayStation controller. Game Details slides in from the side, an Apps tab holds the tools you choose to show there, a wireless controller's battery shows beside the time, and a Power button sleeps, restarts or shuts down the PC. When the game exits, TrayTrigger comes back in Fullscreen mode.

<p align="center">
  <img src="site/assets/fullscreen.jpg" width="800" alt="Fullscreen mode at 1080p: category tabs and collections along the top, the picked game's banner with Play, a strip of posters, and the controller's buttons along the bottom">
</p>

### Also in the box

Your own artwork cropped to fit, a hardware readout you can copy for a support post, library backup and restore, batch editing, one game's settings copied to others or reset, an NVIDIA DLSS Override per game, a theming engine (colors, corner shapes, font and text size, with themes of your own), and 23 system tweaks that each show Windows' real current state. All of it has a page on the [wiki](https://github.com/stephenh678/TrayTrigger/wiki/Home).

---

## What it changes, and what it doesn't

- **What goes back:** per-game settings go back when the game exits, and are checked. After a crash, they go back on the next start. System tweaks and whatever your scripts do stay until you undo them. Bulk changes can make a System Restore point first.
- **How it touches a game:** CPU cores are set with Windows CPU Sets, not a hard affinity mask. Nothing is injected into a game and no driver is installed. Suspend refuses games with a kernel anti-cheat. TrayTrigger runs as you, and a few machine-wide tweaks ask for UAC.
- **Your privacy:** no telemetry and no account. It goes online for game info and art, for update checks you can turn off, and for services you add your own key to. MIT licensed. Read the source and [SECURITY.md](SECURITY.md).

---

## Quick start

1. **Install.** Run the installer from the [latest release](https://github.com/stephenh678/TrayTrigger/releases/latest), or unzip the portable build anywhere. Windows 10/11, 64-bit; no .NET install needed. See [signing status](#verifying-a-download).
2. **Scan.** Choose **Scan for Games** from the menu beside Add Game in the library. Drop an executable or shortcut onto the window for anything it doesn't find.
3. **Play.** Right-click the tray icon and pick a game. Leave its profile **Off** to just launch, and add a profile when you want one.

[See how it works](https://stephenh678.github.io/TrayTrigger/#how) · [Give feedback](https://github.com/stephenh678/TrayTrigger/discussions) · [Report a bug](https://github.com/stephenh678/TrayTrigger/issues/new/choose)

**Did your first game launch successfully?** Tell us the game and launcher, and what you would like it to handle next.

---

## Installation

### Installer (recommended)
Download `TrayTrigger-v*-Setup.exe` from the [latest release](https://github.com/stephenh678/TrayTrigger/releases/latest) and run it. Installs per-user, no admin needed. No .NET runtime install required; TrayTrigger ships self-contained.

### Portable
Download the portable `.zip` from the [latest release](https://github.com/stephenh678/TrayTrigger/releases/latest), extract it anywhere, and run `TrayTrigger.exe`. No installation, no registry footprint beyond what you explicitly enable in Settings.

### Updates
TrayTrigger checks GitHub Releases for updates and installs them in one click. Enable *Receive pre-release (beta) updates* in Settings to get beta builds first; leave it off for stable releases only.

Every release ships a `SHA256SUMS.txt`. The in-app updater verifies the installer against it before launching, and refuses to install anything that doesn't match.

### Verifying a download

Releases are **not code-signed**, so Windows SmartScreen may warn the first time you run the installer (**More info** > **Run anyway**). To check a download, compare its hash with the matching line in the release's `SHA256SUMS.txt`:
```powershell
Get-FileHash .\TrayTrigger-v*-Setup.exe -Algorithm SHA256
```
Releases are built by the public [GitHub Actions workflow](.github/workflows/release.yml), and the checksum file is itself signed. To verify that signature, see [SECURITY.md](SECURITY.md#verifying-a-release).

### Requirements
- Windows 10 (version 1809+) or Windows 11, 64-bit
- No separate .NET install needed

---

## FAQ

**Why do I need this if I already have Steam?**
Steam's job ends when the game is running. TrayTrigger handles what happens around that, for every game from every store, and it still launches Steam games through Steam.

**Does it work alongside other launchers and library apps?**
Yes. TrayTrigger launches each game through its own client and changes nothing about how those clients work. Run whatever front end you like; TrayTrigger manages the session around the launch.

**Is it safe? What does it touch?**
Only the profiles, tweaks, and scripts you enable. Per-game profile settings restore on exit; system-wide tweaks stay applied until reverted. Scripts require their own cleanup actions. Bulk changes can create a System Restore point first. Scripts are off until you enable them and choose one, and they run as you. See [SECURITY.md](SECURITY.md) for the full breakdown.

**Does it need administrator access?**
Not to run. A few tweaks write machine-wide settings (`HKEY_LOCAL_MACHINE`, the Defender exclusion list, NVIDIA's Resizable BAR setting) and show a UAC prompt when you enable them. TrayTrigger never runs elevated by default.

**Does it phone home?**
No telemetry. Outbound calls are Steam's public API (metadata, player tags, age ratings and artwork for games you add, and a game's screenshots when you open its Media tab; a trailer you press plays in Game Details through Windows' WebView2, or in your browser, streamed from Steam), SteamGridDB and RAWG (only if you enter your own key), NVIDIA's driver service (only when you press Check for Newer Driver on an NVIDIA GPU), and GitHub Releases (update checks, which you can turn off). What you type in Smart Search stays on your PC.

**Can changes be reverted?**
Per-game profile settings restore on exit, with recovery on the next start after a crash. System-wide tweaks can be reverted individually or with Put Back Preset. Custom scripts are not automatically undone; configure a post-exit script for any cleanup they need.

---

## Wiki

Every tweak, profile option, script feature, and library setting has a page at the [TrayTrigger wiki](https://github.com/stephenh678/TrayTrigger/wiki). It's the same text the app's Help links open, generated from the same source files, so it's always current.

## Tech Stack

- **Framework**: .NET 10.0 (WPF) with C# 14
- **Tray Icon**: `H.NotifyIcon.Wpf`
- **WMI & Hardware**: `System.Management`
- **Serialization**: `System.Text.Json` Source Generation (`AppJsonContext`)
- **Native Interop**: `[LibraryImport]` P/Invoke (User32, DwmApi)

## Building From Source

### Prerequisites
- Windows 10 (version 1809+) or Windows 11 (64-bit recommended)
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download)

### Build & Run
```bash
git clone https://github.com/stephenh678/TrayTrigger.git
cd TrayTrigger
dotnet build
dotnet run
```

### Self-Contained Single-File Release
```bash
dotnet publish -c Release -r win-x64 --self-contained true
```

See [CONTRIBUTING.md](CONTRIBUTING.md) for running tests and PR guidelines.

## Contributing

Bug reports, feature requests, and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md) to get started. Written a launch script worth sharing? Post it in [Show and tell](https://github.com/stephenh678/TrayTrigger/discussions/categories/show-and-tell).

## Security

If you find a security issue, please see [SECURITY.md](SECURITY.md) for how to report it privately.

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

**Forks and credit.** TrayTrigger is MIT licensed: keep the copyright notice and license text. If you build on it, a link back is appreciated but not required. If you publish your own builds, please use a different name and icon so people can tell them from the official releases, which are only at [github.com/stephenh678/TrayTrigger/releases](https://github.com/stephenh678/TrayTrigger/releases).
