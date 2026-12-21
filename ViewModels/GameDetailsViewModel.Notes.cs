using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// Game Details' Notes tab, in two parts. The note: what stays true (save folders, mods, settings that work), one plain
/// text shown in sections in one card (<see cref="NoteCards"/>), with Edit to change it. The journal: what happened, dated entries
/// stamped with the hours played, newest first, one of them pinned over the tab. Both are saved the way a setting is:
/// as you leave the box, with Done, or as the page closes; never a prompt.
/// </summary>
public partial class GameDetailsViewModel
{
    private bool _isEditingNotes;
    private string _notesDraft = string.Empty;
    private string _newJournalText = string.Empty;
    private bool _isAddingJournalEntry;
    private readonly UndoTimer _journalUndoTimer = new();
    private (JournalEntry Entry, int Index)? _deletedEntry;
    private bool _isJournalUndoVisible;

    public bool IsNotesTab => _selectedTab == GameDetailsTab.Notes;

    /// <summary>The note above the journal has words.</summary>
    public bool HasNotes => Game.HasNoteText;

    /// <summary>The note in sections: a "## " heading starts one, links alone on a line are its buttons.</summary>
    public IReadOnlyList<NoteCard> NoteCardList => NoteCards.Parse(Game.Notes);

    /// <summary>The box is open to type the note in.</summary>
    public bool IsEditingNotes
    {
        get => _isEditingNotes;
        private set
        {
            if (!SetProperty(ref _isEditingNotes, value)) return;
            OnPropertyChanged(nameof(ShowNotesEmpty));
            OnPropertyChanged(nameof(ShowNotesText));
        }
    }


    /// <summary>No note yet and not typing one: the one-line row with Add a Note.</summary>
    public bool ShowNotesEmpty => !_isEditingNotes && !Game.HasNoteText;

    /// <summary>A note to read, in sections.</summary>
    public bool ShowNotesText => !_isEditingNotes && Game.HasNoteText;

    /// <summary>What is in the box while it is open.</summary>
    public string NotesDraft
    {
        get => _notesDraft;
        set => SetProperty(ref _notesDraft, value ?? string.Empty);
    }

    /// <summary>"Edited today, 4:12 PM" or "Edited Dec 3, 2026"; empty with no note.</summary>
    public string NotesEditedCaption => Game.HasNoteText && Game.NotesEditedUtc is { } at ? "Edited " + When(at) : string.Empty;

