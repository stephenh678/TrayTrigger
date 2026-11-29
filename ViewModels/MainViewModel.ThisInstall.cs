using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// About > This Install: what TrayTrigger is set to do on this PC, as counts of what is set (never effects).
/// Each figure opens the card that changes it. Worked out when About is shown, so it is current without
/// following every setting.
/// </summary>
public partial class MainViewModel
{
    /// <summary>The Settings and System cards the figures open (their headings, see LinksLandOnTheSettingTests).</summary>
    public const string UpdatesCardTitle = "Updates";
    public const string LauncherIntegrationsCardTitle = "Launcher Integrations";
    public const string ToolsCardTitle = "Tools";
    public const string ScriptsCardTitle = "Game Launch Scripts";
    public const string PerformancePresetCardTitle = "Performance Preset";
    public const string NewGameProfileCardTitle = "Profile for New Games";

    /// <summary>Shows a card on the System page by its heading, on its tab, outlined (MainWindow.ShowSystemCard).</summary>
    public event Action<string>? ShowSystemCardRequested;

    /// <summary>What a Performance Profile couldn't put back yet (App sets it from PerformanceProfileService).</summary>
    public Func<IReadOnlyList<string>>? PutBackWaiting { get; set; }

    public string InstallVersionDetail => ThisInstallSummary.VersionDetail(_settings.IncludePrereleaseUpdates,
        DiagnosticReportService.InstallKind(Environment.ProcessPath ?? string.Empty));

    private int TweaksApplied => _settings.TweaksAppliedByTrayTrigger.Count;
    public string SystemTweaksValue => ThisInstallSummary.TweaksValue(TweaksApplied);
    public string SystemTweaksDetail => ThisInstallSummary.TweaksDetail(TweaksApplied);

    private IEnumerable<GameEntry> LibraryGames => Games.Select(c => c.Game);
    public string ProfilesValue => ThisInstallSummary.ProfilesValue(
        LibraryGames.Count(g => g.PerformanceProfile == PerformanceProfileMode.Optimized),
        LibraryGames.Count(g => g.PerformanceProfile == PerformanceProfileMode.Aggressive));
    public string ProfilesDetail => ThisInstallSummary.ProfilesDetail(
        LibraryGames.Count(g => g.PerformanceProfile == PerformanceProfileMode.Off), _settings.NewGameProfile);

    public string LibraryDetail => ThisInstallSummary.LibraryDetail(LaunchersOn, _settings.ScanLocations.Count(l => l.IsEnabled));

    private int LaunchersOn => new[]
    {
        _settings.SteamIntegrationEnabled, _settings.GogIntegrationEnabled, _settings.EaIntegrationEnabled,
        _settings.EpicIntegrationEnabled, _settings.UbisoftIntegrationEnabled, _settings.XboxIntegrationEnabled,
        _settings.BattleNetIntegrationEnabled, _settings.RockstarIntegrationEnabled, _settings.AmazonIntegrationEnabled,
        _settings.ItchIntegrationEnabled,
    }.Count(on => on);

    public string ToolsValue => ThisInstallSummary.ToolsValue(_settings.EnableTools, Tools.Tools.Count);
    public string ToolsDetail => ThisInstallSummary.ToolsDetail(_settings.EnableTools,
        Tools.Tools.Count(t => t.Tool.StartWithGames || t.Tool.CloseForGames));

    public string ScriptsValue => ThisInstallSummary.ScriptsValue(_settings.EnableGameScripts, LibraryGames.Count(g => g.HasScripts));
    public string ScriptsDetail => ThisInstallSummary.ScriptsDetail(_settings.EnableGameScripts, _settings.ScriptDefaults.Enabled);

    private IReadOnlyList<string> PutBackItems
    {
        get
        {
            try { return PutBackWaiting?.Invoke() ?? []; }
            catch (Exception ex)
            {
                LoggingService.Swallowed("Main", ex, "reading what is waiting to be put back");
                return [];
            }
        }
    }
    public bool HasPutBackWaiting => PutBackItems.Count > 0;
    public string PutBackWaitingText => ThisInstallSummary.PutBackText(PutBackItems);

    /// <summary>The figures again: called when About is shown.</summary>
    private void RefreshThisInstall()
    {
        foreach (var name in new[]
                 {
                     nameof(InstallVersionDetail), nameof(SystemTweaksValue), nameof(SystemTweaksDetail), nameof(ProfilesValue),
                     nameof(ProfilesDetail), nameof(TotalGameCountDisplay), nameof(LibraryDetail), nameof(ToolsValue), nameof(ToolsDetail),
                     nameof(ScriptsValue), nameof(ScriptsDetail), nameof(HasPutBackWaiting), nameof(PutBackWaitingText),
                 })
            OnPropertyChanged(name);
    }

