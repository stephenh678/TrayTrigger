using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>
/// Settings' Controller card: whether a controller is connected (looked at every two seconds while the card is on
/// screen, never otherwise), and what each button does, drawn as that controller names them.
/// </summary>
public sealed class ControllerCardViewModel : ViewModelBase
{
    public static ControllerCardViewModel Instance { get; } = new();

    private readonly XInputReader _xbox = new();
    private readonly PlayStationReader _playStation = new();
    private DispatcherTimer? _timer;
    private PadKind? _connected;
    private PadBattery? _battery;
    private bool _looked;

    private ControllerCardViewModel() { }

    /// <summary>Starts looking (the card came on screen) or stops (it went).</summary>
    public void SetWatching(bool watching)
    {
        if (watching)
        {
            _timer ??= CreateTimer();
            Look();
            _timer.Start();
        }
        else _timer?.Stop();
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => Look();
        return timer;
    }

    private void Look()
    {
        PadKind? found = null;
        PadBattery? battery = null;
        try
        {
            if (_xbox.Read() != null)
            {
                found = PadKind.Xbox;
                battery = _xbox.ReadBattery();
            }
            else
            {
                _playStation.Read();
                if (_playStation.IsConnected)
                {
                    found = PadKind.PlayStation;
                    battery = _playStation.Battery;
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Controller", ex, "looking for a controller for Settings");
        }
        if (battery != _battery)
        {
            _battery = battery;
            OnPropertyChanged(nameof(HasBattery));
            OnPropertyChanged(nameof(BatteryText));
            OnPropertyChanged(nameof(BatteryIsLow));
        }
        if (_looked && found == _connected) return;
        _looked = true;
        _connected = found;
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(StatusTitle));
        OnPropertyChanged(nameof(StatusDetail));
        OnPropertyChanged(nameof(Legend));
        OnPropertyChanged(nameof(IsPlayStation));
    }

    public bool IsConnected => _connected != null;

    /// <summary>A wireless controller's battery is known: a wired Xbox controller, or a handheld's controls, has none.</summary>
    public bool HasBattery => _battery != null;
    public bool BatteryIsLow => _battery?.IsLow == true;

    /// <summary>"Battery: Medium", "Battery: Full, charging", or "Battery: Low. Charge it soon." (in amber).</summary>
    public string BatteryText => _battery switch
    {
        null => string.Empty,
        { IsLow: true } b => $"Battery: {b.Words}. Charge it soon.",
        { Charging: true } b => $"Battery: {b.Words}, charging",
        { } b => $"Battery: {b.Words}",
    };
    public bool IsPlayStation => _connected == PadKind.PlayStation;

    public string StatusTitle => _connected switch
    {
        PadKind.Xbox => "Xbox controller connected",
        PadKind.PlayStation => "PlayStation controller connected",
        _ => "No controller found",
    };

    public string StatusDetail => _connected switch
    {
        PadKind.Xbox => "An Xbox controller, or a handheld's built-in controls. The buttons below are named as it names them.",
        PadKind.PlayStation => "A DualShock 4, DualSense or DualSense Edge. The buttons below are named as it names them.",
        _ => "Connect one by cable or Bluetooth and it shows here. A handheld set to work as a mouse and keyboard doesn't show as a controller.",
    };

    /// <summary>What each button does, named as the connected controller names them (Xbox's names with none).</summary>
    public IReadOnlyList<CouchHintItem> Legend =>
        CouchHints.Legend(_connected ?? PadKind.Xbox).Select(CouchBarViewModel.ToItem).ToList();
}
