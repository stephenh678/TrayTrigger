using System;
using System.Collections.Generic;
using System.Linq;

namespace TrayTrigger.Services;

/// <summary>
/// The last Stutter Check and Gaming Check, as the System page's PC Checks tab shows them (checks turned off
/// left out), for the pages that summarise them: Game Details' Your PC card and its pill, and Smart Search.
/// The System page publishes after every run and every click that turns a check off or on.
/// </summary>
public static class PcChecksState
{
    public static StutterCheckReport? Stutter { get; private set; }
    public static StutterCheckReport? Gaming { get; private set; }
    /// <summary>What the last Gaming Check read: the drives, their health and errors, for a game's own drive.</summary>
    public static GamingCheckInputs? GamingInputs { get; private set; }
    /// <summary>The checks turned off now.</summary>
    public static IReadOnlySet<string> TurnedOff { get; private set; } = new HashSet<string>();

    /// <summary>Runs both checks (the System page sets it). Its result arrives through <see cref="Changed"/>.</summary>
    public static Action? RunRequested { get; set; }

    /// <summary>A run finished, or a check was turned off or on. Raised on the UI thread.</summary>
    public static event Action? Changed;

    public static bool HasRun => Stutter != null || Gaming != null;

    public static void Publish(StutterCheckReport? stutter, StutterCheckReport? gaming, GamingCheckInputs? gamingInputs, IEnumerable<string> turnedOff)
    {
        Stutter = stutter;
        Gaming = gaming;
        if (gamingInputs != null) GamingInputs = gamingInputs;
        TurnedOff = new HashSet<string>(turnedOff, StringComparer.Ordinal);
        Changed?.Invoke();
    }

    /// <summary>For tests: as before any run.</summary>
    internal static void Reset()
    {
        Stutter = Gaming = null;
        GamingInputs = null;
        TurnedOff = new HashSet<string>();
        RunRequested = null;
    }

    /// <summary>What needs a look or TrayTrigger can fix: what turns a card's ring amber, and what the pill counts.</summary>
    public static IReadOnlyList<StutterCheckItem> Problems(StutterCheckReport? report) =>
        report?.Items.Where(i => i.Verdict is StutterVerdict.NeedsLook or StutterVerdict.CanFix).ToList() ?? [];
}
