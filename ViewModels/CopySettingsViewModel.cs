using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Media;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// Copy Settings: one box in two panes. On the left the games to copy from, likely ones first and narrowed by the box
/// above them; on the right what the picked game would bring, ticked, by the Settings tab's own sections. Opens with
/// the first game picked, so the usual case is one press of Copy.
/// </summary>
public sealed class CopySettingsViewModel : ViewModelBase
{
    /// <summary>A game in the list: its name, a short summary of its setup, and the heading it is under.</summary>
    public sealed class Candidate
    {
        private ImageSource? _poster;
        private bool _posterLoaded;

        public Candidate(GameEntry game, string summary, string group)
        {
            Game = game;
            Summary = summary;
            Group = group;
        }

        public GameEntry Game { get; }
        public string Name => Game.Name;
        public string Summary { get; }
        public string Group { get; }
        public string Spoken => $"{Game.Name}: {Summary}";

        /// <summary>The game's poster, small, read the first time the row is drawn.</summary>
        public ImageSource? Poster
        {
            get
            {
                if (_posterLoaded) return _poster;
                _posterLoaded = true;
                _poster = IconExtractorService.LoadBitmapSafely(Game.CoverImagePath, decodePixelWidth: 80, asPoster: true);
                return _poster;
            }
        }
    }

    /// <summary>A checklist line, ticked to copy. One this game already has the same can't be ticked, and says so.</summary>
    public sealed class LineChoice : ViewModelBase
    {
        private readonly Action _changed;
        private bool _isChecked;

        public LineChoice(CopyLine line, Action changed, bool isChecked = true)
        {
            Line = line;
            _changed = changed;
            _isChecked = isChecked && line.CanCopy;
        }

