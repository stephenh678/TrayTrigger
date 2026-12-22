using System;
using System.Collections.Generic;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

/// <summary>What Copy Settings needs from the Library: the box for this game, the copy (saved), and its Undo (saved).</summary>
/// <param name="Reset">Reset to Defaults: asks, resets and saves. Null when cancelled.</param>
public sealed record CopySettingsHost(
    Func<CopySettingsViewModel> CreateBox,
    Func<GameEntry, IReadOnlyList<CopyLine>, GameSettingsCopy.Done> Copy,
    Action<GameSettingsCopy.Done> Undo,
    Func<System.Windows.Window?, GameSettingsCopy.Done?>? Reset = null);

/// <summary>
/// Copy Settings From..., on the ... menu: unsaved Settings edits are saved or dropped first (the usual prompt), the box
/// picks, the copy is saved at once, the Settings tab starts again from it, and a toast offers Undo. You stay on the tab
/// you were on.
/// </summary>
public partial class GameDetailsViewModel
{
    private readonly UndoTimer _copyUndoTimer = new();
    private GameSettingsCopy.Done? _copyDone;
    private bool _isCopyUndoVisible;
    private string _copyUndoMessage = string.Empty;

    public bool CanCopySettings => _editHost?.CopySettings != null;

    public ICommand CopySettingsCommand => _copySettingsCommand ??= new RelayCommand(CopySettings, () => CanCopySettings);
    private ICommand? _copySettingsCommand;

    public ICommand ResetSettingsCommand => _resetSettingsCommand ??= new RelayCommand(ResetSettings, () => _editHost?.CopySettings?.Reset != null);
    private ICommand? _resetSettingsCommand;

    /// <summary>The window Reset to Defaults' confirm is over: Game Details itself.</summary>
    public System.Windows.Window? DialogOwner { get; set; }

    /// <summary>
    /// Reset to Defaults..., on the ... menu: unsaved Settings edits are saved or dropped first, as for Copy Settings, then
    /// the confirm, the reset (saved), the Settings tab started again from it, and the same Undo toast.
    /// </summary>
    public void ResetSettings()
    {
        if (_editHost?.CopySettings?.Reset is not { } reset) return;
        if (!CanLeave()) return;
        if (HasUnsavedEdits) AfterSettingsChanged();
        if (reset(DialogOwner) is { } done) ShowCopyUndo(done);
    }

    private void ShowToast(string text, string glyph)
    {
        // One toast at a time: an earlier copy's Undo, or a deleted journal entry's, is over.
        EndCopyUndo();
        EndJournalUndo();
        CopyUndoMessage = text;
        CopyUndoGlyph = glyph;
        IsCopyUndoVisible = true;
        _copyUndoTimer.Start(() => { _copyDone = null; IsCopyUndoVisible = false; });
    }

    /// <summary>The toast's icon: copy for Copy Settings, put-back for Reset to Defaults.</summary>
    public string CopyUndoGlyph
    {
        get => _copyUndoGlyph;
        private set => SetProperty(ref _copyUndoGlyph, value);
    }
    private string _copyUndoGlyph = Glyphs.Copy;

    private void ShowCopyUndo(GameSettingsCopy.Done done)
    {
        AfterSettingsChanged();
        ShowToast(GameSettingsCopy.ToastText(done), done.IsReset ? Glyphs.Undo : Glyphs.Copy);
        _copyDone = done;
    }

    public ICommand UndoCopySettingsCommand => _undoCopySettingsCommand ??= new RelayCommand(UndoCopySettings);
    private ICommand? _undoCopySettingsCommand;

    public ICommand DismissCopyUndoCommand => _dismissCopyUndoCommand ??= new RelayCommand(EndCopyUndo);
    private ICommand? _dismissCopyUndoCommand;

    public bool IsCopyUndoVisible
    {
        get => _isCopyUndoVisible;
        private set => SetProperty(ref _isCopyUndoVisible, value);
    }

    /// <summary>"Copied 8 settings from Forza Horizon 4".</summary>
    public string CopyUndoMessage
    {
        get => _copyUndoMessage;
        private set => SetProperty(ref _copyUndoMessage, value);
    }

    /// <summary>The pointer is over the Undo toast or it has focus: its time stops running out.</summary>
    public void SetCopyUndoHeld(bool held) => _copyUndoTimer.Hold(held);

    public void CopySettings()
    {
        if (_editHost?.CopySettings is not { } host) return;
        // Unsaved Settings edits: the Save / Don't Save / Cancel prompt closing the page asks.
        if (!CanLeave()) return;
        // Don't Save: the edits go now, as they would with the page. Kept on show behind a box then cancelled, they would
        // look kept, and the page would close over them later without asking again.
        if (HasUnsavedEdits) AfterSettingsChanged();
        var box = host.CreateBox();
        if (!DialogHost.Current.PickSettingsToCopy(box) || box.Choice is not { } choice) return;

        ShowCopyUndo(host.Copy(choice.From, choice.Lines));
    }

    /// <summary>The copy's Undo is no longer offered: the toast goes and the copy stands.</summary>
    private void EndCopyUndo()
    {
        _copyUndoTimer.Stop();
        _copyDone = null;
        IsCopyUndoVisible = false;
    }

    public void UndoCopySettings()
    {
        if (_editHost?.CopySettings is not { } host || _copyDone is not { } done)
        {
            EndCopyUndo();
            return;
        }
        // Edits made on the Settings tab since the copy: the usual Save / Don't Save / Cancel first, as the copy itself asked.
        // Cancel keeps the edits and the toast.
        if (!CanLeave()) return;
        EndCopyUndo();
        host.Undo(done);
        AfterSettingsChanged();
    }

    /// <summary>The game's settings changed outside the Settings tab: the tab starts again from them, and the page shows them.</summary>
    private void AfterSettingsChanged()
    {
        var section = _editor?.SelectedSection;
        if (_editor != null) _editor.RequestClose -= OnEditorClosed;
        _editor = null;
        OnPropertyChanged(nameof(EditViewModel));
        if (SelectedTab == GameDetailsTab.Settings) EnsureEditor();
        if (_editor != null && section is { } s) _editor.SelectedSection = s;
        OnPropertyChanged(string.Empty);
    }
}
