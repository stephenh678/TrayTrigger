using System.Collections.Generic;

namespace TrayTrigger.Services;

/// <summary>What was used last in Fullscreen mode: it decides which hints show along the bottom.</summary>
public enum CouchInput
{
    /// <summary>The mouse, touch, or nothing yet: no hints, as everything on screen can be pointed at.</summary>
    None,
    Controller,
    Keyboard,
}

/// <summary>Where focus is in Fullscreen mode: the hints say what the buttons do there.</summary>
public enum CouchContext
{
    /// <summary>On a game (or nothing yet).</summary>
    Games,
    /// <summary>In the bar above the games: tabs, search, sort, Power.</summary>
    TopBar,
    /// <summary>In an open menu or drop-down.</summary>
    Menu,
    /// <summary>On a tool, on the Apps tab: X launches it, A opens its Edit Tool, Menu is the app's menu.</summary>
    Tools,
    /// <summary>On the search keyboard a controller opened.</summary>
    Typing,
}

/// <summary>How a hint's button is drawn: a round face button in its controller's colors, or a key cap.</summary>
public enum CouchGlyphShape { Round, Cap }

/// <summary>
/// One hint along the bottom of Fullscreen mode: the button (as its controller or keyboard names it), how it
/// is drawn, and what it does. <see cref="Fill"/> and <see cref="Ink"/> name brushes in Colors.xaml: the controllers'
/// own colors (Xbox's lettered buttons, PlayStation's shapes), the same in every theme.
/// </summary>
public sealed record CouchHint(IReadOnlyList<string> Glyphs, string Label, CouchGlyphShape Shape = CouchGlyphShape.Cap,
    string? Fill = null, string? Ink = null);

/// <summary>
/// The hints for what was used last and where focus is. A controller shows its own buttons (Xbox or PlayStation); the
/// keyboard shows the keys that already work; the mouse or touch shows none. Only buttons that do something there are
/// listed.
/// </summary>
public static class CouchHints
{
    // Brushes in Colors.xaml, by name.
    private const string XboxInk = "BrushPadXboxInk", PlayStationFill = "BrushPadPlayStation";

    /// <summary>
    /// What each button does in the Library and Fullscreen mode, for Settings' Controller card: the shoulder, trigger,
    /// View and Menu buttons and the D-pad first, then the four face buttons.
    /// </summary>
    public static IReadOnlyList<CouchHint> Legend(PadKind kind)
    {
        var (left, right) = ShoulderNames(kind);
        var (leftTrigger, rightTrigger) = TriggerNames(kind);
        bool ps = kind == PadKind.PlayStation;
        return
        [
            new([left], "Previous tab"),
            new([right], "Next tab"),
            new([leftTrigger], "Previous collection"),
            new([rightTrigger], "Next collection"),
            ViewButton(kind, "Fullscreen or Desktop mode"),
            new([ps ? "Options" : "Menu"], "The game's menu"),
            new(["D-pad"], "Move (the left stick too)"),
            Face(kind, 'A', "Game Details, or press a button"),
            Face(kind, 'B', "Back"),
            Face(kind, 'X', "Play"),
            Face(kind, 'Y', "Search"),
        ];
    }

    private static CouchHint Face(PadKind kind, char xbox, string label) => kind == PadKind.PlayStation
        ? xbox switch
        {
            'A' => new(["✕"], label, CouchGlyphShape.Round, PlayStationFill, "BrushPadCross"),
            'B' => new(["○"], label, CouchGlyphShape.Round, PlayStationFill, "BrushPadCircle"),
            'X' => new(["□"], label, CouchGlyphShape.Round, PlayStationFill, "BrushPadSquare"),
            _ => new(["△"], label, CouchGlyphShape.Round, PlayStationFill, "BrushPadTriangle"),
        }
        : xbox switch
        {
            'A' => new(["A"], label, CouchGlyphShape.Round, "BrushPadXboxA", XboxInk),
            'B' => new(["B"], label, CouchGlyphShape.Round, "BrushPadXboxB", XboxInk),
            'X' => new(["X"], label, CouchGlyphShape.Round, "BrushPadXboxX", XboxInk),
            _ => new(["Y"], label, CouchGlyphShape.Round, "BrushPadXboxY", XboxInk),
        };

