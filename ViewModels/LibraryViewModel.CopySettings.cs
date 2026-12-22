using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

/// <summary>
/// Copy Settings From..., on a game's right-click menu and Game Details' ... menu: the box picks a game and what to copy,
/// the copy is saved at once, and the Library's toast offers Undo for a few seconds, as removing a game does.
/// </summary>
public partial class LibraryViewModel
{
    /// <summary>The copy the toast's Undo would put back; null when the toast is a removal's or gone.</summary>
    private GameSettingsCopy.Done? _copyDone;

    private string _undoToastGlyph = Glyphs.Delete;

    /// <summary>The toast's icon: a bin for a removal, copy for Copy Settings, put-back for Reset to Defaults.</summary>
    public string UndoToastGlyph
    {
        get => _undoToastGlyph;
        private set => SetProperty(ref _undoToastGlyph, value);
    }

    /// <summary>
    /// The box for a game, offering every other game in the library with something set. Whether this game uses DLSS is
    /// found in its folder as the box opens. It opens showing only what would change, or as it was last left.
    /// </summary>
    public CopySettingsViewModel CreateCopySettings(GameCardViewModel card) =>
        new(card.Game, Games.Select(c => c.Game), CopyNames.FromThisPc(), DateTime.UtcNow, DlssOnAsync(card.Game),
            _settings.CopySettingsShowOnlyDifferent, onlyDifferent =>
            {
                _settings.CopySettingsShowOnlyDifferent = onlyDifferent;
                _storageService.SaveSettings(_settings);
            });

    private DlssCardViewModel DlssCardFor(GameEntry game) => new(
        game.ExecutablePath, game.Name, game.DlssSettings,
        // A lambda, not a method group: SaveGamesOnly takes caller-info arguments.
        persist: () => SaveGamesOnly(), overrides: DlssOverrides, probe: DlssProbe, game: game);

    private async Task<DlssHere> DlssOnAsync(GameEntry game)
    {
        var dlss = DlssCardFor(game);
        await dlss.LoadAsync().ConfigureAwait(true);
        return !dlss.HasDriver ? DlssHere.NoDriver : dlss.CanEnable ? DlssHere.Yes : DlssHere.No;
    }

    /// <summary>Copy, or its Undo, gives the game this DLSS Override and preset: written to NVIDIA's driver, as Save writes it.</summary>
    private async Task ChangeDlssAsync(GameEntry game, bool on, DlssPresetChoice preset)
    {
        var card = Games.FirstOrDefault(c => c.Id == game.Id);
        if (card != null) card.IsDlssOverrideBusy = true;
        try
        {
            if (await DlssCardFor(game).ChangeToAsync(on, preset).ConfigureAwait(true) is { Length: > 0 } problem)
                ShowProblem($"\"{game.Name}\": {problem}");
        }
        finally
        {
            if (card != null)
            {
                card.IsDlssOverrideBusy = false;
                card.NotifyDlssOverrideChanged();
            }
        }
    }

    /// <summary>From the right-click menu: the box over the Library, then the copy, saved, with Undo on the toast.</summary>
    public void CopySettingsInto(GameCardViewModel card)
    {
        var box = CreateCopySettings(card);
        if (!DialogHost.Current.PickSettingsToCopy(box, Application.Current?.MainWindow) || box.Choice is not { } choice) return;
        var done = CopiedSettings(card, choice.From, choice.Lines);
        ShowCopyUndo(done);
    }

    /// <summary>
    /// Reset to Defaults, from the right-click menu: asks first, naming what would change, then resets, saved, with Undo on
    /// the toast. A game already set up as a new game starts is said so, with nothing to confirm.
    /// </summary>
    public void ResetSettingsOf(GameCardViewModel card)
    {
        if (ResetSettings(card, Application.Current?.MainWindow) is { } done) ShowCopyUndo(done);
    }

    /// <summary>
    /// The confirm, then the reset, saved; null when cancelled. It resets even a game already as a new game starts: asked
    /// to, it does, and says so. Game Details shows its own toast.
    /// </summary>
    public GameSettingsCopy.Done? ResetSettings(GameCardViewModel card, Window? owner)
    {
        var lines = GameSettingsCopy.ResetLines(card.Game, _settings.NewGameProfile, CopyNames.FromThisPc());
        var (question, detail) = GameSettingsCopy.ResetQuestion(card.Game, lines);
        if (!DialogHost.Current.Confirm(owner, "Reset to Defaults", question, detail, "Reset", "Cancel")) return null;

        var defaults = GameSettingsCopy.Defaults(_settings.NewGameProfile);
        var done = GameSettingsCopy.Reset(card.Game, lines, _settings.NewGameProfile);
        SaveGamesOnly();
        if (done.DlssBefore != null) ChangeDlssAsync(card.Game, false, defaults.DlssPreset).LogFailures("CopySettings");
        AfterCopy(card);
        StatusMessage = GameSettingsCopy.ToastText(done) + ".";
        return done;
    }

    /// <summary>Writes the copy onto the game, records it, and saves the library; Game Details shows its own Undo.</summary>
    public GameSettingsCopy.Done CopiedSettings(GameCardViewModel card, Models.GameEntry from, System.Collections.Generic.IReadOnlyList<CopyLine> lines)
    {
        var done = GameSettingsCopy.Copy(from, card.Game, lines);
        SaveGamesOnly();
        if (done.DlssBefore != null) ChangeDlssAsync(card.Game, GameSettingsCopy.HasDlss(from), from.DlssPreset).LogFailures("CopySettings");
        AfterCopy(card);
        StatusMessage = GameSettingsCopy.ToastText(done) + ".";
        return done;
    }

    /// <summary>Puts a copy back (the toast's Undo, here or in Game Details) and saves the library.</summary>
    public void UndoCopiedSettings(GameSettingsCopy.Done done)
    {
        GameSettingsCopy.Undo(done);
        SaveGamesOnly();
        if (done.DlssBefore is { } dlss) ChangeDlssAsync(done.Target, dlss.On, dlss.Preset).LogFailures("CopySettings");
        AfterCopy(Games.FirstOrDefault(c => c.Id == done.Target.Id));
        StatusMessage = done.IsReset ? $"{done.Target.Name}'s settings are back as they were." : $"Settings copied from {done.FromName} put back.";
    }

    /// <summary>The card shows the game's new setup (its profile, and its menu's ticks), as after a change on that menu.</summary>
    private void AfterCopy(GameCardViewModel? card)
    {
        card?.NotifyQuickSettingsChanged();
        RefreshAfterQuickSetting();
    }

    private void ShowCopyUndo(GameSettingsCopy.Done done)
    {
        // A removal still inside its window is final from here, as a second removal makes the first.
        FinalizePendingRemoval();
        _copyDone = done;
        UndoToastMessage = GameSettingsCopy.ToastText(done);
        UndoToastGlyph = done.IsReset ? Glyphs.Undo : Glyphs.Copy;
        IsUndoToastVisible = true;
        _undoTimer.Start(() =>
        {
            _copyDone = null;
            IsUndoToastVisible = false;
        });
    }

    private void UndoCopySettings()
    {
        _undoTimer.Stop();
        IsUndoToastVisible = false;
        if (_copyDone is not { } done) return;
        _copyDone = null;
        UndoCopiedSettings(done);
    }
}
