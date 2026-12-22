using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TrayTrigger.Services;

namespace TrayTrigger.ViewModels;

/// <summary>One hint along the bottom of the full-screen Library, ready to draw.</summary>
public sealed record CouchHintItem(IReadOnlyList<string> Glyphs, string Label, bool IsRound, Brush? Fill, Brush? Ink)
{
    /// <summary>Drawn as key caps (keys, shoulder and Menu buttons) rather than a round face button.</summary>
    public bool IsCap => !IsRound;

    /// <summary>A PlayStation shape, drawn rather than typed: the font draws a square far smaller than a cross.</summary>
    public Geometry? Mark => Glyphs.Count == 1 && PadMarks.Of(Glyphs[0]) is { } m ? m.Shape : null;

    /// <summary>A round button with a letter on it (Xbox), not a drawn shape.</summary>
    public bool IsLetter => IsRound && Mark == null;

    /// <summary>What Narrator reads: "Y: Search", "Ctrl+F: Search", "Triangle: Search".</summary>
    public string Spoken => $"{string.Join("+", Glyphs.Select(g => PadMarks.Of(g)?.Name ?? g))}: {Label}";
}

/// <summary>
/// PlayStation's four face-button shapes, each in a 10x10 box, for the hints and Settings' drawing of a controller:
/// drawn, as the font draws a square far smaller than a cross.
/// </summary>
public static class PadMarks
{
    public static Geometry Cross { get; } = Frozen("M1.5,1.5 L8.5,8.5 M8.5,1.5 L1.5,8.5");
    public static Geometry Circle { get; } = Frozen("M5,1 A4,4 0 1 1 4.99,1 Z");
    public static Geometry Square { get; } = Frozen("M1.5,1.5 H8.5 V8.5 H1.5 Z");
    public static Geometry Triangle { get; } = Frozen("M5,1 L9.2,8.6 H0.8 Z");

    /// <summary>The shape and its name for a glyph CouchHints uses (✕ ○ □ △), or null for any other.</summary>
    internal static (Geometry Shape, string Name)? Of(string glyph) => glyph switch
    {
        "✕" => (Cross, "Cross"),
        "○" => (Circle, "Circle"),
        "□" => (Square, "Square"),
        "△" => (Triangle, "Triangle"),
        _ => null,
    };

    private static Geometry Frozen(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }
}

/// <summary>
/// The full-screen Library's bars: the button hints along the bottom, the shoulder buttons beside the tabs, the clock
/// and the Power menu at the top. The hints follow what was used last: a controller (its own buttons), the keyboard (the
/// keys that work), or the mouse and touch (the hints stay as they were). One for the app, as there is one main window.
/// </summary>
public sealed class CouchBarViewModel : ViewModelBase
{
    public static CouchBarViewModel Instance { get; } = new();

    private readonly DispatcherTimer? _clockTimer;
    private CouchInput _input = CouchInput.None;
    // What the hints show: the controller or the keys, whichever was used last (the keys until either is). The mouse
    // doesn't change them, so the hints stay put along the bottom and nothing above them moves.
    private CouchInput _hintInput = CouchInput.Keyboard;
    private PadKind _kind = PadKind.Xbox;
    private CouchContext _context = CouchContext.Games;
    private bool _escapeGoesBack, _collections;
    private bool _isActive;
    private string _clock = string.Empty;
    private IReadOnlyList<CouchHintItem> _hints = [];

    internal CouchBarViewModel(bool withClock = true)
    {
        if (withClock)
        {
            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _clockTimer.Tick += (_, _) => Clock = Now();
        }
        SleepCommand = new RelayCommand(() => Power(PowerAction.Sleep));
        RestartCommand = new RelayCommand(() => Power(PowerAction.Restart));
        ShutDownCommand = new RelayCommand(() => Power(PowerAction.ShutDown));
        // The hints hold brushes from the palette: a new theme picks them again.
        ListenForThemeChanges();
    }

    protected override void OnThemeChanged() => Refresh();

