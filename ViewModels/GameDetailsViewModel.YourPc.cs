using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>One check's line on the Your PC card: "Stutter Check", its verdict, and what it found.</summary>
public sealed record PcCheckLine(string Name, bool IsFine, string Verdict, IReadOnlyList<string> Found)
{
    public string Mark => IsFine ? "\u2713" : "\u26A0";
    public bool HasFound => Found.Count > 0;
}

/// <summary>What the pill under the game's name says.</summary>
public enum PcPillState { NotRun, Fine, Issues }

/// <summary>
/// Game Details' Your PC card: the last PC Checks (the same for every game) on top, then Steam's requirements
/// against this PC with this game's drive in the Storage row. The pill under the game's name counts what is
/// amber in the card, and nothing else; clicking it brings the card on screen.
/// </summary>
public partial class GameDetailsViewModel
{
    /// <summary>How many of a check's findings the card names before "and 2 more".</summary>
    internal const int FoundShown = 3;

    private readonly Action? _openPcChecksAction;
    private bool _pcChecksRequested;

    public bool HasPcCheckResults => PcChecksState.HasRun;
    public bool ShowPcChecksNotRun => !PcChecksState.HasRun;

    /// <summary>When the checks last ran: "Today 1:19 PM".</summary>
    public string PcChecksWhen
    {
        get
        {
            var at = (PcChecksState.Stutter ?? PcChecksState.Gaming)?.RanAt;
            return at is not DateTime t ? "" : t.Date == DateTime.Today ? $"Today {t:t}" : t.Date == DateTime.Today.AddDays(-1) ? $"Yesterday {t:t}" : $"{t:d} {t:t}";
        }
    }

    public IReadOnlyList<PcCheckLine> PcCheckLines =>
        new[] { PcChecksState.Stutter, PcChecksState.Gaming }.Where(r => r != null).Select(r => LineFor(r!)).ToList();

    internal static PcCheckLine LineFor(StutterCheckReport report)
    {
        var problems = PcChecksState.Problems(report);
        if (problems.Count == 0)
            return new PcCheckLine(report.Name, true, report.Items.Count == 0 ? report.Summary : "All fine", []);
        int look = problems.Count(p => p.Verdict == StutterVerdict.NeedsLook), fix = problems.Count - look;
        var parts = new List<string>();
        if (look > 0) parts.Add(look == 1 ? "1 needs a look" : $"{look} need a look");
        if (fix > 0) parts.Add($"{fix} TrayTrigger can fix");
        var found = problems.Take(FoundShown).Select(p => p.Title).ToList();
        if (problems.Count > FoundShown) found.Add($"and {problems.Count - FoundShown} more");
        return new PcCheckLine(report.Name, false, string.Join(", ", parts), found);
    }

    /// <summary>The checks were asked to run from here and haven't answered yet.</summary>
    public bool IsRunningPcChecks => _pcChecksRequested && !PcChecksState.HasRun;
    public string RunPcChecksLabel => IsRunningPcChecks ? "Checking..." : "Run PC Checks";

    public ICommand RunPcChecksCommand => _runPcChecks ??= new RelayCommand(() =>
    {
        _pcChecksRequested = true;
        PcChecksState.RunRequested?.Invoke();
        OnPropertyChanged(nameof(IsRunningPcChecks));
        OnPropertyChanged(nameof(RunPcChecksLabel));
    }, () => PcChecksState.RunRequested != null && !IsRunningPcChecks);
    private ICommand? _runPcChecks;

    /// <summary>Closes the page and opens System's PC Checks tab.</summary>
    public ICommand OpenPcChecksCommand => _openPcChecks ??= new RelayCommand(() =>
    {
        if (!CanLeave()) return;
        RequestClose?.Invoke();
        _openPcChecksAction?.Invoke();
    }, () => _openPcChecksAction != null);
    private ICommand? _openPcChecks;

    private ParsedRequirements MinimumRequirements => SystemRequirements.Parse(IsRawgActive ? null : _details?.PcRequirementsMin);

    /// <summary>Requirement rows the PC falls short of, in the minimum list whichever list is showing: falling short of recommended is normal.</summary>
    private int ShortRequirements =>
        MinimumRequirements is { HasRows: true } min
            ? SystemRequirements.Compare(min.Rows, _pcSummary, _installState).Count(r => r.IsShort)
            : 0;

