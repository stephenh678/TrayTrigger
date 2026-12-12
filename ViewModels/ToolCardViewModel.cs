using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

/// <summary>One tool on the Tools page and in the tray's Tools submenu.</summary>
public sealed class ToolCardViewModel : ViewModelBase
{
    private BitmapImage? _iconImage;
    private bool _isMissing;
    private bool _iconLoaded;

    /// <param name="readNow">False at startup: the Tools page reads the icon and checks the program in the background (<see cref="ApplyIcon"/>, <see cref="SetMissing"/>).</param>
    public ToolCardViewModel(ToolEntry tool, ToolsViewModel owner, bool readNow = true)
    {
        Tool = tool;
        LaunchCommand = new RelayCommand(() => owner.Launch(this));
        ToggleFavoriteCommand = new RelayCommand(() => owner.ToggleFavorite(this));
        ToggleShowInFullScreenCommand = new RelayCommand(() => owner.ToggleShowInFullScreen(this));
        EditCommand = new RelayCommand(() => owner.EditFromMenu(this));
        RenameCommand = new RelayCommand(() => owner.Rename(this));
        ChangeCategoryCommand = new RelayCommand(() => owner.ChangeCategory(this));
        ChangeIconCommand = new RelayCommand(() => owner.ChangeIcon(this));
        OpenFolderCommand = new RelayCommand(() => owner.OpenFolder(this));
        RemoveCommand = new RelayCommand(() => owner.Remove(this));
        ToggleRunAsAdminCommand = new RelayCommand(() => owner.ToggleRunAsAdmin(this));
        if (readNow) Refresh();
    }

    public ToolEntry Tool { get; }

    public string Id => Tool.Id;
    public string Name => Tool.Name;
    public string Category => ToolCatalog.NormalizeCategory(Tool.Category);
    public string TargetPath => Tool.TargetPath;
    /// <summary>The program's path, or the Store app's ID: the list view's "where it starts from" column.</summary>
    public string LaunchDisplay => ToolCatalog.LaunchDisplay(Tool);
    public bool IsStoreApp => ToolCatalog.IsStoreApp(Tool);
    /// <summary>A program (.exe): it has a file location and can run as administrator, which a Store app can't.</summary>
    public bool IsProgram => !IsStoreApp;
    /// <summary>A .bat, .cmd or .ps1 script (a kind of program here: it has a file location and can run as administrator).</summary>
    public bool IsScript => ToolCatalog.IsScript(Tool);
    public bool IsFavorite => Tool.IsFavorite;
    /// <summary>Shown on the full-screen Library's Apps tab (Show in Full Screen in its right-click menu).</summary>
    public bool ShowInFullScreen => Tool.ShowInFullScreen;
    public bool RunAsAdmin => Tool.RunAsAdmin && IsProgram;
    public bool StartsWithGames => ToolCatalog.StartsWithGames(Tool);
    public bool ClosesForGames => ToolCatalog.ClosesForGames(Tool);
    /// <summary>Starts with games or closes for them: the card shows <see cref="WithGamesGlyph"/>, with <see cref="WithGamesLabel"/> as its tooltip.</summary>
    public bool IsWithGames => ToolCatalog.IsWithGames(Tool);
    public string WithGamesLabel => WithGamesBase.Length == 0 ? string.Empty : WithGamesBase + WithGamesLimit;
    private string WithGamesBase => StartsWithGames ? "Starts with games" : ClosesForGames ? "Closes for games" : string.Empty;
    /// <summary>" in Voice, Co-op" for a tool limited to collections: the card must not read as every game.</summary>
    private string WithGamesLimit => Tool.OnlyForCollections is { Count: > 0 } only ? " in " + string.Join(", ", only) : string.Empty;
    /// <summary>The Library's controller for a tool that starts with games; the power symbol for one that is closed for them. Also on their tabs.</summary>
    public const string StartsWithGamesGlyph = Glyphs.Game;
    public const string ClosesForGamesGlyph = Glyphs.PowerButton;
    public string WithGamesGlyph => StartsWithGames ? StartsWithGamesGlyph : ClosesForGames ? ClosesForGamesGlyph : string.Empty;
    /// <summary>What Narrator reads for the card: the controller icon can't be seen, so its meaning is spoken.</summary>
    public string AccessibleName => IsWithGames ? $"{Name}, {WithGamesBase.ToLowerInvariant()}{WithGamesLimit}" : Name;
    public string FavoriteMenuLabel => IsFavorite ? "Remove from Favorites" : "Add to Favorites";
    public string HotkeyDisplay => HotkeyManager.Normalize(Tool.Hotkey) ?? string.Empty;

