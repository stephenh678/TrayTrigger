namespace TrayTrigger.ViewModels;

/// <summary>The launchers Scan for Games knows, as the first-scan choice and Settings' switches name them.</summary>
public enum DetectedLauncher
{
    Steam,
    Gog,
    Ea,
    Epic,
    Ubisoft,
    Xbox,
    BattleNet,
    Rockstar,
    Amazon,
    Itch
}

/// <summary>One launcher in the first scan's Game Launchers Found dialog: its name, logo, game count and whether to scan it.</summary>
public class DetectedLauncherOption : ViewModelBase
{
    public DetectedLauncher Launcher { get; }
    public string DisplayName { get; }
    public int GameCount { get; }
    public string SubLabel => $"{TrayTrigger.Services.EnglishText.Count(GameCount, "game")} found";

    /// <summary>Pack URI to this platform's logo under Assets/LauncherLogos.</summary>
    public string LogoUri { get; }

    private bool _isSelected = true;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }

    public DetectedLauncherOption(DetectedLauncher launcher, string displayName, int gameCount)
    {
        Launcher = launcher;
        DisplayName = displayName;
        GameCount = gameCount;
        LogoUri = $"pack://application:,,,/Assets/LauncherLogos/{LogoFileFor(launcher)}";
    }

    private static string LogoFileFor(DetectedLauncher launcher) => launcher switch
    {
        DetectedLauncher.Steam => "steam.png",
        DetectedLauncher.Gog => "gog_galaxy.png",
        DetectedLauncher.Ea => "ea_app.png",
        DetectedLauncher.Epic => "epic_games.png",
        DetectedLauncher.Ubisoft => "ubisoft_connect.png",
        DetectedLauncher.Xbox => "xbox.png",
        DetectedLauncher.BattleNet => "battlenet.png",
        DetectedLauncher.Rockstar => "rockstar_games.png",
        DetectedLauncher.Amazon => "amazon_games.png",
        DetectedLauncher.Itch => "itchio.png",
        _ => "steam.png"
    };
}
