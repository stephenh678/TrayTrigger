using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// The Tools section's rules with no UI or disk access, so they are unit-testable: sort options,
/// view modes, category tabs, search, which tab a new tool lands in, and which targets may become
/// a tool. Categories follow <see cref="LibraryConstants.NormalizeCategory"/> like games do, with the
/// two game tabs' names reserved too (<see cref="NormalizeCategory"/>), and the set of tool
/// categories is built only from tools.
/// </summary>
public static class ToolCatalog
{
    // Same labels as the Library's sort list, so the two dropdowns read the same.
    public const string SortAlphabetical = "Alphabetical (A - Z)";
    public const string SortAlphabeticalDescending = "Alphabetical (Z - A)";
    public const string SortFavoritesFirst = "Favorites First (A - Z)";
    /// <summary>The tools started last first (<see cref="ToolEntry.LastUsedUtc"/>); never started, A to Z, after them.</summary>
    public const string SortRecentlyUsed = "Recently Used";
    /// <summary>Tools that start with games, then those that close for games, then the rest, each A to Z.</summary>
    public const string SortWithGamesFirst = "With Games First (A - Z)";
    /// <summary>The tools added last first (<see cref="ToolEntry.AddedUtc"/>); ones added before it was recorded, A to Z, after them.</summary>
    public const string SortRecentlyAdded = "Recently Added";

    /// <summary>The tray's Tools submenu orders (Settings > Tray Menu), each with its direction in its name.</summary>
    public static readonly IReadOnlyList<string> SortOptions =
        [SortAlphabetical, SortAlphabeticalDescending, SortFavoritesFirst, SortRecentlyUsed, SortWithGamesFirst, SortRecentlyAdded];

    // The Tools page's sort box names what a sort orders by, as the Library's does: the arrow beside it says which way.
    public const string PageSortName = "Name";
    public const string PageSortFavoritesFirst = "Favorites First";
    public const string PageSortWithGamesFirst = "With Games First";
    /// <summary>By <see cref="TypeLabel"/>, A to Z (the List view's Type column).</summary>
    public const string PageSortType = "Type";
    /// <summary>By category, A to Z (the List view's Category column).</summary>
    public const string PageSortCategory = "Category";
    /// <summary>Tools with a hotkey first, by their keys A to Z; those without one after them both ways (the Hotkey column).</summary>
    public const string PageSortHotkey = "Hotkey";

    public static readonly IReadOnlyList<string> PageSortOptions =
        [PageSortName, PageSortType, PageSortCategory, PageSortFavoritesFirst, PageSortWithGamesFirst, SortRecentlyUsed, SortRecentlyAdded, PageSortHotkey];

    /// <summary>
    /// A saved Tools page sort as its box names it now, and whether it runs reversed. The names before 2.0.0-beta.2
    /// carried their direction ("Alphabetical (Z - A)"); each becomes its sort, reversed where the old one ran the
    /// other way. A name the box doesn't offer is Name, A to Z.
    /// </summary>
    public static (string Option, bool Reversed) NormalizePageSortOption(string? saved, bool savedReversed = false)
    {
        string? trimmed = saved?.Trim();
        string? page = PageSortOptions.FirstOrDefault(o => string.Equals(o, trimmed, StringComparison.OrdinalIgnoreCase));
        if (page != null) return (page, savedReversed);
        return trimmed switch
        {
            SortAlphabeticalDescending => (PageSortName, true),
            SortFavoritesFirst => (PageSortFavoritesFirst, false),
            SortWithGamesFirst => (PageSortWithGamesFirst, false),
            _ => (PageSortName, false),
        };
    }

    /// <summary>Which way a Tools page sort runs before it is reversed: names A to Z; Recently Used and Recently
    /// Added newest first. Favorites First and With Games First say it of the order under the group.</summary>
    public static bool IsNaturallyAscending(string? pageOption) =>
        pageOption is PageSortName or PageSortFavoritesFirst or PageSortWithGamesFirst or PageSortType or PageSortCategory or PageSortHotkey;

