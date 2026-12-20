using System;
using System.Collections.Generic;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// Game Details' Notes tab: the player's own note on the game, read with its links working, and Edit to change it.
/// It is saved as you leave the box, with Done, or as the page closes, the way a setting is: never a prompt.
/// </summary>
public partial class GameDetailsViewModel
{
    private bool _isEditingNotes;
    private string _notesDraft = string.Empty;

    public bool IsNotesTab => _selectedTab == GameDetailsTab.Notes;

    public bool HasNotes => Game.HasNotes;

    /// <summary>The note in pieces for the view: words, web addresses and paths (<see cref="NoteLinks"/>).</summary>
    public IReadOnlyList<NotePart> NoteParts => NoteLinks.Split(Game.Notes);

    /// <summary>The box is open to type in.</summary>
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

    /// <summary>No note yet and not typing one: the empty state, with Add a Note.</summary>
    public bool ShowNotesEmpty => !_isEditingNotes && !Game.HasNotes;

    /// <summary>A note to read.</summary>
    public bool ShowNotesText => !_isEditingNotes && Game.HasNotes;

    /// <summary>What is in the box while it is open.</summary>
    public string NotesDraft
    {
        get => _notesDraft;
        set => SetProperty(ref _notesDraft, value ?? string.Empty);
    }

    /// <summary>"Edited today, 4:12 PM" or "Edited Dec 3, 2026"; empty with no note.</summary>
    public string NotesEditedCaption => Game.HasNotes && Game.NotesEditedUtc is { } at ? "Edited " + When(at) : string.Empty;

    private static string When(DateTime utc)
    {
        var local = utc.ToLocalTime();
        if (local.Date == DateTime.Today) return $"today, {local:t}";
        if (local.Date == DateTime.Today.AddDays(-1)) return $"yesterday, {local:t}";
        return local.ToString("MMM d, yyyy");
    }

    public ICommand EditNotesCommand => _editNotesCommand ??= new RelayCommand(StartEditingNotes, () => CanEdit);
    private ICommand? _editNotesCommand;

    public ICommand DoneNotesCommand => _doneNotesCommand ??= new RelayCommand(FinishEditingNotes);
    private ICommand? _doneNotesCommand;

    /// <summary>A link in the note was clicked: the browser, or Explorer on the folder. Never runs anything.</summary>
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

    /// <summary>Done: saves what is in the box and shows the note.</summary>
    public void FinishEditingNotes()
    {
        SaveNotes();
        IsEditingNotes = false;
    }

    /// <summary>
    /// Writes the box onto the game when it differs from what is saved, and saves the library. Called as focus leaves
    /// the box, by Done, and as the page closes. Spaces at the ends are dropped; an empty note is no note.
    /// </summary>
    public void SaveNotes()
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
        OnPropertyChanged(nameof(NoteParts));
        OnPropertyChanged(nameof(NotesEditedCaption));
        OnPropertyChanged(nameof(ShowNotesEmpty));
        OnPropertyChanged(nameof(ShowNotesText));
    }
}