    public ICommand ShowUpdateSettingsCommand => _showUpdateSettings ??= new RelayCommand(() =>
    {
        SettingsVM.SelectedTab = SettingsCategoryTab.General;
        CurrentSection = NavSection.Settings;
        ShowSettingsCardRequested?.Invoke(UpdatesCardTitle);
    });
    private ICommand? _showUpdateSettings;

    public ICommand ShowLauncherSettingsCommand => _showLauncherSettings ??= new RelayCommand(() =>
    {
        SettingsVM.SelectedTab = SettingsCategoryTab.Launchers;
        CurrentSection = NavSection.Settings;
        ShowSettingsCardRequested?.Invoke(LauncherIntegrationsCardTitle);
    });
    private ICommand? _showLauncherSettings;

    public ICommand ShowToolSettingsCommand => _showToolSettings ??= new RelayCommand(() =>
    {
        SettingsVM.SelectedTab = SettingsCategoryTab.General;
        CurrentSection = NavSection.Settings;
        ShowSettingsCardRequested?.Invoke(ToolsCardTitle);
    });
    private ICommand? _showToolSettings;

    public ICommand ShowScriptSettingsCommand => _showScriptSettings ??= new RelayCommand(() =>
    {
        SettingsVM.SelectedTab = SettingsCategoryTab.PerformanceTweaks;
        CurrentSection = NavSection.Settings;
        ShowSettingsCardRequested?.Invoke(ScriptsCardTitle);
    });
    private ICommand? _showScriptSettings;

    public ICommand ShowSystemTweaksCommand => _showSystemTweaks ??= new RelayCommand(() =>
    {
        CurrentSection = NavSection.System;
        ShowSystemCardRequested?.Invoke(PerformancePresetCardTitle);
    });
    private ICommand? _showSystemTweaks;

    public ICommand ShowGameProfilesCommand => _showGameProfiles ??= new RelayCommand(() =>
    {
        CurrentSection = NavSection.System;
        ShowSystemCardRequested?.Invoke(NewGameProfileCardTitle);
    });
    private ICommand? _showGameProfiles;
}

/// <summary>The words of About > This Install, apart from where the counts come from, for tests.</summary>
internal static class ThisInstallSummary
{
    private static string Plural(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    /// <param name="installKind">What <see cref="DiagnosticReportService.InstallKind"/> says.</param>
    internal static string VersionDetail(bool betaUpdates, string installKind) =>
        $"{(betaUpdates ? "Beta updates" : "Stable updates")} · {(installKind.StartsWith("installed", StringComparison.Ordinal) ? "Installer" : "Portable")}";

    internal static string TweaksValue(int applied) => applied == 0 ? "None on" : $"{applied} on";

    internal static string TweaksDetail(int applied) =>
        applied == 0 ? "Windows settings as you left them" : "Machine-wide, until you put them back";

    internal static string ProfilesValue(int optimized, int aggressive)
    {
        var parts = new List<string>();
        if (optimized > 0) parts.Add($"{optimized} Optimized");
        if (aggressive > 0) parts.Add($"{aggressive} Aggressive");
        return parts.Count == 0 ? "None set" : string.Join(" · ", parts);
    }

    internal static string ProfilesDetail(int off, PerformanceProfileMode newGames) =>
        off > 0 ? $"{Plural(off, "game")} Off · new games get {newGames}" : $"New games get {newGames}";

    internal static string LibraryDetail(int launchersOn, int scanLocations) =>
        $"{Plural(launchersOn, "launcher")} on" + (scanLocations > 0 ? $" · {Plural(scanLocations, "scan location")}" : "");

    internal static string ToolsValue(bool enabled, int count) => enabled ? Plural(count, "tool") : "Off";

    internal static string ToolsDetail(bool enabled, int withGames) =>
        !enabled ? "Turned off in Settings"
        : withGames == 0 ? "None start or close with games"
        : withGames == 1 ? "1 starts or closes with games"
        : $"{withGames} start or close with games";

    internal static string ScriptsValue(bool enabled, int games) =>
        !enabled ? "Off"
        : games == 0 ? "No games use them"
        : games == 1 ? "1 game uses scripts"
        : $"{games} games use scripts";

    internal static string ScriptsDetail(bool enabled, bool defaults) =>
        !enabled ? "Turned off in Settings" : $"Default scripts {(defaults ? "on" : "off")}";

    internal static string PutBackText(IReadOnlyList<string> items) =>
        items.Count == 0 ? string.Empty
        : $"Still changed from an earlier game: {PerformanceProfileService.JoinList(items)}.";
}
