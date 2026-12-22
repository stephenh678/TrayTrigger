using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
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
    /// <summary>The copy the toast's Undo would put back, a game each; null when the toast is a removal's or gone.</summary>
    private IReadOnlyList<GameSettingsCopy.Done>? _copyDone;

    private string _undoToastGlyph = Glyphs.Delete;

    /// <summary>The toast's icon: a bin for a removal, copy for Copy Settings, put-back for Reset to Defaults.</summary>
    public string UndoToastGlyph
    {
        get => _undoToastGlyph;
        private set => SetProperty(ref _undoToastGlyph, value);
    }

    /// <summary>
    /// The box for a game, offering the other games in the library with something set. Whether this game uses DLSS is
    /// found in its folder as the box opens. It opens showing only what would change, or as it was last left.
    /// </summary>
    /// <param name="from">The id of the game to open on, when one was asked for.</param>
    public CopySettingsViewModel CreateCopySettings(GameCardViewModel card, string? from = null) =>
        new(card.Game, Games.Select(c => c.Game), CopyNames.FromThisPc(), DateTime.UtcNow, DlssOnAsync(card.Game),
            _settings.CopySettingsShowOnlyDifferent, RememberShowOnlyDifferent, from);

    private void RememberShowOnlyDifferent(bool onlyDifferent)
    {
        _settings.CopySettingsShowOnlyDifferent = onlyDifferent;
        _storageService.SaveSettings(_settings);
    }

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
    private Task ChangeDlssAsync(GameEntry game, bool on, DlssPresetChoice preset) => ChangeDlssAsync([(game, on, preset)]);

    /// <summary>The DLSS writes of a copy, reset or Undo still going; the next ones wait for them.</summary>
    internal Task DlssWrites { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Several games' DLSS Overrides, one game at a time. An Undo pressed while a copy is still writing waits for it, or the
    /// copy would turn a game's override back on after Undo took it off.
    /// </summary>
    private Task ChangeDlssAsync(IReadOnlyList<(GameEntry Game, bool On, DlssPresetChoice Preset)> changes)
    {
        if (changes.Count == 0) return Task.CompletedTask;
        return DlssWrites = Write(DlssWrites);

        async Task Write(Task before)
        {
            var cards = changes.Select(c => Games.FirstOrDefault(card => card.Id == c.Game.Id)).ToList();
            foreach (var card in cards) if (card != null) card.IsDlssOverrideBusy = true;
            var problems = new List<string>();
            try
            {
                try { await before.ConfigureAwait(true); }
                catch (Exception ex) { LoggingService.Swallowed("CopySettings", ex, "waiting for an earlier copy's DLSS writes"); }
                foreach (var (game, on, preset) in changes)
                    if (await DlssCardFor(game).ChangeToAsync(on, preset).ConfigureAwait(true) is { Length: > 0 } problem)
                        problems.Add($"\"{game.Name}\": {problem}");
            }
            finally
            {
                foreach (var card in cards)
                {
                    if (card == null) continue;
                    card.IsDlssOverrideBusy = false;
                    card.NotifyDlssOverrideChanged();
                }
            }
            foreach (string problem in problems) LoggingService.Warn("CopySettings", problem);
            if (problems.Count > 0) ShowProblem(problems.Count == 1 ? problems[0] : $"{problems[0]} {EnglishText.Count(problems.Count - 1, "more game")} had a problem too. The log has the details.");
        }
    }

    /// <summary>From the right-click menu: the box over the Library, then the copy, saved, with Undo on the toast.</summary>
    /// <param name="from">The id of the game the box opens on, when one was asked for.</param>
    public void CopySettingsInto(GameCardViewModel card, string? from = null)
    {
        var box = CreateCopySettings(card, from);
        if (!DialogHost.Current.PickSettingsToCopy(box, Application.Current?.MainWindow) || box.Choice is not { } choice) return;
        var done = CopiedSettings(card, choice.From, choice.Lines);
        ShowCopyUndo([done]);
    }

    /// <summary>Copy Settings From... on a selection: one box for all of them, one copy, one Undo.</summary>
    internal void BatchCopySettings()
    {
        var cards = SelectedCards;
        if (cards.Count == 0) return;
        if (cards.Count == 1)
        {
            CopySettingsInto(cards[0]);
            return;
        }
        var targets = cards.Select(c => c.Game).ToList();
        var names = CopyNames.FromThisPc();
        using var closed = new CancellationTokenSource();
        // The folders are only searched when there is a DLSS Override to copy.
        var box = CopySettingsViewModel.ForMany(targets, Games.Select(c => c.Game), names, DateTime.UtcNow,
            Games.Any(c => GameSettingsCopy.HasDlss(c.Game)) ? DlssOnEachAsync(targets, closed.Token) : null,
            _settings.CopySettingsShowOnlyDifferent, RememberShowOnlyDifferent);
        bool copy = DialogHost.Current.PickSettingsToCopy(box, Application.Current?.MainWindow);
        closed.Cancel();
        if (!copy || box.Choice is not { } choice) return;

        var done = GameSettingsCopy.CopyToMany(choice.From, targets, choice.Lines.Select(l => l.Item).ToList(), names, box.Dlss);
        if (done.Count == 0) return;
        bool on = GameSettingsCopy.HasDlss(choice.From);
        FinishBatch(done, done.Where(d => d.DlssBefore != null).Select(d => (d.Target, on, choice.From.DlssPreset)).ToList());
    }

    private async Task<Func<GameEntry, DlssHere>> DlssOnEachAsync(IReadOnlyList<GameEntry> games, CancellationToken closed)
    {
        var known = new Dictionary<string, DlssHere>();
        foreach (var game in games)
        {
            if (closed.IsCancellationRequested) break;
            known[game.Id] = await DlssOnAsync(game).ConfigureAwait(true);
        }
        return game => known.GetValueOrDefault(game.Id, DlssHere.No);
    }

    /// <summary>Reset to Defaults... on a selection: asks once, resets each that isn't already, one Undo.</summary>
    internal void BatchResetSettings()
    {
        var cards = SelectedCards;
        if (cards.Count == 0) return;
        if (cards.Count == 1)
        {
            ResetSettingsOf(cards[0]);
            return;
        }
        var games = cards.Select(c => c.Game).ToList();
        var names = CopyNames.FromThisPc();
        var (question, detail) = GameSettingsCopy.ResetManyQuestion(games, _settings.NewGameProfile, names);
        if (!DialogHost.Current.Confirm(Application.Current?.MainWindow, "Reset to Defaults", question, detail, "Reset", "Cancel")) return;

        var done = GameSettingsCopy.ResetMany(games, _settings.NewGameProfile, names);
        if (done.Count == 0)
        {
            StatusMessage = $"These {games.Count} games already start as a new game does.";
            return;
        }
        var preset = GameSettingsCopy.Defaults(_settings.NewGameProfile).DlssPreset;
        FinishBatch(done, done.Where(d => d.DlssBefore != null).Select(d => (d.Target, false, preset)).ToList());
    }

    /// <summary>Saves a batch copy or reset, writes its DLSS changes, and offers one Undo.</summary>
    private void FinishBatch(IReadOnlyList<GameSettingsCopy.Done> done, IReadOnlyList<(GameEntry, bool, DlssPresetChoice)> dlss)
    {
        SaveGamesOnly();
        ChangeDlssAsync(dlss).LogFailures("CopySettings");
        AfterBatchCopy(done);
        StatusMessage = GameSettingsCopy.ToastText(done) + ".";
        ShowCopyUndo(done, batch: true);
    }

    private void AfterBatchCopy(IReadOnlyList<GameSettingsCopy.Done> done)
    {
        var ids = done.Select(d => d.Target.Id).ToHashSet();
        foreach (var card in Games) if (ids.Contains(card.Id)) card.NotifyQuickSettingsChanged();
        RefreshAfterQuickSetting();
        NotifySelectionChanged();
    }

    /// <summary>
    /// Reset to Defaults, from the right-click menu: asks first, naming what would change, then resets, saved, with Undo on
    /// the toast.
    /// </summary>
    public void ResetSettingsOf(GameCardViewModel card)
    {
        if (ResetSettings(card, Application.Current?.MainWindow) is { } done) ShowCopyUndo([done]);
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

    /// <summary>The copy on offer was made on a selection: undone and recorded as one, even when it changed only one game.</summary>
    private bool _copyWasBatch;

    private void ShowCopyUndo(IReadOnlyList<GameSettingsCopy.Done> done, bool batch = false)
    {
        _copyWasBatch = batch;
        // A removal still inside its window is final from here, as a second removal makes the first.
        FinalizePendingRemoval();
        _copyDone = done;
        UndoToastMessage = GameSettingsCopy.ToastText(done);
        UndoToastGlyph = done[0].IsReset ? Glyphs.Undo : Glyphs.Copy;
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
        if (!_copyWasBatch)
        {
            UndoCopiedSettings(done[0]);
            return;
        }
        GameSettingsCopy.UndoMany(done);
        SaveGamesOnly();
        ChangeDlssAsync(done.Where(d => d.DlssBefore != null).Select(d => (d.Target, d.DlssBefore!.Value.On, d.DlssBefore.Value.Preset)).ToList()).LogFailures("CopySettings");
        AfterBatchCopy(done);
        StatusMessage = $"The settings of {EnglishText.Count(done.Count, "game")} are back as they were.";
    }
}