    /// <summary>What the pill counts: the checks' problems, the requirements this PC falls short of, and this game's drive when
    /// there is no minimum list whose Storage row counts it (whichever list is showing, so the count stays the same).</summary>
    public int PcIssueCount =>
        PcChecksState.Problems(PcChecksState.Stutter).Count + PcChecksState.Problems(PcChecksState.Gaming).Count
        + ShortRequirements + (!MinimumRequirements.HasRows && _installState.Drive is { HasProblem: true } ? 1 : 0);

    public PcPillState PcPill => PcIssueCount > 0 ? PcPillState.Issues : PcChecksState.HasRun ? PcPillState.Fine : PcPillState.NotRun;
    public bool IsPcPillFine => PcPill == PcPillState.Fine;
    public bool IsPcPillIssues => PcPill == PcPillState.Issues;

    public string PcPillText => PcPill switch
    {
        PcPillState.Issues => PcIssueCount == 1 ? "1 PC issue" : $"{PcIssueCount} PC issues",
        PcPillState.Fine => "No PC issues found",
        _ => "PC checks not run",
    };

    public string PcPillToolTip => PcPill switch
    {
        PcPillState.Issues => "PC Checks and this game's requirements found something to look at. Click to see it.",
        PcPillState.Fine => "PC Checks and this game's requirements found nothing to look at. Click to see them.",
        _ => "Stutter Check and Gaming Check haven't run yet. Click to see the Your PC card.",
    };

    /// <summary>The pill was clicked: the Overview shows, and the page brings the Your PC card on screen and outlines it.</summary>
    public event Action? YourPcCardRequested;

    public ICommand ShowYourPcCardCommand => _showYourPc ??= new RelayCommand(() =>
    {
        SelectedTab = GameDetailsTab.Overview;
        YourPcCardRequested?.Invoke();
    });
    private ICommand? _showYourPc;

    /// <summary>The game has no requirements list to show its drive in, so the card gives it a row of its own.</summary>
    public bool ShowGameDriveRow => !HasRequirementRows && GameDriveText.Length > 0;

    public string GameDriveText => _installState.Drive?.Facts ?? (_installState.InstalledOn is { } on && !_installState.NotInstalled ? on : "");
    public string GameDriveWarning => _installState.Drive is { HasProblem: true } d ? string.Join(". ", d.Problems) : "";
    public bool HasGameDriveWarning => GameDriveWarning.Length > 0;
    public string GameDriveMark => _installState.Drive is not { } d ? "" : d.HasProblem ? "\u26A0" : "\u2713";
    public bool IsGameDriveFine => _installState.Drive is { HasProblem: false };

    /// <summary>Under the requirements, or in their place: why there are none.</summary>
    public string NoRequirementsText => HasRequirements ? ""
        : IsRawgActive && !string.IsNullOrWhiteSpace(Game.SteamAppId) ? "Steam's requirements show while Steam is selected."
        : "Steam has no requirements for this game.";
    public bool HasNoRequirementsText => NoRequirementsText.Length > 0;

    /// <summary>A run finished, or a check was turned off or on, while the page is open (the dialog listens to PcChecksState).</summary>
    public void RefreshPcChecks()
    {
        if (PcChecksState.HasRun) _pcChecksRequested = false;
        _installState = _installState with { Drive = GamingCheckService.GameDrive(_installState.InstalledOn, PcChecksState.GamingInputs, PcChecksState.TurnedOff) };
        NotifyRequirementsChanged();
        NotifyYourPcChanged();
    }

    private void NotifyYourPcChanged()
    {
        foreach (string name in new[]
                 {
                     nameof(HasPcCheckResults), nameof(ShowPcChecksNotRun), nameof(PcChecksWhen), nameof(PcCheckLines), nameof(IsRunningPcChecks), nameof(RunPcChecksLabel),
                     nameof(PcIssueCount), nameof(PcPill), nameof(IsPcPillFine), nameof(IsPcPillIssues), nameof(PcPillText), nameof(PcPillToolTip),
                     nameof(ShowGameDriveRow), nameof(GameDriveText), nameof(GameDriveWarning), nameof(HasGameDriveWarning), nameof(GameDriveMark),
                     nameof(IsGameDriveFine), nameof(NoRequirementsText), nameof(HasNoRequirementsText),
                 })
            OnPropertyChanged(name);
        CommandManager.InvalidateRequerySuggested();
    }
}