    /// <summary>On while the full-screen Library is: the clock runs only then.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (!SetProperty(ref _isActive, value)) return;
            if (value)
            {
                Clock = Now();
                _clockTimer?.Start();
            }
            else _clockTimer?.Stop();
            OnPropertyChanged(nameof(ShowBattery));
            Refresh();
        }
    }

    /// <summary>The time in Windows' own short format, so 12 or 24 hours as the PC is set.</summary>
    public string Clock
    {
        get => _clock;
        private set => SetProperty(ref _clock, value);
    }

    internal static string Now() => DateTime.Now.ToString("t", CultureInfo.CurrentCulture);

    private PadBattery? _battery;

    /// <summary>The wireless controller's battery, beside the clock; null hides it (none connected, or wired).</summary>
    public PadBattery? Battery
    {
        get => _battery;
        set
        {
            if (!SetProperty(ref _battery, value)) return;
            OnPropertyChanged(nameof(ShowBattery));
            OnPropertyChanged(nameof(BatteryGlyph));
            OnPropertyChanged(nameof(BatteryIsLow));
            OnPropertyChanged(nameof(BatteryWords));
            OnPropertyChanged(nameof(BatterySpoken));
        }
    }

    /// <summary>In Fullscreen mode only, with a wireless controller connected.</summary>
    public bool ShowBattery => _isActive && _battery != null;
    public string BatteryGlyph => _battery?.Glyph ?? string.Empty;
    public bool BatteryIsLow => _battery?.IsLow == true;
    /// <summary>"Low" or "Empty" beside the bars while low, so it isn't told by colour alone; nothing otherwise.</summary>
    public string BatteryWords => _battery is { IsLow: true } b ? b.Words : string.Empty;
    public string BatterySpoken => _battery?.Spoken ?? string.Empty;

    public CouchInput Input => _input;
    public PadKind Kind => _kind;
    public CouchContext Context => _context;

    public IReadOnlyList<CouchHintItem> Hints
    {
        get => _hints;
        private set => SetProperty(ref _hints, value);
    }

    /// <summary>Always in Fullscreen mode, so the row keeps its place: after the mouse, the last controller's or the keys' hints stay.</summary>
    public bool ShowHints => _isActive && _hints.Count > 0;

    /// <summary>LB and RB (L1 and R1) beside the tabs, LT and RT (L2 and R2) beside the collections: only while the controller was used last.</summary>
    public bool ShowShoulders => _isActive && _input == CouchInput.Controller;

    /// <summary>
    /// Whether a card under the pointer looks pointed at: always in Desktop mode, and in Fullscreen mode while the mouse
    /// or a touch was used last. After a controller press or a key it doesn't, so only the focused card looks selected,
    /// not also the one the resting pointer happens to be over; moving the mouse brings it back.
    /// </summary>
    public bool ShowsPointerLook => !_isActive || _input == CouchInput.None;
    public string LeftShoulder => CouchHints.ShoulderNames(_kind).Left;
    public string RightShoulder => CouchHints.ShoulderNames(_kind).Right;
    public string LeftTrigger => CouchHints.TriggerNames(_kind).Left;
    public string RightTrigger => CouchHints.TriggerNames(_kind).Right;

    /// <summary>A controller button was pressed, on this kind of controller.</summary>
    public void NoteController(PadKind kind)
    {
        if (_input == CouchInput.Controller && _kind == kind) return;
        _input = CouchInput.Controller;
        _hintInput = CouchInput.Controller;
        _kind = kind;
        Refresh();
    }

    public void NoteKeyboard()
    {
        if (_input == CouchInput.Keyboard) return;
        _input = CouchInput.Keyboard;
        _hintInput = CouchInput.Keyboard;
        Refresh();
    }

    /// <summary>The mouse moved or clicked, or the screen was touched: cards light up under the pointer again; the hints stay.</summary>
    public void NotePointer()
    {
        if (_input == CouchInput.None) return;
        _input = CouchInput.None;
        Refresh();
    }

    /// <param name="escapeGoesBack">Esc still has something to close before it goes to Desktop mode.</param>
    /// <param name="collections">There are collections to step through from here.</param>
    public void SetContext(CouchContext context, bool escapeGoesBack = false, bool collections = false)
    {
        if (_context == context && _escapeGoesBack == escapeGoesBack && _collections == collections) return;
        _context = context;
        _escapeGoesBack = escapeGoesBack;
        _collections = collections;
        Refresh();
    }

    private void Refresh()
    {
        Hints = CouchHints.For(_input == CouchInput.None ? _hintInput : _input, _kind, _context, _escapeGoesBack, _collections).Select(ToItem).ToList();
        OnPropertyChanged(nameof(Input));
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(Context));
        OnPropertyChanged(nameof(ShowHints));
        OnPropertyChanged(nameof(ShowShoulders));
        OnPropertyChanged(nameof(ShowsPointerLook));
        OnPropertyChanged(nameof(LeftShoulder));
        OnPropertyChanged(nameof(RightShoulder));
        OnPropertyChanged(nameof(LeftTrigger));
        OnPropertyChanged(nameof(RightTrigger));
    }

    private static Brush? BrushOf(string? key) => key == null ? null : AppPalette.Brush(key);

    internal static CouchHintItem ToItem(CouchHint hint) =>
        new(hint.Glyphs, hint.Label, hint.Shape == CouchGlyphShape.Round, BrushOf(hint.Fill), BrushOf(hint.Ink));

    // ------------------------------------------------------------------ Power

    public ICommand SleepCommand { get; }
    public ICommand RestartCommand { get; }
    public ICommand ShutDownCommand { get; }

    /// <summary>Sleep at once; Restart and Shut Down ask first, as they close every program.</summary>
    private static void Power(PowerAction action)
    {
        if (action != PowerAction.Sleep)
        {
            bool restart = action == PowerAction.Restart;
            if (!DialogHost.Current.Confirm(null, restart ? "Restart" : "Shut Down",
                    restart ? "Restart this PC now?" : "Shut down this PC now?",
                    "Windows closes your programs as it does from the Start menu. One with unsaved work can still ask you first.",
                    restart ? "Restart" : "Shut Down", "Cancel"))
                return;
        }
        PowerActions.Run(action);
    }
}
