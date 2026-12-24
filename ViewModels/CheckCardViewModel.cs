using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// One card on System's PC Checks tab, Stutter Check or Gaming Check: the ring and summary, the rows that need attention, and the
/// list under them where a click stops or restarts a check. Both cards are this one class, so they always work the same.
/// </summary>
public sealed class CheckCardViewModel : ViewModelBase
{
    private readonly IReadOnlyList<CheckInfo> _checks;
    private readonly Func<List<string>> _turnedOffList;
    private readonly Action _save;
    private readonly Action _runAgain;
    private readonly Action<StutterCheckItem> _act;
    private readonly Action _changed;
    // Everything the last run found, with any check turned off since: turning it back on shows it again at once.
    private StutterCheckReport? _lastRun;
    private bool _isRunning;
    private bool _ranAtStartup;
    private string? _alsoFound;

    /// <param name="turnedOff">AppSettings.ChecksTurnedOff, shared by both cards. Asked for each time: Reset Settings puts a new list there.</param>
    /// <param name="runAgain">Runs the checks, for one turned back on that the last run skipped.</param>
    /// <param name="changed">Called after anything the page's search reads has changed.</param>
    public CheckCardViewModel(string name, IReadOnlyList<CheckInfo> checks, Func<List<string>> turnedOff, Action save,
        ICommand runCommand, Action runAgain, Action<StutterCheckItem> act, Action copy, Action changed)
    {
        ListenForThemeChanges();
        Name = name;
        _checks = checks;
        _turnedOffList = turnedOff;
        _save = save;
        _runAgain = runAgain;
        _act = act;
        _changed = changed;
        RunCommand = runCommand;
        CopyResultsCommand = new RelayCommand(copy);
    }

    private List<string> TurnedOff => _turnedOffList();

    public string Name { get; }
    public ICommand RunCommand { get; }
    public ICommand CopyResultsCommand { get; }

    /// <summary>The last result, without the checks turned off since; null until a check has run.</summary>
    public StutterCheckReport? Report { get; private set; }
    public ObservableCollection<StutterCheckRowViewModel> Rows { get; } = new();
    /// <summary>The checks that passed and the ones turned off, in two columns under the rows; always shown.</summary>
    public ObservableCollection<CheckLineViewModel> Lines { get; } = new();

    public bool HasReport => Report != null;
    public bool ShowIntro => Report == null;
    /// <summary>Before the first result: what's happening, or that nothing has run yet.</summary>
    public string IntroText => IsRunning ? "Checking this PC" : "Not checked yet";
    public string IntroSubline => IsRunning
        ? "A second or two · nothing here changes by itself."
        : $"Run {Name} reads everything in a second or two and changes nothing by itself.";
    public string Summary => Report?.Summary ?? "";
    /// <summary>"12/13": checks that are fine over checks run, the way the preset ring reads applied over total.</summary>
    public string RingText => Report == null ? "" : Report.Items.Count == 0 ? "—" : $"{Report.FineCount}/{Report.Items.Count}";
    public string RingColor => SystemViewModel.RingColor(allGood: Report == null || Report.NeedsLookCount + Report.CanFixCount == 0);
    public string Subline => Report == null ? ""
        : (_ranAtStartup
            ? $"Checked at startup, {Report.RanAt:t}"
            : $"Checked {ActivityViewModel.FormatWhenInSentence(Report.RanAt.ToUniversalTime(), DateTime.Now)}")
          + $" · {Math.Max(0.1, Report.Took.TotalSeconds):0.0} s · nothing here changes by itself.";
    public bool HasLines => Lines.Count > 0;
    public string FineHeading => Report == null || Report.Items.Count == 0 ? "No checks turned on"
        : Report.FineCount == Report.Items.Count ? "Every check is fine"
        : $"{Report.FineCount} of {Report.Items.Count} checks fine";
    public string RunButtonText => IsRunning ? "Checking..." : HasReport ? "Run Again" : $"Run {Name}";

    /// <summary>The note under the results: how a check is turned off, and what the buttons on screen do.</summary>
    public string Footnote => FootnoteText(
        Report?.Attention.Any(i => i.Action == StutterAction.ApplyTweak) == true,
        Report?.Attention.Any(i => i.Action == StutterAction.HelpTopic) == true,
        _alsoFound);

