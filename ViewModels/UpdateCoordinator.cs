using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

/// <summary>
/// Owns self-update check/status state, the "Check for Updates" command, and the periodic
/// background update check. Split out of MainViewModel.
/// </summary>
public class UpdateCoordinator : ViewModelBase
{
    private readonly StorageService _storageService;
    private readonly AppSettings _settings;
    private readonly Action? _onStatusChanged;
    private readonly Action<string, string>? _onTrayNotification;

    public UpdateCoordinator(
        StorageService storageService,
        AppSettings settings,
        Action? onStatusChanged = null,
        Action<string, string>? onTrayNotification = null)
    {
        _storageService = storageService;
        _settings = settings;
        _onStatusChanged = onStatusChanged;
        _onTrayNotification = onTrayNotification;
        ListenForThemeChanges();

        CheckForUpdatesCommand = new AsyncRelayCommand(async () => await CheckForUpdatesAsync(true));
    }

    /// <summary>Colors the status by palette name, and remembers the name: the brush is looked up again when the theme changes.</summary>
    private void SetStatusBrush(string key)
    {
        _updateStatusBrushKey = key;
        UpdateStatusBrush = AppPalette.Brush(key);
    }

    protected override void OnThemeChanged() => UpdateStatusBrush = AppPalette.Brush(_updateStatusBrushKey);

    public ICommand CheckForUpdatesCommand { get; }

    public string AppVersionDisplay => UpdateService.CurrentVersionDisplay;

    private string _updateStatusBadgeText = $"{UpdateService.CurrentVersionDisplay} • Up to date";
    public string UpdateStatusBadgeText
    {
        get => _updateStatusBadgeText;
        set
        {
            if (SetProperty(ref _updateStatusBadgeText, value))
            {
                // Settings tab shows the same status text via SettingsVM.
                _onStatusChanged?.Invoke();
            }
        }
    }

    private string _updateStatusIcon = Glyphs.CheckMark;
    public string UpdateStatusIcon
    {
        get => _updateStatusIcon;
        set => SetProperty(ref _updateStatusIcon, value);
    }

    private string _updateStatusBrushKey = "BrushSuccessText";
    private Brush _updateStatusBrush = AppPalette.Brush("BrushSuccessText");
    public Brush UpdateStatusBrush
    {
        get => _updateStatusBrush;
        set => SetProperty(ref _updateStatusBrush, value);
    }

    /// <summary>
    /// One Activity &amp; History entry per version found, whichever way it was announced (the popup, or the tray note while
    /// the window was hidden), so one missed still leaves a trace. The daily check adds nothing more for the same version.
    /// </summary>
    internal void RecordUpdateInActivity(GitHubReleaseInfo release)
    {
        string version = release.TagName;
        if (string.IsNullOrWhiteSpace(version) || string.Equals(_settings.UpdateRecordedVersion, version, StringComparison.OrdinalIgnoreCase)) return;
        _settings.UpdateRecordedVersion = version;
        _storageService.SaveSettings(_settings);
        ActivityService.Add(ActivityLevel.Activity,
            release.Prerelease ? $"TrayTrigger {version} is available (pre-release)" : $"TrayTrigger {version} is available",
            detail: $"You have {UpdateService.CurrentVersionDisplay}. Install it with Check for Updates, on About > Overview.",
            groupKey: $"app.update-available|{version}");
    }

