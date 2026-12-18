using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Services.Ask;

namespace TrayTrigger.ViewModels;

/// <summary>
/// Settings › General › Smart Search: the switch, and Learn and suggest. Its two models ship with
/// TrayTrigger; if they are missing or won't load, Smart Search turns itself off with a note (<see cref="TurnOffAskForBrokenModels"/>).
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>Use Smart Search: the sidebar's Search, Ctrl+K and the tray's search open Smart Search. On by default.</summary>
    public bool AskEnabled
    {
        get => _settings.AskEnabled;
        set
        {
            if (value) AskModelStatus = string.Empty;
            SetAsk(_settings.AskEnabled, value, v => _settings.AskEnabled = v);
        }
    }

    /// <summary>
    /// The models are missing or stopped loading (a broken install): Smart Search goes off, with the note saying why, and
    /// Search everything takes its place. Ticking it again tries again.
    /// </summary>
    internal void TurnOffAskForBrokenModels(string why)
    {
        SetAsk(_settings.AskEnabled, false, v => _settings.AskEnabled = v, nameof(AskEnabled));
        AskModelStatus = why;
    }

    /// <summary>
    /// Learn and suggest: a line picked for some words comes first for them next time, a dot on the Search button after a
    /// game or when a new problem is recorded, and a list of what Ask didn't understand in TrayTrigger's data folder.
    /// One switch for the three; all of it stays on this PC.
    /// </summary>
    public bool AskLearning
    {
        get => _settings.AskLearning;
        set => SetAsk(_settings.AskLearning, value, v => _settings.AskLearning = v);
    }

    private void SetAsk(bool current, bool value, System.Action<bool> set, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        if (current == value) return;
        set(value);
        OnPropertyChanged(name);
        AutoSaveSettings();
        if (name == nameof(AskLearning)) OnPropertyChanged(nameof(AskLearnedSummary));
    }

    /// <summary>The wordings Ask has learned, for the list under the switch.</summary>
    public ObservableCollection<AskLearnedPhrase> AskLearnedPhrases => _askLearned ??= new(_settings.AskLearnedPhrases);
    private ObservableCollection<AskLearnedPhrase>? _askLearned;

    public string AskLearnedSummary => _settings.AskLearnedPhrases.Count switch
    {
        0 => "Nothing learned yet.",
        1 => "1 wording learned.",
        int n => $"{n} wordings learned.",
    };

    /// <summary>Takes the list again after Ask learned or forgot a wording.</summary>
    public void RefreshAskLearned()
    {
        _askLearned = null;
        OnPropertyChanged(nameof(AskLearnedPhrases));
        OnPropertyChanged(nameof(AskLearnedSummary));
        OnPropertyChanged(nameof(HasAskLearned));
    }

    public bool HasAskLearned => _settings.AskLearnedPhrases.Count > 0;

    /// <summary>Why Smart Search turned itself off (its models missing or broken); empty hides the note.</summary>
    public string AskModelStatus
    {
        get => _askModelStatus;
        set
        {
            if (_askModelStatus == value) return;
            _askModelStatus = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAskModelStatus));
        }
    }
    private string _askModelStatus = string.Empty;
    public bool HasAskModelStatus => AskModelStatus.Length > 0;

    public ICommand ForgetAskPhraseCommand => _forgetAskPhrase ??= new RelayCommand(parameter =>
    {
        if (parameter is not AskLearnedPhrase phrase) return;
        _settings.AskLearnedPhrases.RemoveAll(p => p.Text == phrase.Text);
        AutoSaveSettings();
        RefreshAskLearned();
    });
    private ICommand? _forgetAskPhrase;

    public ICommand ForgetAllAskPhrasesCommand => _forgetAllAsk ??= new RelayCommand(() =>
    {
        _settings.AskLearnedPhrases.Clear();
        _settings.AskUseCounts.Clear();
        AutoSaveSettings();
        RefreshAskLearned();
    });
    private ICommand? _forgetAllAsk;
}