    private static CouchHint Shoulders(PadKind kind) =>
        new(kind == PadKind.PlayStation ? ["L1", "R1"] : ["LB", "RB"], "Tabs");

    /// <summary>The triggers step through the collections: only where there are some, so not on the Apps tab.</summary>
    private static CouchHint[] Triggers(PadKind kind, bool collections) =>
        collections ? [new(kind == PadKind.PlayStation ? ["L2", "R2"] : ["LT", "RT"], "Collections")] : [];

    private static CouchHint[] TabKeys(bool collections) =>
        collections ? [Keys("Tabs", "Ctrl", "Tab"), Keys("Collections", "Ctrl", "PgDn")] : [Keys("Tabs", "Ctrl", "Tab")];

    private static CouchHint MenuButton(PadKind kind, string label = "Game menu") =>
        new([kind == PadKind.PlayStation ? "Options" : "Menu"], label);

    /// <summary>Into Fullscreen mode and out again. B never leaves, so on the games this says how to.</summary>
    private static CouchHint ViewButton(PadKind kind, string label = "Desktop mode") =>
        new([kind == PadKind.PlayStation ? "Create" : "View"], label);

    private static CouchHint Keys(string label, params string[] keys) => new(keys, label);

    private static CouchHint Escape(bool goesBack) => Keys(goesBack ? "Back" : "Desktop mode", "Esc");

    /// <summary>The names of the shoulder buttons beside the tab row: LB and RB, or L1 and R1.</summary>
    public static (string Left, string Right) ShoulderNames(PadKind kind) =>
        kind == PadKind.PlayStation ? ("L1", "R1") : ("LB", "RB");

    /// <summary>The names of the triggers beside the collections: LT and RT, or L2 and R2.</summary>
    public static (string Left, string Right) TriggerNames(PadKind kind) =>
        kind == PadKind.PlayStation ? ("L2", "R2") : ("LT", "RT");

    /// <param name="escapeGoesBack">A search, a selection or the grid of all games is there for Esc to close; with nothing left it goes to Desktop mode.</param>
    /// <param name="collections">There are collections to step through here (LibraryViewModel.CanStepCollections).</param>
    public static IReadOnlyList<CouchHint> For(CouchInput input, PadKind kind, CouchContext context, bool escapeGoesBack = false, bool collections = false) => input switch
    {
        CouchInput.Controller => context switch
        {
            CouchContext.Menu => [Face(kind, 'A', "Select"), Face(kind, 'B', "Close")],
            CouchContext.TopBar => [Shoulders(kind), .. Triggers(kind, collections), Face(kind, 'A', "Select"), Face(kind, 'B', "Back to games")],
            CouchContext.Typing => [Face(kind, 'A', "Type"), Face(kind, 'X', "Backspace"), Face(kind, 'Y', "Space"), Face(kind, 'B', "Close keyboard")],
            // As on a game, slot for slot: X starts it, A opens Edit Tool, Menu is its menu.
            CouchContext.Tools => [Shoulders(kind), Face(kind, 'Y', "Search"), Face(kind, 'X', "Launch"), Face(kind, 'A', "Details"), MenuButton(kind, "App menu"), ViewButton(kind)],
            _ => [Shoulders(kind), .. Triggers(kind, collections), Face(kind, 'Y', "Search"), Face(kind, 'X', "Play"), Face(kind, 'A', "Details"), MenuButton(kind), ViewButton(kind)],
        },
        CouchInput.Keyboard => context switch
        {
            CouchContext.Menu => [Keys("Select", "Enter"), Keys("Close", "Esc")],
            CouchContext.TopBar => [.. TabKeys(collections), Keys("Select", "Enter"), Escape(escapeGoesBack)],
            CouchContext.Typing => [Keys("Select", "Enter"), Escape(escapeGoesBack)],
            CouchContext.Tools => [.. TabKeys(false), Keys("Search", "Ctrl", "F"), Keys("Launch", "Ctrl", "Enter"), Keys("Details", "Enter"), Escape(escapeGoesBack)],
            _ => [.. TabKeys(collections), Keys("Search", "Ctrl", "F"), Keys("Play", "Ctrl", "Enter"), Keys("Details", "Enter"), Escape(escapeGoesBack)],
        },
        _ => [],
    };
}