    public async Task CheckForUpdatesAsync(bool interactive)
    {
        try
        {
            UpdateStatusBadgeText = "Checking for updates...";
            UpdateStatusIcon = Glyphs.Download;
            SetStatusBrush("BrushAccentText");

            var result = await UpdateService.Instance.CheckForUpdatesAsync(_settings.IncludePrereleaseUpdates);

            if (result.IsUpdateAvailable && result.LatestRelease != null)
            {
                UpdateStatusBadgeText = result.LatestRelease.Prerelease
                    ? $"{result.LatestRelease.TagName} pre-release available"
                    : $"{result.LatestRelease.TagName} available";
                UpdateStatusIcon = Glyphs.Download;
                SetStatusBrush("BrushAccentText");
                RecordUpdateInActivity(result.LatestRelease);

                bool mainWindowVisible = Application.Current?.MainWindow is { IsVisible: true };
                bool alreadySnoozed = interactive == false &&
                    string.Equals(_settings.SkippedUpdateVersion, result.LatestRelease.TagName, StringComparison.OrdinalIgnoreCase) &&
                    _settings.RemindAfterUtc.HasValue && DateTime.UtcNow < _settings.RemindAfterUtc.Value;

                if (interactive || (mainWindowVisible && !alreadySnoozed))
                {
                    // Surface the modal when the user explicitly asked (interactive), or when a
                    // quiet background check (startup / 24h timer) finds the window is actually
                    // visible - a silently-updated badge alone is easy to miss in that case. A
                    // "Remind Later" snooze still holds for those background checks.
                    Window? owner = WindowHelper.ActiveOwner();
                    bool remindLater = DialogHost.Current.ShowUpdate(owner, result.LatestRelease);
                    if (remindLater)
                    {
                        _settings.SkippedUpdateVersion = result.LatestRelease.TagName;
                        _settings.RemindAfterUtc = DateTime.UtcNow.AddHours(24);
                        _storageService.SaveSettings(_settings);
                        LoggingService.Info("UpdateCoordinator", $"User snoozed update {result.LatestRelease.TagName} for 24h.");
                    }
                }
                else if (!alreadySnoozed)
                {
                    // Background check, window hidden (e.g. a full-screen game): a modal dialog
                    // here would steal focus mid-match. Use a tray balloon instead so the user
                    // isn't interrupted but still finds out.
                    LoggingService.Info("UpdateCoordinator", $"Update {result.LatestRelease.TagName} available - notifying via tray balloon (main window hidden).");
                    _onTrayNotification?.Invoke("Update Available", $"{result.LatestRelease.TagName} is ready to install. Open TrayTrigger to update.");
                }
            }
            else if (result.IsUpToDate)
            {
                UpdateStatusBadgeText = $"{UpdateService.CurrentVersionDisplay} • Up to date";
                UpdateStatusIcon = Glyphs.CheckMark;
                SetStatusBrush("BrushSuccessText");

                if (interactive)
                {
                    Window? owner = WindowHelper.ActiveOwner();
                    DialogHost.Current.ShowInfo(
                        owner,
                        "Check for Updates",
                        "TrayTrigger is Up to Date",
                        $"You're on the latest version ({UpdateService.CurrentVersionDisplay}).");
                }
            }
            else if (result.Status == UpdateStatus.NoReleasesFound)
            {
                UpdateStatusBadgeText = $"{UpdateService.CurrentVersionDisplay} • Up to date";
                UpdateStatusIcon = Glyphs.CheckMark;
                SetStatusBrush("BrushSuccessText");

                if (interactive)
                {
                    Window? owner = WindowHelper.ActiveOwner();
                    DialogHost.Current.ShowInfo(
                        owner,
                        "Check for Updates",
                        "No Releases Found on GitHub",
                        $"GitHub returned no releases for {UpdateService.Repository}. Try again later, or check the Releases page on GitHub.");
                }
            }
            else
            {
                UpdateStatusBadgeText = $"{UpdateService.CurrentVersionDisplay} • Couldn't check";
                UpdateStatusIcon = Glyphs.Error;
                SetStatusBrush("BrushDanger");

                if (interactive)
                {
                    Window? owner = WindowHelper.ActiveOwner();
                    DialogHost.Current.ShowWarning(
                        owner,
                        "Couldn't Check for Updates",
                        "Couldn't check for updates.",
                        result.ErrorMessage ?? "Check your internet connection and try again.");
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Error("UpdateCoordinator", "CheckForUpdatesAsync error", ex);
            UpdateStatusBadgeText = $"{UpdateService.CurrentVersionDisplay} • Couldn't check";
            UpdateStatusIcon = Glyphs.Error;
            SetStatusBrush("BrushDanger");

            if (interactive)
            {
                Window? owner = WindowHelper.ActiveOwner();
                DialogHost.Current.ShowWarning(
                    owner,
                    "Couldn't Check for Updates",
                    "Couldn't check for updates.",
                    "The log has the details.");
            }
        }
    }

    /// <summary>
    /// Schedule quiet background checks for updates if enabled: once shortly after launch, then
    /// again every 24 hours for as long as the app keeps running.
    /// </summary>
    public void StartBackgroundChecks()
    {
        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(3500);
                while (true)
                {
                    if (_settings.AutoCheckForUpdates)
                    {
                        Application.Current?.Dispatcher.InvokeAsync(async () =>
                        {
                            await CheckForUpdatesAsync(false);
                        });
                    }
                    await Task.Delay(TimeSpan.FromHours(24));
                }
            }
            catch (Exception ex)
            {
                LoggingService.Warn("UpdateCoordinator", $"Background update check loop terminated unexpectedly: {ex.Message}");
            }
        }).LogFailures("UpdateCoordinator");
    }
}