    private static string When(DateTime utc)
    {
        var local = utc.ToLocalTime();
        if (local.Date == DateTime.Today) return $"today, {local:t}";
        if (local.Date == DateTime.Today.AddDays(-1)) return $"yesterday, {local:t}";
        return local.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);
    }

    /// <summary>A journal entry's date as its row shows it: "Today, 6:52 PM", "Dec 15, 8:10 PM", "Mar 2, 2025".</summary>
    internal static string EntryWhen(DateTime utc, DateTime? now = null)
    {
        var local = utc.ToLocalTime();
        var today = (now ?? DateTime.Now).Date;
        if (local.Date == today) return $"Today, {local:t}";
        if (local.Date == today.AddDays(-1)) return $"Yesterday, {local:t}";
        if (local.Year == today.Year) return local.ToString("MMM d", CultureInfo.CurrentCulture) + $", {local:t}";
        return local.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);
    }

    public ICommand EditNotesCommand => _editNotesCommand ??= new RelayCommand(StartEditingNotes, () => CanEdit);
    private ICommand? _editNotesCommand;

    public ICommand DoneNotesCommand => _doneNotesCommand ??= new RelayCommand(FinishEditingNote);
    private ICommand? _doneNotesCommand;

    /// <summary>A link in the note or the journal was clicked: the browser, or Explorer on the folder. Never runs anything.</summary>
    public ICommand OpenNoteLinkCommand => _openNoteLinkCommand ??= new RelayCommand(p =>
    {
        if (p is NotePart part) NoteLinks.OpenAsync(part).LogFailures("Notes");
    });
    private ICommand? _openNoteLinkCommand;

    /// <summary>Opens the box on the note as it is saved.</summary>
    public void StartEditingNotes()
    {
        if (!CanEdit) return;
        if (_selectedTab != GameDetailsTab.Notes) SelectedTab = GameDetailsTab.Notes;
        NotesDraft = Game.Notes ?? string.Empty;
        IsEditingNotes = true;
    }

    /// <summary>Done on the note: saves what is in its box and shows the note. The journal is left as it is.</summary>
    public void FinishEditingNote()
    {
        SaveNoteBox();
        IsEditingNotes = false;
    }

    /// <summary>Another tab: everything typed is kept (<see cref="SaveNotes"/>) and every box on the tab closes.</summary>
    public void FinishEditingNotes()
    {
        SaveNotes();
        IsEditingNotes = false;
        foreach (var entry in JournalEntries.Where(e => e.IsEditing)) FinishEditingEntry(entry);
    }

    /// <summary>
    /// The page is left (another tab, or it closes): everything typed is kept, as leaving a box keeps it. The note's box,
    /// any journal entry being edited, and words typed in the journal's box and never added, as an entry.
    /// </summary>
    public void SaveNotes()
    {
        foreach (var entry in JournalEntries.Where(e => e.IsEditing)) SaveEntry(entry);
        // Words typed in the journal's box and never added are kept as an entry, as a box keeps what was typed.
        if (_newJournalText.Trim().Length > 0) AddJournalEntry();
        IsAddingJournalEntry = false;
        SaveNoteBox();
    }

    /// <summary>
    /// Writes the note's box onto the game when it differs from what is saved, and saves the library: as focus leaves the
    /// box, with Done, and as the page is left. Spaces at the ends are dropped; an empty note is no note. The journal's
    /// box is left alone: its words become an entry only with Enter, Add, or as the page is left.
    /// </summary>
    public void SaveNoteBox()
    {
        if (!_isEditingNotes || _editHost == null) return;
        string? note = string.IsNullOrWhiteSpace(_notesDraft) ? null : _notesDraft.Trim();
        if (string.Equals(note, Game.Notes, StringComparison.Ordinal)) return;
        Game.Notes = note;
        Game.NotesEditedUtc = note == null ? null : DateTime.UtcNow;
        _editHost.Saved(Game);
        RaiseNotesChanged();
    }

    private void RaiseNotesChanged()
    {
        OnPropertyChanged(nameof(HasNotes));
        OnPropertyChanged(nameof(NoteCardList));
        OnPropertyChanged(nameof(NotesEditedCaption));
        OnPropertyChanged(nameof(ShowNotesEmpty));
        OnPropertyChanged(nameof(ShowNotesText));
        RefreshJournal();
    }

    // --- The journal ---

    /// <summary>The journal, newest first, as its rows.</summary>
    public ObservableCollection<JournalEntryViewModel> JournalEntries { get; } = new();

    public bool HasJournal => JournalEntries.Count > 0;

    /// <summary>No entries yet: a line under the box says what the journal is for.</summary>
    public bool ShowJournalEmpty => JournalEntries.Count == 0;

    /// <summary>"3 entries"; empty with none.</summary>
    public string JournalCountCaption => JournalEntries.Count switch { 0 => string.Empty, 1 => "1 entry", int n => $"{n} entries" };

    /// <summary>The pinned entry, shown over the tab; null with none.</summary>
    public JournalEntryViewModel? PinnedEntry => JournalEntries.FirstOrDefault(e => e.IsPinned);

    public bool HasPinnedEntry => PinnedEntry != null;

    /// <summary>What is typed in the journal's box, before Add.</summary>
    public string NewJournalText
    {
        get => _newJournalText;
        set => SetProperty(ref _newJournalText, value ?? string.Empty);
    }

    /// <summary>
    /// The journal's box is open: Add Entry opens it, and it closes once an entry is added, with Esc, or when focus leaves
    /// it empty. Closed, the journal is its heading and its entries, so a game that only has a note keeps it small.
    /// </summary>
    public bool IsAddingJournalEntry
    {
        get => _isAddingJournalEntry;
        private set { if (SetProperty(ref _isAddingJournalEntry, value)) OnPropertyChanged(nameof(ShowAddEntryButton)); }
    }

    /// <summary>Add Entry in the journal's heading, while its box is closed.</summary>
    public bool ShowAddEntryButton => !_isAddingJournalEntry && CanEdit;

    public ICommand StartAddingEntryCommand => _startAddingEntryCommand ??= new RelayCommand(() => { if (CanEdit) IsAddingJournalEntry = true; }, () => CanEdit);
    private ICommand? _startAddingEntryCommand;

    /// <summary>Esc in the box: it closes, keeping what was typed for when it opens again.</summary>
    public void CloseAddingEntry() => IsAddingJournalEntry = false;

    /// <summary>Focus left the box: it closes when nothing is typed in it, and stays open on words not yet added.</summary>
    public void CloseAddingEntryIfEmpty()
    {
        if (_newJournalText.Trim().Length == 0) IsAddingJournalEntry = false;
    }

    /// <summary>"Stamped with today's date and 63.1h played." under the box: what an entry will carry.</summary>
    public string JournalStampCaption => Game.CumulativePlaytimeMinutes > 0
        ? $"Enter adds it, Shift+Enter starts a new line. Stamped with today's date and {GameEntry.FormatPlaytime(Game.CumulativePlaytimeMinutes)} played."
        : "Enter adds it, Shift+Enter starts a new line. Stamped with today's date.";

    public ICommand AddJournalEntryCommand => _addJournalEntryCommand ??= new RelayCommand(AddJournalEntry, () => CanEdit);
    private ICommand? _addJournalEntryCommand;

    public ICommand PinEntryCommand => _pinEntryCommand ??= new RelayCommand(p => { if (p is JournalEntryViewModel e) TogglePin(e); });
    private ICommand? _pinEntryCommand;

    public ICommand EditEntryCommand => _editEntryCommand ??= new RelayCommand(p => { if (p is JournalEntryViewModel e) StartEditingEntry(e); });
    private ICommand? _editEntryCommand;

    public ICommand DoneEntryCommand => _doneEntryCommand ??= new RelayCommand(p => { if (p is JournalEntryViewModel e) FinishEditingEntry(e); });
    private ICommand? _doneEntryCommand;

    public ICommand DeleteEntryCommand => _deleteEntryCommand ??= new RelayCommand(p => { if (p is JournalEntryViewModel e) DeleteEntry(e); });
    private ICommand? _deleteEntryCommand;

    public ICommand UndoDeleteEntryCommand => _undoDeleteEntryCommand ??= new RelayCommand(UndoDeleteEntry);
    private ICommand? _undoDeleteEntryCommand;

    public ICommand DismissJournalUndoCommand => _dismissJournalUndoCommand ??= new RelayCommand(EndJournalUndo);
    private ICommand? _dismissJournalUndoCommand;

    /// <summary>The deleted entry's Undo is no longer offered: the toast goes and the deletion stands.</summary>
    private void EndJournalUndo()
    {
        _journalUndoTimer.Stop();
        _deletedEntry = null;
        IsJournalUndoVisible = false;
    }

    /// <summary>The "Entry deleted" toast with Undo is showing.</summary>
    public bool IsJournalUndoVisible
    {
        get => _isJournalUndoVisible;
        private set => SetProperty(ref _isJournalUndoVisible, value);
    }

    /// <summary>The pointer is over the Undo toast or it has focus: its time stops running out, as the Library's does.</summary>
    public void SetJournalUndoHeld(bool held) => _journalUndoTimer.Hold(held);

    /// <summary>
    /// Add: the box's words as a new entry at the top, stamped now and with the hours played, and the box closes. An empty
    /// box adds nothing.
    /// </summary>
    public void AddJournalEntry()
    {
        if (_editHost == null) return;
        string text = _newJournalText.Trim();
        if (text.Length == 0) return;
        var entry = new JournalEntry
        {
            Text = text,
            CreatedUtc = DateTime.UtcNow,
            PlayedMinutes = Game.CumulativePlaytimeMinutes > 0 ? Game.CumulativePlaytimeMinutes : null,
        };
        (Game.Journal ??= new List<JournalEntry>()).Add(entry);
        NewJournalText = string.Empty;
        IsAddingJournalEntry = false;
        _editHost.Saved(Game);
        RefreshJournal();
    }

    /// <summary>Pins the entry (unpinning any other: one per game), or unpins it.</summary>
    public void TogglePin(JournalEntryViewModel row)
    {
        if (_editHost == null || Game.Journal == null) return;
        bool pin = !row.Entry.IsPinned;
        foreach (var e in Game.Journal) e.IsPinned = false;
        row.Entry.IsPinned = pin;
        _editHost.Saved(Game);
        RefreshJournal();
    }

    public void StartEditingEntry(JournalEntryViewModel row)
    {
        if (!CanEdit) return;
        foreach (var other in JournalEntries.Where(e => e.IsEditing && e != row)) FinishEditingEntry(other);
        row.Draft = row.Entry.Text;
        row.IsEditing = true;
    }

    /// <summary>Writes an entry's box onto it when it changed. Emptied, the entry is left as it was: Delete removes one.</summary>
    public void SaveEntry(JournalEntryViewModel row)
    {
        if (_editHost == null || !row.IsEditing) return;
        string text = row.Draft.Trim();
        if (text.Length == 0 || string.Equals(text, row.Entry.Text, StringComparison.Ordinal)) return;
        row.Entry.Text = text;
        row.Entry.EditedUtc = DateTime.UtcNow;
        _editHost.Saved(Game);
        row.Refresh();
    }

    public void FinishEditingEntry(JournalEntryViewModel row)
    {
        SaveEntry(row);
        row.IsEditing = false;
    }

    /// <summary>Delete: gone at once and saved, with Undo on a toast for a few seconds, as removing a game has.</summary>
    public void DeleteEntry(JournalEntryViewModel row)
    {
        if (_editHost == null || Game.Journal == null) return;
        int index = Game.Journal.IndexOf(row.Entry);
        if (index < 0) return;
        Game.Journal.RemoveAt(index);
        if (Game.Journal.Count == 0) Game.Journal = null;
        _editHost.Saved(Game);
        // One toast at a time: a copy's Undo still on offer ends here, as an earlier deletion's does.
        EndCopyUndo();
        _deletedEntry = (row.Entry, index);
        IsJournalUndoVisible = true;
        _journalUndoTimer.Start(() => { _deletedEntry = null; IsJournalUndoVisible = false; });
        RefreshJournal();
    }

    public void UndoDeleteEntry()
    {
        _journalUndoTimer.Stop();
        IsJournalUndoVisible = false;
        if (_editHost == null || _deletedEntry is not { } deleted) return;
        _deletedEntry = null;
        var journal = Game.Journal ??= new List<JournalEntry>();
        // Pinned again only if nothing else was pinned since.
        if (deleted.Entry.IsPinned && journal.Any(e => e.IsPinned)) deleted.Entry.IsPinned = false;
        journal.Insert(Math.Min(deleted.Index, journal.Count), deleted.Entry);
        _editHost.Saved(Game);
        RefreshJournal();
    }

    /// <summary>
    /// Brings the rows in line with the game's journal, newest first, in place: a row that stays is the same row, so a
    /// button on it keeps focus (and a click on one isn't lost as the note saves) and its open box stays as it was.
    /// </summary>
    private void RefreshJournal()
    {
        var entries = Game.Journal?.OrderByDescending(e => e.CreatedUtc).ToList() ?? [];
        for (int i = JournalEntries.Count - 1; i >= 0; i--)
            if (!entries.Contains(JournalEntries[i].Entry)) JournalEntries.RemoveAt(i);
        for (int i = 0; i < entries.Count; i++)
        {
            int at = IndexOfRow(entries[i], from: i);
            if (at < 0) JournalEntries.Insert(i, new JournalEntryViewModel(entries[i]));
            else if (at != i) JournalEntries.Move(at, i);
        }
        // One pin per game: pinning one entry unpins another, so every row draws its mark again.
        foreach (var row in JournalEntries) row.RefreshPin();
        OnPropertyChanged(nameof(HasJournal));
        OnPropertyChanged(nameof(ShowJournalEmpty));
        OnPropertyChanged(nameof(JournalCountCaption));
        OnPropertyChanged(nameof(PinnedEntry));
        OnPropertyChanged(nameof(HasPinnedEntry));
        OnPropertyChanged(nameof(JournalStampCaption));
    }

    /// <summary>Where the entry's row is, looking from <paramref name="from"/> on (the rows before it are placed); -1 for none.</summary>
    private int IndexOfRow(JournalEntry entry, int from)
    {
        for (int i = from; i < JournalEntries.Count; i++)
            if (ReferenceEquals(JournalEntries[i].Entry, entry)) return i;
        return -1;
    }
}

