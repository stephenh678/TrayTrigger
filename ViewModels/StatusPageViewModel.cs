using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// A view model with a status line: what the last thing pressed did (<see cref="StatusMessage"/>), and whether that
/// says something didn't happen (<see cref="StatusIsProblem"/>, set by <see cref="ShowProblem"/>), which the StatusLine
/// style and Edit Game's footer show in the problem colour. Library, Tools, System, Settings and Edit Game share it,
/// so the rule lives in one place. Every message is echoed to the log as "{page} status" (LoggingService.Shown).
/// </summary>
public abstract class StatusPageViewModel : ViewModelBase
{
    private readonly string _logSurface;
    private string _statusMessage;
    private bool _statusIsProblem;

    /// <param name="page">The page's name in the log: "Library" logs its status line as "Library status".</param>
    /// <param name="initialStatus">What the line says before anything is pressed; empty hides it.</param>
    protected StatusPageViewModel(string page, string initialStatus = "")
    {
        _logSurface = page + " status";
        _statusMessage = initialStatus;
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            value ??= string.Empty;
            if (_statusMessage != value)
            {
                _statusMessage = value;
                LoggingService.Shown(_logSurface, value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasStatusMessage));
            }
            // Any new message is news until ShowProblem says otherwise.
            if (_statusIsProblem)
            {
                _statusIsProblem = false;
                OnPropertyChanged(nameof(StatusIsProblem));
            }
        }
    }

    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(_statusMessage);

    /// <summary>The status line says something didn't happen: shown in the problem colour.</summary>
    public bool StatusIsProblem => _statusIsProblem;

    /// <summary>Puts a failure ("Couldn't ...") on the status line, in the problem colour.</summary>
    public void ShowProblem(string message)
    {
        StatusMessage = message;
        _statusIsProblem = true;
        OnPropertyChanged(nameof(StatusIsProblem));
    }
}
