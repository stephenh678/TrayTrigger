using System;
using System.Linq;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// About > Key Features: how each feature stands on this PC. The counts This Install also shows are
/// This Install's own, so the two tabs never disagree. Worked out when the page or the tab is shown, as This Install's are.
/// </summary>
public partial class MainViewModel
{
    /// <summary>
    /// The version the "New in" tiles are about (AboutView's first group). Write the tiles again for the next one and change
    /// this; until then the group hides itself, and KeyFeaturesTests stops a release without it.
    /// </summary>
    public const string NewFeaturesVersion = "2.3";
    public string NewFeaturesTitle => $"New in {NewFeaturesVersion}";
    public bool ShowNewFeaturesSection => ShowAboutKeyFeaturesSection && KeyFeatureStatus.IsNewIn(NewFeaturesVersion, UpdateService.CurrentSemVer);

    public string LibraryStatus => KeyFeatureStatus.Library(Games.Count, LaunchersOn);
    public string SmartSearchStatus => SettingsVM.AskEnabled ? "On" : "Off · Ctrl+K searches without it";
    public string CouchStatus => _settings.ControllerNavigation ? "Controller on" : "Controller off";
    public string HotkeysStatus => KeyFeatureStatus.Hotkeys(
        new[] { _settings.GlobalManageHotkey, _settings.TrayMenuHotkey, _settings.SuspendGameHotkey, _settings.LaunchLastPlayedHotkey }
            .Count(h => !string.IsNullOrWhiteSpace(h)),
        LibraryGames.Count(g => !string.IsNullOrWhiteSpace(g.Hotkey))
            + (_settings.EnableTools ? Tools.Tools.Count(t => !string.IsNullOrWhiteSpace(t.Tool.Hotkey)) : 0));
    public string GameDetailsStatus => string.IsNullOrWhiteSpace(_settings.RawgApiKey) ? "Steam · no RAWG key added" : "Steam · RAWG key added";
    public string NotesStatus => KeyFeatureStatus.Notes(LibraryGames.Count(g => g.HasNotes));
    public string DlssStatus => KeyFeatureStatus.Dlss(LibraryGames.Count(g => g.DlssSettings.Count > 0));
    public string PcChecksStatus => KeyFeatureStatus.Checks(PcChecksState.Stutter, PcChecksState.Gaming, DateTime.Now);
    public string HardwareStatus => SystemVM.PrimaryGpuCard?.Info.ModelName is { Length: > 0 } gpu ? gpu : "Read when you open System";
    public string LauncherControlStatus => _settings.KeepLaunchersMinimized ? "Launchers start minimized" : "Launchers start as usual";
    public string PlayStatsStatus => KeyFeatureStatus.PlayedThisMonth(PlayStatsVM.MinutesThisMonth);
    public string ActivityStatus => HasPutBackWaiting ? "Something is still to be put back" : "Nothing waiting to be put back";
    public string ThemeStatus => SettingsVM.Appearance.Themes.FirstOrDefault(t => t.Id == SettingsVM.Appearance.SelectedThemeId)?.DisplayName ?? string.Empty;
    public string BackupStatus => KeyFeatureStatus.Backup(_settings.LastBackupUtc?.ToLocalTime(), DateTime.Now);

    private void RefreshKeyFeatures()
    {
        foreach (var name in new[]
                 {
                     nameof(LibraryStatus), nameof(SmartSearchStatus), nameof(CouchStatus), nameof(HotkeysStatus), nameof(GameDetailsStatus),
                     nameof(NotesStatus), nameof(DlssStatus), nameof(PcChecksStatus), nameof(HardwareStatus), nameof(LauncherControlStatus),
                     nameof(PlayStatsStatus), nameof(ActivityStatus), nameof(ThemeStatus), nameof(BackupStatus),
                 })
            OnPropertyChanged(name);
    }
}

/// <summary>The words of the Key Features tiles' status lines, apart from where the counts come from, for tests.</summary>
internal static class KeyFeatureStatus
{
    /// <summary>2.3.0, 2.3.1 and 2.3.0-beta.5 are all "2.3".</summary>
    internal static bool IsNewIn(string version, SemanticVersion running) => version == $"{running.Major}.{running.Minor}";

    internal static string Library(int games, int launchersOn) =>
        $"{(games == 0 ? "No games yet" : EnglishText.Count(games, "game"))} · {EnglishText.Count(launchersOn, "launcher")} on";

    internal static string Hotkeys(int own, int launch) =>
        own + launch == 0 ? "No hotkeys set"
        : launch == 0 ? $"{EnglishText.Count(own, "hotkey")} set"
        : $"{EnglishText.Count(own + launch, "hotkey")} set · {launch} for games and tools";

    internal static string Notes(int games) => games switch { 0 => "No notes yet", 1 => "1 game has notes", _ => $"{games} games have notes" };

    internal static string Dlss(int games) => games == 0 ? "Not on for any game" : $"On for {EnglishText.Count(games, "game")}";

    internal static string Checks(StutterCheckReport? stutter, StutterCheckReport? gaming, DateTime now)
    {
        if (stutter == null && gaming == null) return "Not run yet";
        int found = PcChecksState.Problems(stutter).Count + PcChecksState.Problems(gaming).Count;
        // The two run apart from each other: the later one is when the PC was last checked.
        var ranAt = stutter == null ? gaming!.RanAt : gaming == null || stutter.RanAt > gaming.RanAt ? stutter.RanAt : gaming.RanAt;
        return $"{(found == 0 ? "Nothing found" : $"{EnglishText.Count(found, "thing")} to look at")} · checked {Day(ranAt, now)}";
    }

    internal static string PlayedThisMonth(long minutes) =>
        minutes <= 0 ? "Nothing played this month yet" : $"{PlayStats.FormatDuration(minutes)} this month";

    internal static string Backup(DateTime? lastLocal, DateTime now) => lastLocal is { } last ? $"Last backup {Day(last, now)}" : "No backup yet";

    private static string Day(DateTime when, DateTime now) =>
        when.Date == now.Date ? "today" : when.Date == now.Date.AddDays(-1) ? "yesterday" : when.Year == now.Year ? $"{when:MMM d}" : $"{when:MMM d, yyyy}";
}