    /// <summary>What a tool is, as the List view's Type column says it: a Store app, a script (.bat, .cmd, .ps1), or a program.</summary>
    public static string TypeLabel(ToolEntry tool) => IsStoreApp(tool) ? "Store app" : IsScript(tool) ? "Script" : "Program";

    public const string ViewLargeIcons = "Large Icons";
    public const string ViewSmallIcons = "Small Icons";
    public const string ViewList = "List";
    /// <summary>The picked tool large over its own icon, and a strip of the others, as the Library's Showcase is of games.</summary>
    public const string ViewShowcase = "Showcase";

    public static readonly IReadOnlyList<string> ViewModes = [ViewLargeIcons, ViewSmallIcons, ViewList, ViewShowcase];

    /// <summary>
    /// Whether two tools start the same thing: the same program with the same arguments. What "already
    /// in Tools" means when adding one, and which running copy a tool with arguments comes back to.
    /// </summary>
    public static bool IsSameLaunch(ToolEntry a, ToolEntry b) =>
        IsStoreApp(a) == IsStoreApp(b)
        && (IsStoreApp(a)
            ? string.Equals(a.AppId.Trim(), b.AppId.Trim(), StringComparison.OrdinalIgnoreCase)
            : string.Equals(a.TargetPath?.Trim(), b.TargetPath?.Trim(), StringComparison.OrdinalIgnoreCase))
        && string.Equals(a.Arguments?.Trim() ?? string.Empty, b.Arguments?.Trim() ?? string.Empty, StringComparison.Ordinal);

    /// <summary>Why a game dropped on the Tools page isn't added: games belong in the Library, which Scan for Games already fills.</summary>
    public const string IsAGameReason = "it's a game; add it from the Library with Scan for Games";

    /// <summary>A shortcut that starts a Steam game (a steam://rungameid link, or steam.exe -applaunch) is a game, not a tool.</summary>
    public static string? GameReason(ShortcutResolution shortcut) => shortcut.IsSteamUrl ? IsAGameReason : null;

    /// <summary>A Store app that Gaming Services knows as a game (Game Pass, a Store game) is a game, not a tool.</summary>
    public static string? GameReason(string appId, Func<string, bool> isXboxGame) => isXboxGame(appId) ? IsAGameReason : null;

    /// <summary>
    /// A program inside an installed Game Pass or Store (GDK) game's folders is that game: it can't start
    /// without its package identity, and the Library already imports it.
    /// </summary>
    public static string? GameReason(string programPath, IEnumerable<string?> gameFolders)
    {
        string path = programPath.Trim();
        return gameFolders.Any(folder => IsInFolder(path, folder)) ? IsAGameReason : null;
    }