    /// <summary>True while this card's own right-click menu is open. The menu takes the mouse, so the card's
    /// hover state drops the moment it opens; Large and Small Icons keep the card lifted and its heart showing
    /// meanwhile, as the Library's cards do. UI state only.</summary>
    public bool IsContextMenuOpen
    {
        get => _isContextMenuOpen;
        set => SetProperty(ref _isContextMenuOpen, value);
    }
    private bool _isContextMenuOpen;

    // --- The List view's columns (ToolListColumns) ---

    /// <summary>Type: Program, Script or Store app.</summary>
    public string TypeLabel => ToolCatalog.TypeLabel(Tool);
    /// <summary>With Games: "Starts" or "Closes", with the collections it is limited to; a dash for neither.</summary>
    public string WithGamesColumn => StartsWithGames ? "Starts" + WithGamesLimit : ClosesForGames ? "Closes" + WithGamesLimit : "—";
    /// <summary>Last Used: "Today, 9:41 PM", "Yesterday, ...", a date, or "Never used".</summary>
    public string LastUsedDisplay => FormatLastUsed(Tool.LastUsedUtc, DateTime.Now);
    /// <summary>Hotkey: the keys, or a dash.</summary>
    public string HotkeyColumn => HotkeyDisplay.Length > 0 ? HotkeyDisplay : "—";

    internal static string FormatLastUsed(DateTime? usedUtc, DateTime now)
    {
        if (usedUtc is not { } utc) return "Never used";
        var local = utc.ToLocalTime();
        if (local.Date == now.Date) return $"Today, {local:t}";
        if (local.Date == now.Date.AddDays(-1)) return $"Yesterday, {local:t}";
        return local.ToString("MMM d, yyyy");
    }
    public bool HasHotkey => HotkeyDisplay.Length > 0;

    /// <summary>It was just opened: what shows when it was last used follows (the Showcase's facts, the List's Last Used).</summary>
    internal void NotifyUsed() => OnPropertyChanged(nameof(LastUsedDisplay));

    /// <summary>The tool has a hotkey, and Windows refused it at the last registration: another app holds that key.</summary>
    public bool IsHotkeyInactive
    {
        get => _isHotkeyInactive;
        internal set => SetProperty(ref _isHotkeyInactive, value);
    }
    private bool _isHotkeyInactive;

    public BitmapImage? IconImage
    {
        get => _iconImage;
        private set => SetProperty(ref _iconImage, value);
    }

    public bool HasIcon => IconImage != null;

    public bool IsMissing
    {
        get => _isMissing;
        private set => SetProperty(ref _isMissing, value);
    }

    public ICommand LaunchCommand { get; }
    public ICommand ToggleFavoriteCommand { get; }
    public ICommand ToggleShowInFullScreenCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand RenameCommand { get; }
    public ICommand ChangeCategoryCommand { get; }
    public ICommand ChangeIconCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand RemoveCommand { get; }
    public ICommand ToggleRunAsAdminCommand { get; }

    /// <summary>Re-reads the icon and the program's presence, and refreshes every binding.</summary>
    public void Refresh()
    {
        IconImage = LoadIcon(Tool.IconPath);
        _iconLoaded = true;
        RefreshState();
    }

    /// <summary>A tool's icon, 128 wide: sharp on Fullscreen mode's tiles, and drawn smaller everywhere else. Any thread.</summary>
    internal static BitmapImage? LoadIcon(string? path) => IconExtractorService.LoadBitmapSafely(path, decodePixelWidth: 128);

    /// <summary>The icon the startup read found; one read since (the tool was edited meanwhile) is newer and stays.</summary>
    internal void ApplyIcon(BitmapImage? icon)
    {
        if (_iconLoaded) return;
        IconImage = icon;
        _iconLoaded = true;
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Re-checks the program's (or Store app's) presence and refreshes every binding, for a change that leaves the icon alone.</summary>
    public void RefreshState()
    {
        IsMissing = IsGone(Tool);
        OnPropertyChanged(string.Empty);
    }

    /// <summary>
    /// The program isn't at its path, or the Store app isn't installed. Safe off the UI thread (the Tools page's check
    /// runs it there, since a path on a sleeping disk or a lost network share can take seconds to answer).
    /// </summary>
    internal static bool IsGone(ToolEntry tool) => IsGone(ToolCatalog.IsStoreApp(tool), tool.AppId, tool.TargetPath);

    /// <summary>The same, from a Store app's ID or a program's path read earlier (the Tools page's background check).</summary>
    internal static bool IsGone(bool storeApp, string? appId, string? targetPath) => storeApp
        ? !PackagedApps.IsInstalled(appId)
        : string.IsNullOrWhiteSpace(targetPath) || !File.Exists(targetPath);

    /// <summary>Marks the tool missing or present from a background check; only a change refreshes the card.</summary>
    internal void SetMissing(bool missing)
    {
        if (IsMissing == missing) return;
        IsMissing = missing;
        OnPropertyChanged(string.Empty);
    }
}