/// <summary>A row of the journal: the entry, its date and hours as shown, its links, and its own box while it is edited.</summary>
public sealed class JournalEntryViewModel : ViewModelBase
{
    private bool _isEditing;
    private string _draft = string.Empty;

    public JournalEntryViewModel(JournalEntry entry) => Entry = entry;

    public JournalEntry Entry { get; }

    public string When => GameDetailsViewModel.EntryWhen(Entry.CreatedUtc);

    /// <summary>"58.4h" on the timeline's edge; empty when the time wasn't known.</summary>
    public string Hours => Entry.PlayedMinutes is long m and > 0 ? GameEntry.FormatPlaytime(m) : string.Empty;

    /// <summary>"58.4h played", for a screen reader and the pinned banner.</summary>
    public string HoursPlayed => Hours.Length == 0 ? string.Empty : Hours + " played";

    public bool IsPinned => Entry.IsPinned;

    public IReadOnlyList<NotePart> Parts => NoteLinks.Split(Entry.Text);

    /// <summary>The first line, for the pinned banner.</summary>
    public string FirstLine => Entry.Text.Replace("\r\n", "\n").Split('\n')[0].Trim();

    public bool IsEditing
    {
        get => _isEditing;
        set { if (SetProperty(ref _isEditing, value)) OnPropertyChanged(nameof(IsReading)); }
    }

    /// <summary>Its words shown, not its box.</summary>
    public bool IsReading => !_isEditing;

    public string Draft
    {
        get => _draft;
        set => SetProperty(ref _draft, value ?? string.Empty);
    }

    /// <summary>Its words changed: the row draws them again.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(Parts));
        OnPropertyChanged(nameof(FirstLine));
    }

    /// <summary>It may have been pinned or unpinned: the row draws its pin mark and Pin or Unpin again.</summary>
    internal void RefreshPin() => OnPropertyChanged(nameof(IsPinned));
}
