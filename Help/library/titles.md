# How titles are detected

When you add a game from an exe, a shortcut, or a folder scan, TrayTrigger has to guess its proper name. These settings control that guess.

## The local guess

- The exe's own metadata often carries a product name. If it does, that is used first.
- Otherwise the name comes from the file name or the parent folder, cleaned up: version numbers, "x64", "Shipping", and similar tokens are stripped, and capitalisation is normalised.
- The exe wins over the parent folder when the two disagree, because a folder name is the more often mangled of the two: a game unpacked into "Fatekeeper-SomeSite" or "Mortal-Shell-Ii-SomeSite" still carries the real title inside the exe. The folder name remains the fallback whenever the exe yields nothing useful.
- Games added from a launcher skip all of this. Steam, GOG, EA, Epic, Ubisoft, Xbox, Battle.net, Rockstar, Amazon Games and itch.io each tell TrayTrigger the game's real name, and that beats any guess made from the files.

## Online title search

- With Search official game titles online on, the local guess is sent to the Steam store search and the best match provides the official title and Steam App ID. That also unlocks posters and store info.
- Matching sensitivity sets how close the match must be. Higher is stricter and makes fewer wrong matches but leaves more games unlinked. Lower matches more games but risks a wrong one, especially for short or generic names.
- Only the guessed title is sent. No file paths or other information leave your PC.

## Categories from store genres

With Automatically categorize on, a newly added game that matched a Steam listing is placed in a category named after its primary genre, such as Action or Strategy, instead of Uncategorized. Existing games are not changed.

Under it, **Add every store genre as a category** (off to begin with) gives a game every genre its store lists as a category too, after its own, when it's added or you refresh it (Refresh Poster & Game Info, or Refresh All Game Info in Settings > Library & Art > Art & Info Sources for every game). A game then shows on each of those tabs; its card, sort and tray menu keep its first category. Take a genre off in Change Category; refreshing the game adds it again.

## Fixing a wrong result

Open Edit Game. Type the correct name, or use Identity & Library > Online Match: Change Match... picks the right Steam listing, and Enter an App ID takes one from the store page URL (click Fetch by ID). The ticked boxes (Title, Genre, Poster) are what it replaces. Fetch name from exe re-runs the local guess. A game needs a title: with the box empty, Save says "Type a title for the game." under it and keeps Edit Game open.
