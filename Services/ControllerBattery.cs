using System;
using System.Windows.Threading;
using TrayTrigger.Views;

namespace TrayTrigger.Services;

/// <summary>How full a controller's battery is, in the four steps an Xbox controller reports.</summary>
public enum PadBatteryLevel { Empty, Low, Medium, Full }

/// <summary>
/// A wireless controller's battery: its level and whether it is charging. A wired Xbox controller, or a handheld's
/// built-in controls, has none to show (XInput reports no level for them).
/// </summary>
public readonly record struct PadBattery(PadKind Kind, PadBatteryLevel Level, bool Charging)
{
    /// <summary>Low enough to warn about: Low or Empty, and not on the charger.</summary>
    public bool IsLow => !Charging && Level <= PadBatteryLevel.Low;

    /// <summary>
    /// A PlayStation controller's level, which it reports in tenths (0 to 10), as one of the four steps, so both kinds
    /// read the same: under a tenth is Empty, up to about a quarter Low, up to about two thirds Medium, above that Full.
    /// </summary>
    public static PadBatteryLevel FromTenths(int tenths) => tenths switch
    {
        <= 0 => PadBatteryLevel.Empty,
        <= 2 => PadBatteryLevel.Low,
        <= 6 => PadBatteryLevel.Medium,
        _ => PadBatteryLevel.Full,
    };

    /// <summary>The word beside the bars, and in Settings.</summary>
    public string Words => Level switch
    {
        PadBatteryLevel.Empty => "Empty",
        PadBatteryLevel.Low => "Low",
        PadBatteryLevel.Medium => "Medium",
        _ => "Full",
    };

    /// <summary>The battery glyph from Segoe MDL2 Assets: none to three quarters filled, with a plug while charging.</summary>
    public string Glyph => (Charging, Level) switch
    {
        (false, PadBatteryLevel.Empty) => Glyphs.Battery0,
        (false, PadBatteryLevel.Low) => Glyphs.Battery2,
        (false, PadBatteryLevel.Medium) => Glyphs.Battery5,
        (false, _) => Glyphs.Battery10,
        (true, PadBatteryLevel.Empty) => Glyphs.BatteryCharging0,
        (true, PadBatteryLevel.Low) => Glyphs.BatteryCharging2,
        (true, PadBatteryLevel.Medium) => Glyphs.BatteryCharging5,
        (true, _) => Glyphs.BatteryCharging9,
    };

    /// <summary>What a screen reader says, and the tooltip: "Xbox controller battery: Low".</summary>
    public string Spoken => $"{(Kind == PadKind.PlayStation ? "PlayStation" : "Xbox")} controller battery: {Words}{(Charging ? ", charging" : "")}";
}

/// <summary>
/// When to tell the player a controller's battery is low: once when it drops to Low, never while a game is running
/// (it waits until the game closes), and again only after the controller has been charged, unplugged or switched off.
/// Re-arming only then, not when it reads Medium again, keeps a battery that sits on the line from warning twice.
/// </summary>
public sealed class LowBatteryAlert
{
    private bool _told;

    /// <summary>Whether to show the notification now.</summary>
    public bool Update(PadBattery? battery, bool gameRunning)
    {
        if (battery is not { } b || b.Charging || b.Level == PadBatteryLevel.Full)
        {
            _told = false;
            return false;
        }
        if (!b.IsLow || _told || gameRunning) return false;
        _told = true;
        return true;
    }
}

/// <summary>
/// Looks at the controllers' batteries while the controller is in use (its setting on, or Fullscreen mode): every
/// ten seconds in Fullscreen mode, where the level is on screen, and once a minute otherwise, for the low-battery
/// notification. Nothing is read while a game is running. Reading is passive, as for the buttons: nothing is sent to
/// a controller.
/// </summary>
public sealed class ControllerBatteryWatch
{
    private static readonly TimeSpan OnScreen = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan InBackground = TimeSpan.FromMinutes(1);
    /// <summary>Long enough for a controller just opened to have reported, and under the second it is held open for.</summary>
    private static readonly TimeSpan AfterOpening = TimeSpan.FromMilliseconds(800);

    private readonly XInputReader _xbox = new();
    private readonly PlayStationReader _playStation = new();
    private readonly LowBatteryAlert _alert = new();
    private readonly Func<bool> _gameRunning;
    private readonly Action<PadBattery> _tellLow;
    private readonly DispatcherTimer _timer, _soon;
    private bool _watching, _fullScreen;

    /// <summary>The battery last read, or null with no wireless controller connected.</summary>
    public PadBattery? Current { get; private set; }

    public event Action<PadBattery?>? Changed;

    public ControllerBatteryWatch(Func<bool> gameRunning, Action<PadBattery> tellLow)
    {
        _gameRunning = gameRunning;
        _tellLow = tellLow;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = InBackground };
        _timer.Tick += (_, _) => Look();
        _soon = new DispatcherTimer(DispatcherPriority.Background) { Interval = AfterOpening };
        _soon.Tick += (_, _) => { _soon.Stop(); if (_watching) Look(); };
    }

    /// <summary>Whether to look at all (the controller in use), and how often (Fullscreen mode shows the level).</summary>
    public void Set(bool watching, bool fullScreen)
    {
        bool changed = watching != _watching || fullScreen != _fullScreen;
        _watching = watching;
        _fullScreen = fullScreen;
        if (!watching)
        {
            _timer.Stop();
            _soon.Stop();
            Publish(null);
            return;
        }
        _timer.Interval = fullScreen ? OnScreen : InBackground;
        if (changed || !_timer.IsEnabled)
        {
            _timer.Start();
            Look();
        }
    }

    /// <summary>
    /// Looks again: after a game closes, so a battery that ran low during it is told about straight away. A PlayStation
    /// controller's level is the one it had before the game until it has been read again, so it is opened now and looked at
    /// a moment later.
    /// </summary>
    public void LookNow()
    {
        if (!_watching || _gameRunning()) return;
        try { _playStation.Read(); }
        catch (Exception ex) { LoggingService.Swallowed("Controller", ex, "opening the controller to read its battery"); }
        _soon.Stop();
        _soon.Start();
    }

    private void Look()
    {
        if (_gameRunning()) return;
        PadBattery? battery = null;
        try
        {
            battery = _xbox.ReadBattery();
            if (battery == null)
            {
                // The first look opens the controller and reads it for about a second; the level shows from the next.
                _playStation.Read();
                battery = _playStation.Battery;
            }
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Controller", ex, "reading the controller's battery");
        }
        Publish(battery);
        if (_alert.Update(battery, _gameRunning()) && battery is { } low)
        {
            LoggingService.Info("Controller", $"Controller battery low ({low.Kind}, {low.Words})");
            _tellLow(low);
        }
    }

    private void Publish(PadBattery? battery)
    {
        if (battery == Current) return;
        Current = battery;
        Changed?.Invoke(battery);
    }
}
