# How artwork is found

A game has three pictures, and each has its own card on Edit Game's **Artwork** tab (Game Details > Settings > Artwork):

- **Hero Banner**: the wide picture behind the game's name on Game Details and in the Library's Showcase view. 3840 by 1240 from Steam where it has one (sharp on a 4K TV), else about 1920 by 620.
- **Poster**: the vertical picture on library cards. Tall, 2 by 3.
- **Icon**: the small square one in the tray menu and the list view.

Each card says whether the picture is **Automatic** (found for the game) or **Custom** (a file you chose). **Choose Image...** makes it Custom; so does dropping a picture file on the card. When a poster or banner picture isn't the right shape, a window asks which part to show: drag the frame (or use the arrow keys), zoom with the slider or + and -, and press **Use This Crop**. **Adjust...** on a Custom card opens it again with the whole picture. **Use Automatic** puts the automatic one back, and **Find again** (Automatic pictures only) looks for it again. Game Details shows the whole hero banner at the size it opens at; widen the window and it trims the bottom of the banner, as the Hero banner card's bottom strip shows. Banners are shown at their full resolution, up to Steam's 3840 by 1240, so they stay sharp on large and high-DPI screens. The icon can also be an exe, which gives its icon.

A poster or icon you chose yourself before 1.7.6 shows as Automatic, because nothing marked it as yours then. It stays as it is until you press **Use Automatic** or **Find again**, or run Refresh All Game Posters, which replace it with the automatic picture. Choose the picture again and it is marked Custom from then on.

## Hero banners

The hero banner is Steam's own wide hero banner for the game's App ID, from the same Steam servers as its poster: its 3840-wide one when Steam has it, else its 1920-wide one. A 1920 banner kept from before is replaced by Steam's 3840 one in the background, the next time the game shows; the Showcase view uses it as sharp as your screen needs (3840 on a 4K TV, 1920 on a 1080p one). If Steam has none and you have given TrayTrigger a SteamGridDB key, SteamGridDB's hero banner for that App ID is used, and for a game with no Steam listing one is searched for by name (a title that doesn't closely match is refused). A game with no hero banner shows its poster, blurred, behind its name. The Showcase view looks for the selected game's banner the same way, once you have stayed on the game for a moment, so a game you have never opened in Game Details gets its banner there too. A game nothing was found for is not asked about again for a week, unless you have since added a SteamGridDB key; **Find again** asks at once. A hero banner you choose is kept with your posters and goes with a backup.

## Posters: sources, in order

- A custom cover you chose in Edit Game. Always wins.
- Steam's official vertical poster for the game's linked App ID. This is what most games end up with.
- SteamGridDB community art, if you enabled it and added an API key. Useful for new, indie, or unreleased games that Steam has no poster for yet, and for non-Steam games. When RAWG is enabled, its official title for the game is searched first, which finds art the scanner's folder name often misses.
- The icon extracted from the exe, shown on a generated background if nothing better exists.

Posters are loaded as wide as the largest card shows them on your screen, so they are sharp everywhere without holding pixels you can't see: an Extra Large card as you point at it, at Windows' display scaling (Settings > System > Display > Scale). That is 260 pixels at 100%, 390 at 150%, 520 at 200%, and at most 600, the width of most posters. A poster smaller than that is shown at its own size, not stretched, and the file itself is never changed. On a PC with 8 GB of memory or less they are loaded at most 368 wide. A new scaling takes effect when you restart TrayTrigger. While a game runs, the posters are let go of and read again afterwards (see How a game is launched, While the game runs).

## Linking a game to Steam

- Games added by the Steam scanner are linked automatically.
- For everything else, TrayTrigger searches the Steam store by name when the game is added, if online title search is on.
- To fix a wrong match, open the game's details and use the Steam menu on the About card > Change Match..., or open Edit Game > Identity & Library > Online Match and click Change Match... to search the Steam store and pick the right listing. Or click **Enter an App ID**, type the one from the store page URL, and click Fetch by ID. Tick what a new match may replace (Title, Genre, Poster) before you pick it; Undo puts back what it changed until you save.

## Pointing at a card

In Poster Grid, Extra Large and Compact Icons, a card grows slightly while you point at it or its right-click menu is open, and its heart shows in the top-right corner on a favorite, or on any other game while you point at it. With Windows' Animation effects turned off, the card doesn't grow. With Show details on hover turned on, Poster Grid and Extra Large work as described below instead.

## Show details on hover

Turn it on with the eye button beside the view buttons above the library, or in Settings > Library & Art. In Poster Grid and Extra Large, each card then shows only its artwork. Point at a card, Tab to it, or right-click it, and the art zooms in while its badges, title, playtime and Play button appear. The card itself stays the same size.

- Choose what stays on every card under the checkbox in Settings > Library & Art: the launcher logo, category, HIDDEN, PLAYING and NOT INSTALLED (or MISSING) tags, a favorite's heart, the title, playtime and last played date. Anything ticked stays on screen, and the rest waits for the pointer. Out of the box only the PLAYING tag stays.
- A game that isn't installed always stays dimmed, and the Play button always waits until you point at the card.
- A game with no poster keeps its icon and name, since there's no art to recognize it by.
- Favorite a game from its right-click menu, or click the heart while you point at the card. Tab and the arrow keys never stop on the heart; from the keyboard, the menu key opens the menu.
- With Windows' Animation effects turned off, the art doesn't zoom and the details appear without fading.

## Refresh All Game Posters

Re-checks every game, including ones that already have a cover. Use it after a game you added before release has launched on Steam. Games with no Steam listing and no poster are searched on SteamGridDB by name. A new SteamGridDB key runs it for you as soon as the key checks out.

## Where art is stored

Downloaded posters and extracted icons are cached under the local app data folder shown in Settings > Diagnostics & Storage; hero banners are kept in a Heroes folder beside them, and the Media tab's trailer stills, screenshots and trailer pages in a Media folder (with WebView2's own files, for the trailer viewer, in a WebView2 folder). Clearing the cache forces everything to download again. Posters and hero banners you chose are kept with the covers and included in a backup.

> SteamGridDB needs a free API key from steamgriddb.com; see SteamGridDB and RAWG keys for getting one. The key is stored encrypted in your settings file and only sent to SteamGridDB.