    private static bool IsInFolder(string path, string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return false;
        string prefix = Path.TrimEndingDirectorySeparator(folder.Trim()) + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The scripts a tool can be. Each always runs through its own interpreter (ToolLauncherService.BuildScriptStartInfo), never by file association.</summary>
    public static readonly IReadOnlyList<string> ScriptExtensions = [".bat", ".cmd", ".ps1"];

    public static bool IsScriptPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && ScriptExtensions.Contains(Path.GetExtension(path.Trim()), StringComparer.OrdinalIgnoreCase);

    /// <summary>A script tool (.bat, .cmd, .ps1) rather than a program or a Store app.</summary>
    public static bool IsScript(ToolEntry tool) => !IsStoreApp(tool) && IsScriptPath(tool.TargetPath);

    /// <summary>A Store app, started by its app ID, rather than a program (.exe).</summary>
    public static bool IsStoreApp(ToolEntry tool) => !string.IsNullOrWhiteSpace(tool.AppId);

    /// <summary>
    /// A program (.exe) can start and close with games. A script already has pre-launch scripts, and a
    /// Store app can't be told apart when it is already running: starting it again would bring it in
    /// front of the game.
    /// </summary>
    public static bool CanStartWithGames(ToolEntry tool) => !IsStoreApp(tool) && !IsScript(tool);

    /// <summary>Ticked to start with games, and able to (<see cref="CanStartWithGames"/>).</summary>
    public static bool StartsWithGames(ToolEntry tool) => tool.StartWithGames && CanStartWithGames(tool);

    /// <summary>
    /// Ticked to close for games, and able to: a program that doesn't also start with games. Edit Tool
    /// never saves both; in a hand-edited tools.json Start wins, since closing a tool and then starting
    /// it again for the same game would be pointless.
    /// </summary>
    public static bool ClosesForGames(ToolEntry tool) => tool.CloseForGames && !tool.StartWithGames && CanStartWithGames(tool);

    /// <summary>
    /// Whether a tool's start/close-with-games setting applies to this game: always when the tool has no
    /// collections picked, otherwise only when the game is in one of them (names compare without regard
    /// to case, as collection names do everywhere).
    /// </summary>
    public static bool AppliesToGame(ToolEntry tool, GameEntry game)
    {
        if (tool.OnlyForCollections is not { Count: > 0 } only) return true;
        if (game.Collections is not { Count: > 0 } mine) return false;
        foreach (var name in only)
        {
            foreach (var m in mine)
            {
                if (string.Equals(name, m, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    /// <summary>Starts with games or closes for them: the tools with a game icon on their card and a game tab of their own.</summary>
    public static bool IsWithGames(ToolEntry tool) => StartsWithGames(tool) || ClosesForGames(tool);

    /// <summary>
    /// A Squirrel-installed app (Discord, Slack, GitHub Desktop): its Start menu shortcut runs the
    /// Update.exe in the app's folder with --processStart "App.exe", which starts the app from a
    /// versioned app-x.y.z folder beside it and exits. Finding the app running means looking for that
    /// program under that folder, not for Update.exe. The folder and the program's name, or null for
    /// any other tool.
    /// </summary>
    public static (string Folder, string ProcessName)? SquirrelApp(ToolEntry tool)
    {
        if (IsStoreApp(tool)) return null;
        string target = tool.TargetPath?.Trim() ?? string.Empty;
        if (!string.Equals(Path.GetFileName(target), "Update.exe", StringComparison.OrdinalIgnoreCase)) return null;
        var match = SquirrelProcessStart.Match(tool.Arguments ?? string.Empty);
        if (!match.Success) return null;
        string? folder = Path.GetDirectoryName(target);
        if (string.IsNullOrEmpty(folder)) return null;
        string name = match.Groups["app"].Value;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        return (folder, Path.GetFileNameWithoutExtension(name));
    }

    /// <summary>--processStart App.exe, --processStart=App.exe, --processStart "App Name.exe", or Squirrel's --processStartAndWait.</summary>
    private static readonly Regex SquirrelProcessStart = new(
        @"--processStart(?:AndWait)?(?:=|\s+)(?:""(?<app>[^""]+)""|(?<app>\S+))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// A tool's category, by the Library's rules (<see cref="LibraryConstants.NormalizeCategory"/>). The Start with
    /// Games and Close with Games tabs are gone (the filter flyout has both), so those names are ordinary categories now.
    /// </summary>
    public static string NormalizeCategory(string? category) => LibraryConstants.NormalizeCategory(category);

    /// <summary>"Wait before starting the game": the seconds it starts at, and the range Edit Tool accepts.</summary>
    public const int DefaultWaitSeconds = 5;
    public const int MinWaitSeconds = 1;
    public const int MaxWaitSeconds = 60;

    /// <summary>What the list view and search show for where a tool starts from: the program's path, or the Store app's ID.</summary>
    public static string LaunchDisplay(ToolEntry tool) => IsStoreApp(tool) ? $"Store app: {tool.AppId.Trim()}" : tool.TargetPath;

    private const string AppsFolderPrefix = @"shell:AppsFolder\";

    /// <summary>The shell path a Store app's icon is read through. Also what a tool hands the icon cache as its icon source.</summary>
    public static string AppsFolderPath(string appId) => AppsFolderPrefix + appId.Trim();

    /// <summary>The app ID in a path made by <see cref="AppsFolderPath"/>, or null for anything else (a file path, say).</summary>
    public static string? AppIdFromAppsFolderPath(string? path) =>
        path != null && path.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase) && ValidateAppId(path[AppsFolderPrefix.Length..]) == null
            ? path[AppsFolderPrefix.Length..].Trim()
            : null;

    /// <summary>
    /// "&lt;PackageName&gt;_&lt;PublisherId&gt;!&lt;ApplicationId&gt;", as the package manifest schema allows each
    /// part. Strict on purpose: tools.json is user-editable and the ID ends up on explorer.exe's
    /// command line when activation falls back to shell:AppsFolder, so no quote, space, slash or
    /// switch may get through.
    /// </summary>
    private static readonly Regex AppIdPattern = new(
        @"^(?<name>[A-Za-z0-9.\-]{3,50})_(?<publisher>[A-Za-z0-9]{13})!(?<app>[A-Za-z][A-Za-z0-9]*(\.[A-Za-z][A-Za-z0-9]*)*)$",
        RegexOptions.CultureInvariant);

    /// <summary>Why <paramref name="appId"/> can't be a Store app tool, or null when it is a well-formed app ID.</summary>
    public static string? ValidateAppId(string? appId)
    {
        string id = appId?.Trim() ?? string.Empty;
        if (id.Length == 0) return "it has no app ID";
        var match = AppIdPattern.Match(id);
        if (!match.Success || match.Groups["app"].Length > 64) return "its app ID isn't a Store app ID";
        return null;
    }

    /// <summary>The package family name ("Microsoft.GamingApp_8wekyb3d8bbwe") of a well-formed app ID, else null.</summary>
    public static string? PackageFamilyNameOf(string? appId) =>
        ValidateAppId(appId) == null ? appId!.Trim()[..appId!.Trim().IndexOf('!')] : null;

    /// <summary>A stored sort option, or A to Z when it is blank or not one of <see cref="SortOptions"/>.</summary>
    public static string NormalizeSortOption(string? option) =>
        SortOptions.FirstOrDefault(o => string.Equals(o, option?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? SortAlphabetical;

    /// <summary>A stored view mode, or Large Icons when it is blank or not one of <see cref="ViewModes"/>.</summary>
    public static string NormalizeViewMode(string? mode) =>
        ViewModes.FirstOrDefault(m => string.Equals(m, mode?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? ViewLargeIcons;

    /// <summary>Orders two tools for <paramref name="sortOption"/>, a tray order or a Tools page one, turned round
    /// when <paramref name="reversed"/>. The favorites, or the tools that go with games, stay first either way, and so
    /// do tools with a time ahead of those without one. Names compare case-insensitively, as the Library's do.</summary>
    public static int Compare(ToolEntry a, ToolEntry b, string? sortOption, bool reversed = false)
    {
        int direction = reversed ? -1 : 1;
        int byName = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        switch (sortOption?.Trim())
        {
            case PageSortType:
                return StringComparer.OrdinalIgnoreCase.Compare(TypeLabel(a), TypeLabel(b)) is int type and not 0 ? direction * type : byName;
            case PageSortCategory:
                return StringComparer.OrdinalIgnoreCase.Compare(NormalizeCategory(a.Category), NormalizeCategory(b.Category)) is int category and not 0
                    ? direction * category : byName;
            case PageSortHotkey:
                string keysA = HotkeyManager.Normalize(a.Hotkey) ?? string.Empty, keysB = HotkeyManager.Normalize(b.Hotkey) ?? string.Empty;
                if (keysA.Length == 0 || keysB.Length == 0) return keysA.Length == keysB.Length ? byName : keysA.Length == 0 ? 1 : -1;
                return StringComparer.OrdinalIgnoreCase.Compare(keysA, keysB) is int keys and not 0 ? direction * keys : byName;
        }
        string option = sortOption?.Trim() switch
        {
            PageSortName => SortAlphabetical,
            PageSortFavoritesFirst => SortFavoritesFirst,
            PageSortWithGamesFirst => SortWithGamesFirst,
            _ => NormalizeSortOption(sortOption),
        };
        switch (option)
        {
            case SortAlphabeticalDescending:
                return -direction * byName;
            case SortFavoritesFirst:
                int favorites = b.IsFavorite.CompareTo(a.IsFavorite);
                return favorites != 0 ? favorites : direction * byName;
            case SortRecentlyUsed:
                return NewestFirst(a.LastUsedUtc, b.LastUsedUtc, direction) is int used and not 0 ? used : byName;
            case SortRecentlyAdded:
                return NewestFirst(a.AddedUtc, b.AddedUtc, direction) is int added and not 0 ? added : byName;
            case SortWithGamesFirst:
                int role = WithGamesRank(a).CompareTo(WithGamesRank(b));
                return role != 0 ? role : direction * byName;
            default:
                return direction * byName;
        }
    }

    /// <summary>The later time first (the earlier when <paramref name="direction"/> is -1); a missing time after any
    /// time both ways; 0 when both are missing or equal.</summary>
    private static int NewestFirst(DateTime? a, DateTime? b, int direction) =>
        a is { } x ? (b is { } y ? direction * y.CompareTo(x) : -1) : (b is null ? 0 : 1);

    /// <summary>0 for a tool that starts with games, 1 for one that closes for them, 2 for the rest.</summary>
    private static int WithGamesRank(ToolEntry tool) => StartsWithGames(tool) ? 0 : ClosesForGames(tool) ? 1 : 2;

    public static IEnumerable<ToolEntry> Sort(IEnumerable<ToolEntry> tools, string? sortOption) => Sort(tools, t => t, sortOption);

    /// <summary>Sorts anything that carries a tool (a card, say) by that tool.</summary>
    public static IEnumerable<T> Sort<T>(IEnumerable<T> items, Func<T, ToolEntry> toolOf, string? sortOption, bool reversed = false)
    {
        // List.Sort is not stable; ties (same name) keep their input order through the index.
        var indexed = items.Select((item, index) => (item, index)).ToList();
        indexed.Sort((x, y) =>
        {
            int c = Compare(toolOf(x.item), toolOf(y.item), sortOption, reversed);
            return c != 0 ? c : x.index.CompareTo(y.index);
        });
        return indexed.Select(x => x.item);
    }

    /// <summary>One tool's categories in order: its first, then the extras it was added to, each once.</summary>
    public static IReadOnlyList<string> CategoriesOf(ToolEntry tool) => LibraryConstants.CategoriesOf(tool.Category, tool.ExtraCategories);

    /// <summary>
    /// Sets a tool's categories from a list in order: the first becomes <see cref="ToolEntry.Category"/>, the rest its
    /// extras. An empty list leaves it Uncategorized. Repeats and Uncategorized are dropped.
    /// </summary>
    public static void SetCategories(ToolEntry tool, IEnumerable<string> categories) =>
        (tool.Category, tool.ExtraCategories) = LibraryConstants.SplitCategories(categories);

    /// <summary>
    /// A name typed into a tool's Change Category: what is wrong with it, or null when it can be a category. The Tools
    /// page's own tabs (All Tools, Favorites) can't be categories.
    /// </summary>
    public static string? ValidateNewCategoryName(string? name)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length == 0) return "Type a name for the category.";
        if (string.Equals(name, LibraryConstants.Uncategorized, StringComparison.OrdinalIgnoreCase))
            return "Remove every category to leave the tool Uncategorized.";
        if (string.Equals(name, LibraryConstants.AllCategory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "All Tools", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, LibraryConstants.FavoritesCategory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, LibraryConstants.HiddenCategory, StringComparison.OrdinalIgnoreCase))
            return $"\"{name}\" is a Tools tab. Pick a different name for the category.";
        return null;
    }

    /// <summary>
    /// The full-screen Library shows the tool on its Apps tab. Not every tool works from the couch, so it is the person's
    /// choice, made on the Tools page (Show in Full Screen), never from full screen.
    /// </summary>
    public static bool IsInFullScreen(ToolEntry tool) => tool.ShowInFullScreen;

    /// <summary>A batch Show in Full Screen turns it on for all unless every one already has it, as Favorites does.</summary>
    public static bool ShouldShowAllInFullScreen(IEnumerable<ToolEntry> tools) => !tools.All(t => t.ShowInFullScreen);

    /// <summary>The distinct categories the tools use, first or extra, A to Z, spelled as the first tool that uses each.</summary>
    public static IReadOnlyList<string> CategoriesOf(IEnumerable<ToolEntry> tools) =>
        tools.SelectMany(CategoriesOf)
             .Distinct(StringComparer.OrdinalIgnoreCase)
             .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
             .ToList();

    /// <summary>All Tools, Favorites, then each category A to Z. Starts with games and Closes for games are filters, not tabs.</summary>
    public static IReadOnlyList<string> TabsFor(IEnumerable<ToolEntry> tools)
    {
        var list = tools as IReadOnlyCollection<ToolEntry> ?? tools.ToList();
        return
        [
            LibraryConstants.AllCategory,
            LibraryConstants.FavoritesCategory,
            .. CategoriesOf(list),
        ];
    }

    public static bool IsInTab(ToolEntry tool, string? tab)
    {
        if (string.IsNullOrWhiteSpace(tab) || string.Equals(tab, LibraryConstants.AllCategory, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(tab, LibraryConstants.FavoritesCategory, StringComparison.OrdinalIgnoreCase)) return tool.IsFavorite;
        return CategoriesOf(tool).Any(c => string.Equals(c, tab, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Search matches the name, any category, target path or Store app ID, case-insensitively. Blank matches everything.</summary>
    public static bool MatchesSearch(ToolEntry tool, string? text, bool typos = false) =>
        // Every word in the name, a category, the path or the app id, as every search matches (docs/search-standard.md).
        SearchQuery.Parse(text).Matches(tool.Name, [.. CategoriesOf(tool), tool.TargetPath, tool.AppId], typos);

    /// <summary>Whether the box reads a word one typo off: only when no tool matches as typed.</summary>
    public static bool SearchNeedsTypos(IEnumerable<ToolEntry> tools, string? text) =>
        SearchQuery.Parse(text) is { HasTypoWords: true } && !tools.Any(t => MatchesSearch(t, text));

    /// <summary>A tool added while a category tab is selected goes into that category; from All or Favorites it is Uncategorized.</summary>
    public static string CategoryForNewTool(string? selectedTab) => NormalizeCategory(selectedTab);

    /// <summary>
    /// Why <paramref name="target"/> can't be a tool, or null when it can: only an existing .exe or
    /// script (.bat, .cmd, .ps1) on a local drive, by its full path. Links, network shares and mapped
    /// network drives, relative paths and other files are refused - a program is launched through the
    /// shell and a script through its interpreter, so anything else would run by file association, or
    /// resolve to a different file than the one checked.
    /// </summary>
    public static string? ValidateTarget(string? target, Func<string, bool>? fileExists = null, Func<string, bool>? isOnNetworkDrive = null)
    {
        fileExists ??= File.Exists;
        isOnNetworkDrive ??= IsOnNetworkDrive;
        string path = target?.Trim() ?? string.Empty;
        if (path.Length == 0) return "it has no target";
        if (path.Contains("://", StringComparison.Ordinal)) return "it's a link - Tools only take programs and scripts";
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) || isOnNetworkDrive(path))
            return "it points at a network location - copy it locally first";
        if (!Path.IsPathFullyQualified(path)) return "it isn't the full path to a program or script";

        string extension = Path.GetExtension(path);
        if (!string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase) && !IsScriptPath(path))
            return "it doesn't point at a program (.exe) or a script (.bat, .cmd, .ps1)";
        // Command Prompt expands %NAME% in its command line before it reads quotes, so it could run a different file.
        if (path.Contains('%') && (string.Equals(extension, ".bat", StringComparison.OrdinalIgnoreCase) || string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase)))
            return "its path has a % sign, which Command Prompt would change";
        if (!fileExists(path)) return "its file doesn't exist";
        return null;
    }

    /// <summary>A drive letter mapped to a network share. False when the drive can't be read.</summary>
    private static bool IsOnNetworkDrive(string path)
    {
        try
        {
            string? root = Path.GetPathRoot(path);
            return !string.IsNullOrEmpty(root) && Path.IsPathFullyQualified(root) && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (Exception)
        {
            // A path that cannot be parsed is not a network one.
            return false;
        }
    }

    /// <summary>
    /// The working folder once a tool points at a new program: the new program's folder when the
    /// current one is blank, gone, or was just the old program's own folder; a folder the user chose
    /// elsewhere is kept.
    /// </summary>
    public static string WorkingDirectoryAfterRetarget(string? workingDirectory, string? oldTarget, string newTarget, Func<string, bool>? directoryExists = null)
    {
        directoryExists ??= Directory.Exists;
        string current = workingDirectory?.Trim() ?? string.Empty;
        string oldFolder = string.IsNullOrWhiteSpace(oldTarget) ? string.Empty : Path.GetDirectoryName(oldTarget.Trim()) ?? string.Empty;
        bool followsProgram = current.Length == 0
            || !directoryExists(current)
            || string.Equals(Path.TrimEndingDirectorySeparator(current), Path.TrimEndingDirectorySeparator(oldFolder), StringComparison.OrdinalIgnoreCase);
        return followsProgram ? Path.GetDirectoryName(newTarget) ?? string.Empty : current;
    }

    /// <summary>A tool's name from a dropped file: the file name without its extension or a " - Shortcut" suffix.</summary>
    public static string NameFromFile(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path)?.Trim() ?? string.Empty;
        foreach (string suffix in new[] { " - Shortcut", "_Shortcut" })
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^suffix.Length].Trim();
            }
        }
        return name.Length == 0 ? "Unnamed Tool" : name;
    }

    /// <summary>A batch favorite toggle: adds them all unless every one is already a favorite, then removes them all.</summary>
    public static bool ShouldFavoriteAll(IEnumerable<ToolEntry> tools) => !tools.All(t => t.IsFavorite);

    /// <summary>
    /// A batch Run as Administrator toggle: ticks them all unless every one already runs as admin, then
    /// unticks them all. Store apps can't be started elevated, so only programs count.
    /// </summary>
    public static bool ShouldRunAllAsAdmin(IEnumerable<ToolEntry> tools) => !tools.Where(t => !IsStoreApp(t)).All(t => t.RunAsAdmin);

    /// <summary>The category the batch dialog starts with: the shared one when every tool has the same, else blank.</summary>
    public static string CommonCategory(IEnumerable<ToolEntry> tools)
    {
        var categories = tools.Select(t => NormalizeCategory(t.Category)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return categories.Count == 1 ? categories[0] : string.Empty;
    }

    public static HotkeyBinding HotkeyBindingFor(ToolEntry tool) =>
        new(tool.Id, tool.Name, tool.Hotkey, HotkeyOwnerKind.Tool);
}
