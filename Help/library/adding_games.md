# Adding games

There are four ways to add a game to the Library. Scan for Games is the quickest when your games come from a launcher; the others are for anything else, such as a game you installed yourself, an emulator or a game from a site with no launcher.

## Scan for Games

**Scan for Games** imports what's installed from Steam, GOG, EA, Epic, Ubisoft Connect, Xbox (PC Game Pass), Battle.net, Rockstar, Amazon Games and itch.io, and looks through the folders you list under Scan Locations. It's in the menu beside **Add Game** at the top of the Library, and in Settings > Launchers. The first time, it asks which of the launchers it found to use. Games it finds are shown in a list to tick before anything is added. "How the Game Scanner works" in Help explains scans, Scan Locations and ignoring things that aren't games.

## Add Game

**Add Game** at the top of the Library picks one or more game files: a game's .exe, or a shortcut to it (.lnk or .url). Shortcuts from a launcher's own "create desktop shortcut" work too. A file inside a Steam, GOG, EA, Epic or Ubisoft install is added as that launcher's game, so it starts the way the launcher starts it. Other kinds of files, such as scripts, aren't added.

## Add Folder

**Add Folder**, in the menu beside Add Game, picks a folder and finds the game in it.

- A game's own install folder: when one exe is clearly the game, it's added. When it isn't clear, TrayTrigger shows the exes it found, best guess first, to pick from.
- A folder that holds several games, such as C:\Games: the games found are shown in a list to tick, with a box to also keep the folder as a Scan Location, so later scans pick up new installs there.

Add Folder is for a folder you only want to add from once; a Scan Location is looked at on every scan.

## Dropping a game on the window

Drop a game's .exe, a shortcut, or its install folder anywhere on TrayTrigger's window. A file is added as Add Game adds it, and a folder as Add Folder does. Several files can be dropped at once.

## A new game's name, category and profile

- Its name is worked out from its files, or from the store it came from. "How titles are detected" in Help says how, and how to fix a wrong one.
- A game you add with Add Game, Add Folder or a drop goes in the category tab you were on (on a tab that isn't a category, such as All or Favorites, it has none), and in the collection you had selected, if any.
- Its performance profile is the one picked in "New games start on" on System > Performance Profiles: Optimized unless you changed it.
- Its poster and details are found in the background, from its store or from RAWG and SteamGridDB when you've added keys.

A game that's already in the Library isn't added twice; TrayTrigger says so instead. A game installed from two stores is two games, one for each copy.

## If a game isn't found

- "No Games Found" means the folder had no exe that looks like a game. Pick the folder the game is installed in, or use Add Game and pick its exe.
- A launcher's game that Scan for Games doesn't find: check that launcher is ticked under Launcher Integrations in Settings > Launchers.
- Something that isn't a game keeps being offered: press **Ignore** beside it in the list, and it isn't offered again.