    internal static string FootnoteText(bool fixIt, bool hereHow, string? alsoFound = null) =>
        (alsoFound == null ? "" : alsoFound + " ")
        + "Click a check to stop checking it, or to check it again. "
        + (fixIt ? "Fix It applies a TrayTrigger tweak you can undo on the Performance Tweaks tab. " : "")
        + (hereHow ? "Here's How opens the help page for that app. " : "")
        + "Results are included in Copy Diagnostic Info.";

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (!SetProperty(ref _isRunning, value)) return;
            OnPropertyChanged(nameof(RunButtonText));
            OnPropertyChanged(nameof(IntroText));
            OnPropertyChanged(nameof(IntroSubline));
        }
    }

    /// <summary>Whether the result on screen came from the run a few seconds after TrayTrigger started.</summary>
    public bool RanAtStartup
    {
        get => _ranAtStartup;
        set { if (SetProperty(ref _ranAtStartup, value)) OnPropertyChanged(nameof(Subline)); }
    }

    /// <summary>A sentence about what the other card found, for this one's footnote; null for none.</summary>
    public string? AlsoFound
    {
        get => _alsoFound;
        set { if (SetProperty(ref _alsoFound, value)) OnPropertyChanged(nameof(Footnote)); }
    }

    /// <summary>Shows a run's result. A check turned off while it ran is left out of it.</summary>
    public void Show(StutterCheckReport report)
    {
        _lastRun = report;
        _ranAtStartup = false;
        Refresh();
    }

    /// <summary>Shows the last run again with the checks now turned off left out.</summary>
    internal void Refresh()
    {
        if (_lastRun is not { } run) return;
        bool Off(string id) => TurnedOff.Contains(id);
        Report = new StutterCheckReport(run.Items.Where(i => !Off(i.Id)).ToList(), run.RanAt, run.Took, Name, _checks.Where(c => Off(c.Id)).ToList());

        Rows.Clear();
        foreach (var item in Report.Attention) Rows.Add(new StutterCheckRowViewModel(item, _act, () => TurnOff(item.Id)));

        // Lines keep their place and their object, so a click never moves the line, or the keyboard's focus, from under you.
        // One that just joined (a row's Don't Check) goes to the end; the first result is in the checks' own order.
        var shown = _checks.Select(c => (Check: c, Item: Report.Fine.FirstOrDefault(i => i.Id == c.Id)))
            .Where(l => l.Item != null || Off(l.Check.Id)).ToList();
        for (int i = Lines.Count - 1; i >= 0; i--)
            if (shown.All(l => l.Check.Id != Lines[i].Id)) Lines.RemoveAt(i);
        foreach (var (check, item) in shown)
        {
            var line = Lines.FirstOrDefault(l => l.Id == check.Id);
            if (line == null) Lines.Add(line = new CheckLineViewModel(check, () => Toggle(check.Id)));
            line.Update(item?.Title);
        }
        OnPropertyChanged(string.Empty);
        _changed();
    }

    /// <summary>The last run skipped a check, as it was off then, that is on now (Settings' Reset to Defaults): only a run can show it.</summary>
    internal bool LastRunSkippedACheckNowOn => _lastRun?.TurnedOff.Any(c => !TurnedOff.Contains(c.Id)) == true;

    private void Toggle(string id)
    {
        if (TurnedOff.Contains(id)) TurnOn(id);
        else TurnOff(id);
    }

    internal void TurnOff(string id)
    {
        if (TurnedOff.Contains(id)) return;
        TurnedOff.Add(id);
        _save();
        Refresh();
    }

    internal void TurnOn(string id)
    {
        if (!TurnedOff.Remove(id)) return;
        _save();
        // The last run skipped it: check now. Its line stays grey until the answer is in.
        if (_lastRun?.Items.Any(i => i.Id == id) != true) _runAgain();
        else Refresh();
    }

    protected override void OnThemeChanged() => OnPropertyChanged(nameof(RingColor));
}

/// <summary>One line under a check card's rows: a check that is fine, or one turned off. A click switches between them.</summary>
public sealed class CheckLineViewModel : ViewModelBase
{
    private readonly CheckInfo _check;
    private string? _fineTitle;

    public CheckLineViewModel(CheckInfo check, Action toggle)
    {
        _check = check;
        ToggleCheckCommand = new RelayCommand(toggle);
    }

    public string Id => _check.Id;
    public ICommand ToggleCheckCommand { get; }
    public bool IsOn => _fineTitle != null;
    public string Mark => IsOn ? "✓" : "—";
    public string Text => _fineTitle ?? $"{_check.Name}: not checked";
    public string ToolTip => IsOn ? "Click to stop checking this" : "Click to check this again";
    public string AccessibleName => IsOn ? $"Fine: {Text}. Stop checking this" : $"{Text}. Check this again";

    /// <param name="fineTitle">What the check found, or null when it is turned off.</param>
    public void Update(string? fineTitle)
    {
        if (_fineTitle == fineTitle) return;
        _fineTitle = fineTitle;
        OnPropertyChanged(string.Empty);
    }
}