        public CopyLine Line { get; }
        public string Section => Line.Section;
        public string Label => Line.Label;
        public bool CanTick => Line.CanCopy;
        /// <summary>The value it would copy: what it replaces when it would change, else why there is nothing to copy.</summary>
        public string Value => Line.NotHere is { } why ? $"{Line.Value} · {why}"
            : Line.Same ? $"{Line.Value} · already the same"
            : Line.Reach is { } reach ? $"{Line.Value} ({reach})"
            : $"{Line.Value} (now: {Line.Was})";
        public string Spoken => $"{Line.Label}: {Value}";

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (!SetProperty(ref _isChecked, value)) return;
                _changed();
            }
        }
    }

    /// <summary>The game copied to, or several at once from the Library's selection.</summary>
    private readonly IReadOnlyList<GameEntry> _targets;
    private readonly CopyNames _names;
    private string _filter = string.Empty;
    private Candidate? _selected;
    private Func<GameEntry, DlssHere> _dlss = _ => DlssHere.NoDriver;
    private bool _showOnlyDifferent;
    private readonly Action<bool>? _rememberShowOnlyDifferent;

    /// <param name="dlss">What is known of DLSS on this game, found as the box opens; until it is, a picked game's DLSS
    /// Override says it is being looked for. Null: no DLSS line (no NVIDIA driver, or a test).</param>
    /// <param name="showOnlyDifferent">How the box opens: only the lines that would change, or the other game's whole setup.</param>
    /// <param name="rememberShowOnlyDifferent">Keeps the choice for the next time the box opens.</param>
    /// <param name="open">The id of the game to open on, asked for by name; the first in the list otherwise.</param>
    public CopySettingsViewModel(GameEntry target, IEnumerable<GameEntry> games, CopyNames names, DateTime utcNow, Task<DlssHere>? dlss = null,
        bool showOnlyDifferent = true, Action<bool>? rememberShowOnlyDifferent = null, string? open = null)
        : this([target], GameSettingsCopy.Candidates(target, games, utcNow, open), names, AsLookup(dlss), showOnlyDifferent, rememberShowOnlyDifferent, open)
    {
    }

    /// <summary>For several games at once, <paramref name="dlss"/> saying what is known of DLSS on each.</summary>
    public static CopySettingsViewModel ForMany(IReadOnlyList<GameEntry> targets, IEnumerable<GameEntry> games, CopyNames names, DateTime utcNow,
        Task<Func<GameEntry, DlssHere>>? dlss = null, bool showOnlyDifferent = true, Action<bool>? rememberShowOnlyDifferent = null) =>
        new(targets, GameSettingsCopy.CandidatesForMany(targets, games, utcNow), names, dlss, showOnlyDifferent, rememberShowOnlyDifferent, open: null);

    private static Task<Func<GameEntry, DlssHere>>? AsLookup(Task<DlssHere>? dlss)
    {
        if (dlss == null) return null;
        return dlss.IsCompletedSuccessfully ? Task.FromResult(Same(dlss.Result)) : Wait();
        async Task<Func<GameEntry, DlssHere>> Wait() => Same(await dlss.ConfigureAwait(true));
        static Func<GameEntry, DlssHere> Same(DlssHere here) => _ => here;
    }

    private CopySettingsViewModel(IReadOnlyList<GameEntry> targets, IReadOnlyList<(GameEntry Game, GameSettingsCopy.Group Group)> candidates, CopyNames names,
        Task<Func<GameEntry, DlssHere>>? dlss, bool showOnlyDifferent, Action<bool>? rememberShowOnlyDifferent, string? open)
    {
        _showOnlyDifferent = showOnlyDifferent;
        _rememberShowOnlyDifferent = rememberShowOnlyDifferent;
        _targets = targets;
        _names = names;
        Games = new ObservableCollection<Candidate>(candidates
            .Select(c => new Candidate(c.Game, GameSettingsCopy.Summary(c.Game, names), GameSettingsCopy.GroupLabel(c.Group))));
        GamesView = CollectionViewSource.GetDefaultView(Games);
        GamesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Candidate.Group)));
        // Narrowed in the view rather than by refilling the list: a list emptied and filled again would drop the pick
        // (the ListBox writes back null), and with it what was unticked, even when the picked game still matches.
        GamesView.Filter = o => o is Candidate c && (_filter.Length == 0 || TraySearch.HasEveryWord(_filter, c.Name));
        bool checking = dlss is { IsCompleted: false };
        if (checking) _dlss = _ => DlssHere.Checking;
        else if (dlss is { IsCompletedSuccessfully: true }) _dlss = dlss.Result;
        Selected = Games.FirstOrDefault(g => g.Game.Id == open) ?? Games.FirstOrDefault();
        if (checking) WhenDlssKnownAsync(dlss!).LogFailures("CopySettings");
    }

    private async Task WhenDlssKnownAsync(Task<Func<GameEntry, DlssHere>> dlss)
    {
        Func<GameEntry, DlssHere> known = _ => DlssHere.NoDriver;
        try { known = await dlss.ConfigureAwait(true); }
        finally
        {
            _dlss = known;
            ShowLines(keepTicks: true);
        }
    }

    /// <summary>
    /// On (the default), only the lines that would change; off, the other game's whole setup, with what this game
    /// already has the same and what can't be copied here greyed, each saying why. The ticks and the count are the same
    /// either way: the lines it hides can't be ticked.
    /// </summary>
    public bool ShowOnlyDifferent
    {
        get => _showOnlyDifferent;
        set
        {
            if (!SetProperty(ref _showOnlyDifferent, value)) return;
            LinesView.Refresh();
            OnPropertyChanged(nameof(ShowNothingToCopy));
            _rememberShowOnlyDifferent?.Invoke(value);
        }
    }

    /// <summary>The picked game's lines. <paramref name="keepTicks"/>: the same game's lines again, as the user left them.</summary>
    private void ShowLines(bool keepTicks)
    {
        var unticked = keepTicks ? Lines.Where(l => l.CanTick && !l.IsChecked).Select(l => l.Line.Item).ToHashSet() : [];
        // A new list each time rather than one refilled: the sections are then formed with all their lines, so a
        // section's Deselect All knows at once whether it has anything to untick.
        Lines = new ObservableCollection<LineChoice>(_selected == null ? []
            : LinesFrom(_selected.Game).Select(line => new LineChoice(line, OnTicksChanged, !unticked.Contains(line.Item))));
        LinesView = CollectionViewSource.GetDefaultView(Lines);
        LinesView.Filter = o => o is LineChoice l && (!_showOnlyDifferent || l.CanTick);
        LinesView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LineChoice.Section)));
        OnPropertyChanged(nameof(Lines));
        OnPropertyChanged(nameof(LinesView));
        OnPropertyChanged(nameof(NothingDiffers));
        OnPropertyChanged(nameof(ShowNothingToCopy));
        OnTicksChanged();
    }

    private IReadOnlyList<CopyLine> LinesFrom(GameEntry from) => IsForMany
        ? GameSettingsCopy.LinesForMany(from, _targets.Where(t => t.Id != from.Id).ToList(), _names, _dlss)
        : GameSettingsCopy.Lines(from, _targets[0], _names, _dlss(_targets[0]));

    /// <summary>Several games are copied to at once.</summary>
    public bool IsForMany => _targets.Count > 1;

    /// <summary>What is known of DLSS on a game copied to, as the lines were made with it.</summary>
    public Func<GameEntry, DlssHere> Dlss => _dlss;

    public string Title => IsForMany ? $"Copy Settings to {_targets.Count} Games" : $"Copy Settings to {_targets[0].Name}";
    public string TargetName => IsForMany ? $"{_targets.Count} games" : _targets[0].Name;

    /// <summary>No game to copy from: said in the list's place.</summary>
    public string NoCandidatesText => $"No other game has settings {(IsForMany ? "these games don't" : "this one doesn't")}. Set one up in its Game Details › Settings tab first.";

    public ObservableCollection<Candidate> Games { get; }
    public ICollectionView GamesView { get; }
    public ObservableCollection<LineChoice> Lines { get; private set; } = new();
    public ICollectionView LinesView { get; private set; } = CollectionViewSource.GetDefaultView(new ObservableCollection<LineChoice>());

    /// <summary>No other game has anything set that this one doesn't: nothing to copy from at all.</summary>
    public bool HasNoCandidates => Games.Count == 0;
    /// <summary>The box narrowed the list to nothing.</summary>
    public bool FilterMatchesNothing => Games.Count > 0 && GamesView.IsEmpty;

    /// <summary>
    /// Narrows the list: every word typed is somewhere in the name, in any order, accents and case ignored. The picked
    /// game stays picked, as it was ticked, while it still matches; otherwise the first match is picked.
    /// </summary>
    public string Filter
    {
        get => _filter;
        set
        {
            if (!SetProperty(ref _filter, value ?? string.Empty)) return;
            GamesView.Refresh();
            if (_selected == null || !GamesView.Contains(_selected)) Selected = GamesView.Cast<Candidate>().FirstOrDefault();
            OnPropertyChanged(nameof(FilterMatchesNothing));
        }
    }

    public Candidate? Selected
    {
        get => _selected;
        set
        {
            if (!SetProperty(ref _selected, value)) return;
            ShowLines(keepTicks: false);
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(SelectedName));
            OnPropertyChanged(nameof(SelectedDetail));
            OnPropertyChanged(nameof(SelectedPoster));
        }
    }

    public bool HasSelection => _selected != null;
    public string SelectedName => _selected?.Name ?? string.Empty;
    public ImageSource? SelectedPoster => _selected?.Poster;

    /// <summary>"Steam · played yesterday at 21:14", under the picked game's name.</summary>
    public string SelectedDetail => _selected == null ? string.Empty
        : $"{_selected.Game.PlatformLabel} · " + (_selected.Game.LastPlayed is { } played
            ? $"played {Services.Ask.AskCatalogue.Ago(played.Kind == DateTimeKind.Utc ? played.ToLocalTime() : played, DateTime.Now)}"
            : "not played from TrayTrigger yet");

    /// <summary>The picked game is set up just as this one is: nothing to copy.</summary>
    public bool NothingDiffers => _selected != null && Lines.All(l => !l.CanTick);

    /// <summary>The short view has no lines to show: it says why instead.</summary>
    public bool ShowNothingToCopy => NothingDiffers && _showOnlyDifferent;

    public int CheckedCount => Lines.Count(l => l.IsChecked);
    public bool CanCopy => CheckedCount > 0;

    /// <summary>"8 settings to copy", or what is missing.</summary>
    public string CountText => _selected == null ? string.Empty
        : NothingDiffers ? (Lines.Any(l => l.Line.NotHere != null) ? $"Nothing here can be copied to {(IsForMany ? "these games" : "this game")}." : $"{_selected.Name} is set up the same way.")
        : CheckedCount == 0 ? "Tick what to copy." : $"{GameSettingsCopy.Settings(CheckedCount)} to copy";

    private void OnTicksChanged()
    {
        OnPropertyChanged(nameof(CheckedCount));
        OnPropertyChanged(nameof(CanCopy));
        OnPropertyChanged(nameof(CountText));
    }

    /// <summary>The game picked and the lines ticked, for Copy.</summary>
    public (GameEntry From, IReadOnlyList<CopyLine> Lines)? Choice =>
        _selected == null || !CanCopy ? null : (_selected.Game, Lines.Where(l => l.IsChecked).Select(l => l.Line).ToList());
}
