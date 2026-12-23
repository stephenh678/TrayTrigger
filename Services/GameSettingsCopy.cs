using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>One thing Copy Settings can copy: a line in its checklist, made of one or more of the game's settings.</summary>
public enum CopyItem { RunAsAdmin, CloseLauncher, Profile, CpuCores, Hdr, Dlss, Display, Screens, Sound, Scripts }

/// <summary>What is known of DLSS on the game being copied to: no NVIDIA driver, still looking in its folder, or whether it uses DLSS.</summary>
public enum DlssHere { NoDriver, Checking, No, Yes }

/// <summary>A checklist line: the item, its section (the Settings tab's own), its label, the value it would copy, and
/// whether this game already has that value (<paramref name="Same"/>), so there is nothing to copy for it.
/// <paramref name="NotHere"/>: why it can't be copied to this game, when it can't.</summary>
public sealed record CopyLine(CopyItem Item, string Section, string Label, string Value, string Was, bool Same = false, string? NotHere = null)
{
    /// <summary>Copying to several games: how many it changes, and which can't take it ("changes 8 of 10 games; Celeste has no DLSS"). Null for one game.</summary>
    public string? Reach { get; init; }

    /// <summary>The line can be ticked: it differs, and this game can take it.</summary>
    public bool CanCopy => !Same && NotHere == null;
}

/// <summary>Names for the ids a game keeps: a monitor, a sound output and a microphone. Empty id means the default.</summary>
public sealed record CopyNames(Func<string, string> Monitor, Func<string, string> Output, Func<string, string> Microphone)
{
    /// <summary>The PC's monitors and sound devices as they are now; one that isn't connected is named as such.</summary>
    public static CopyNames FromThisPc() => From(
        Safe(() => DisplayModeService.Shared.AvailableMonitors()) ?? [],
        Safe(() => AudioOutputService.Shared.AvailableDevices()) ?? [],
        Safe(() => AudioOutputService.SharedInput.AvailableDevices()) ?? []);

    /// <summary>Names from these lists. An id that isn't in them is a device that isn't connected (the lists hold structs,
    /// so a miss is looked for by name, never as a default entry).</summary>
    internal static CopyNames From(IReadOnlyList<MonitorInfo> monitors, IReadOnlyList<AudioDevice> outputs, IReadOnlyList<AudioDevice> mics) => new(
        id => id.Length == 0 ? "Main display"
            : monitors.Where(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase))
                .Select(m => string.IsNullOrWhiteSpace(m.Name) ? $"Display {m.Number}" : m.Name).FirstOrDefault() ?? "A monitor that isn't connected",
        id => id.Length == 0 ? "Default" : Named(outputs, id) ?? "A sound output that isn't connected",
        id => id.Length == 0 ? "Default" : Named(mics, id) ?? "A microphone that isn't connected");

    private static string? Named(IReadOnlyList<AudioDevice> devices, string id) =>
        devices.Where(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)).Select(d => d.Name).FirstOrDefault();

    /// <summary>For the tests: ids read as they are.</summary>
    public static CopyNames Plain { get; } = new(id => id.Length == 0 ? "Main display" : id, id => id.Length == 0 ? "Default" : id, id => id.Length == 0 ? "Default" : id);

    private static T? Safe<T>(Func<T> read) where T : class
    {
        try { return read(); }
        catch (Exception ex)
        {
            LoggingService.Swallowed("CopySettings", ex, "listing monitors or sound devices for Copy Settings");
            return null;
        }
    }
}

/// <summary>
/// Copy Settings: what another game would bring to this one, and the copy itself. Only how a game launches and runs is
/// copied (launch options, profile, CPU cores, HDR, the DLSS Override, display and sound, scripts); never what makes it
/// this game (its title, art, program, folder, arguments, hotkey, store, categories, collections, notes, play time).
/// The DLSS Override is offered only when both games use DLSS, and is written to NVIDIA's driver by the caller, as Save
/// writes it; everything else is plain values in, text out.
/// </summary>
public static class GameSettingsCopy
{
    public const string LaunchSection = "Launch", PerformanceSection = "Performance", DisplaySection = "Display & Sound", ScriptsSection = "Scripts";

    /// <summary>The lines where <paramref name="from"/> differs from <paramref name="to"/> and can be copied, in the Settings tab's order.</summary>
    public static IReadOnlyList<CopyLine> Differences(GameEntry from, GameEntry to, CopyNames names, DlssHere dlss = DlssHere.NoDriver) =>
        Lines(from, to, names, dlss).Where(l => l.CanCopy).ToList();

    /// <summary>
    /// Every line, in the Settings tab's order, so the other game's whole setup can be shown. A line this game already
    /// has the same is <see cref="CopyLine.Same"/>; one that can't be copied to this game says why in
    /// <see cref="CopyLine.NotHere"/>. <paramref name="dlss"/>: what is known of DLSS on this game; no NVIDIA driver means
    /// no DLSS line at all, as the Settings tab has no DLSS card then.
    /// </summary>
    public static IReadOnlyList<CopyLine> Lines(GameEntry from, GameEntry to, CopyNames names, DlssHere dlss = DlssHere.NoDriver)
    {
        var lines = new List<CopyLine>();
        // notHere: why the line can't be copied to this game, given whether the two games already match; null when it can.
        void Add(CopyItem item, string section, string label, Func<GameEntry, string> value, Func<GameEntry, object> key, Func<bool, string?>? notHere = null)
        {
            bool same = Equals(key(from), key(to));
            string? why = notHere?.Invoke(same);
            lines.Add(new CopyLine(item, section, label, value(from), value(to), same && why == null, why));
        }

        Add(CopyItem.RunAsAdmin, LaunchSection, "Run as administrator", g => YesNo(g.RunAsAdmin), g => g.RunAsAdmin);
        // Only between two games a launcher starts: Edit Game hides it for a local or itch.io game, where it does nothing.
        Add(CopyItem.CloseLauncher, LaunchSection, "Close the launcher after the game exits", g => YesNo(g.CloseLauncherOnExit), g => g.CloseLauncherOnExit,
            _ => !ClosesALauncher(to) ? "this game doesn't start through a launcher"
                : !ClosesALauncher(from) ? $"{from.Name} doesn't start through a launcher" : null);
        Add(CopyItem.Profile, PerformanceSection, "Performance Profile", g => g.PerformanceProfile.ToString(), g => g.PerformanceProfile);
        Add(CopyItem.CpuCores, PerformanceSection, "CPU Cores", CpuText, g => (g.CpuAffinity, g.CpuAffinity == CpuAffinityMode.Default ? 0 : g.CpuCoresDelaySeconds));
        Add(CopyItem.Hdr, PerformanceSection, "HDR and Auto HDR", HdrText, g => (g.Hdr, g.AutoHdr));
        if (dlss != DlssHere.NoDriver && !(dlss == DlssHere.Checking && !HasDlss(from)))
            Add(CopyItem.Dlss, PerformanceSection, DlssLabel, DlssText, DlssKey,
                // Only an override to copy: taking one off is this game's own switch, not something to take from another game.
                same => same ? null
                    : !HasDlss(from) ? "turn it off on this game's Settings tab"
                    : dlss == DlssHere.Checking ? LookingForDlss
                    : dlss == DlssHere.No ? "this game doesn't include DLSS" : null);
        Add(CopyItem.Display, DisplaySection, "Display", g => DisplayText(g, names), g => (Id(g.DisplayMonitorId), DisplayModeService.RequestedMode(g)));
        Add(CopyItem.Screens, DisplaySection, "Screens", ScreensText, g => (g.MakeMainDisplay, g.DimOtherScreens, g.KeepMouseOnGameScreen));
        Add(CopyItem.Sound, DisplaySection, "Sound", g => SoundText(g, names), g => (Id(g.AudioOutputDeviceId), Id(g.AudioInputDeviceId)));
        Add(CopyItem.Scripts, ScriptsSection, "Scripts and their options", ScriptsText, ScriptsKey);
        return lines;
    }

    /// <summary>
    /// The lines for copying to several games at once. One can be ticked when at least one of them would change, and says
    /// how many would and which can't take it (<see cref="CopyLine.Reach"/>).
    /// </summary>
    public static IReadOnlyList<CopyLine> LinesForMany(GameEntry from, IReadOnlyList<GameEntry> to, CopyNames names, Func<GameEntry, DlssHere> dlss)
    {
        var each = to.Select(g => (Game: g, Lines: Lines(from, g, names, dlss(g)))).ToList();
        return each.SelectMany(e => e.Lines.Select(l => (e.Game, Line: l))).GroupBy(x => x.Line.Item).OrderBy(g => g.Key).Select(group =>
        {
            var line = group.First().Line with { Was = string.Empty, Same = false, NotHere = null };
            int change = group.Count(x => x.Line.CanCopy);
            var unfit = group.Where(x => x.Line.NotHere != null).ToList();
            if (unfit.FirstOrDefault(x => x.Line.NotHere == LookingForDlss).Line != null) return line with { NotHere = "looking for DLSS in these games..." };
            if (change == 0 && unfit.Count == 0) return line with { Same = true };
            if (change == 0)
                return line with
                {
                    NotHere = line.Item == CopyItem.Dlss && !HasDlss(from) ? "turn it off with DLSS Override on the menu"
                        : line.Item == CopyItem.CloseLauncher && !ClosesALauncher(from) ? $"{from.Name} doesn't start through a launcher"
                        : unfit.Count < to.Count ? "already the same on the games that can take it"
                        : line.Item == CopyItem.Dlss ? "none of these games include DLSS" : "none of these games start through a launcher",
                };
            string reach = change == to.Count && to.Count > 1 ? $"changes all {to.Count} games" : $"changes {change} of {EnglishText.Count(to.Count, "game")}";
            if (unfit.Count > 0)
            {
                bool one = unfit.Count == 1;
                reach += $"; {EnglishText.JoinList(NamesOf(unfit.Select(x => x.Game).ToList()))} "
                    + (line.Item == CopyItem.Dlss ? (one ? "has no DLSS" : "have no DLSS") : one ? "doesn't start through a launcher" : "don't start through a launcher");
            }
            return line with { Reach = reach };
        }).ToList();
    }

    /// <summary>Up to three names, then how many more.</summary>
    private static List<string> NamesOf(IReadOnlyList<GameEntry> games) =>
        games.Count <= 3 ? games.Select(g => g.Name).ToList() : [.. games.Take(2).Select(g => g.Name), $"{games.Count - 2} more"];

    private const string LookingForDlss = "looking for DLSS in this game...";

    /// <summary>Whether a game has anything set worth copying: anything that differs from a new game's settings.</summary>
    public static bool HasSettings(GameEntry game) =>
        Differences(game, new GameEntry(), CopyNames.Plain).Count > 0 || (game.CloseLauncherOnExit && ClosesALauncher(game)) || HasDlss(game);

    /// <summary>Something <paramref name="from"/> would bring to <paramref name="to"/>; its DLSS Override counts whether or
    /// not this game turns out to use DLSS, which is only found once the box is open.</summary>
    private static bool HasSomethingFor(GameEntry from, GameEntry to) =>
        Differences(from, to, CopyNames.Plain).Count > 0 || (HasDlss(from) && !Equals(DlssKey(from), DlssKey(to)));

    /// <summary>Copy Settings would list <paramref name="from"/> for <paramref name="to"/>.</summary>
    public static bool HasSomethingToCopy(GameEntry from, GameEntry to) => HasSettings(from) && HasSomethingFor(from, to);

    private const string DlssLabel = "NVIDIA DLSS Override";
    private static object DlssKey(GameEntry g) => (HasDlss(g), HasDlss(g) ? g.DlssPreset : default);

    /// <summary>TrayTrigger holds a DLSS Override for the game.</summary>
    public static bool HasDlss(GameEntry g) => g.DlssSettings.Count > 0;

    private static string DlssText(GameEntry g) => !HasDlss(g) ? "Off"
        : g.DlssPreset == DlssPresetChoice.Recommended ? "On · NVIDIA recommended preset" : "On · the game's own preset";

    /// <summary>A launcher starts the game, so there is one to close after it: Edit Game's own test (any store but itch.io).</summary>
    private static bool ClosesALauncher(GameEntry g) =>
        g.IsSteamGame || g.IsGogGame || g.IsEaGame || g.IsEpicGame || g.IsUbisoftGame || g.IsXboxGame || g.IsBattleNetGame || g.IsRockstarGame || g.IsAmazonGame;

    /// <summary>A short line under a game's name in the list: "Aggressive · V-Cache cores · HDR on · 1 script".</summary>
    public static string Summary(GameEntry game, CopyNames names)
    {
        var parts = new List<string>();
        if (game.PerformanceProfile != PerformanceProfileMode.Off) parts.Add(game.PerformanceProfile.ToString());
        if (game.CpuAffinity != CpuAffinityMode.Default) parts.Add(CpuTopology.MenuLabel(game.CpuAffinity));
        if (game.Hdr != HdrMode.ProfileDefault) parts.Add($"HDR {(game.Hdr == HdrMode.On ? "on" : "off")}");
        if (Id(game.DisplayMonitorId).Length > 0 || DisplayModeService.RequestedMode(game) != null) parts.Add(DisplayText(game, names, brief: true));
        if (Id(game.AudioOutputDeviceId).Length > 0) parts.Add(names.Output(Id(game.AudioOutputDeviceId)));
        if (game.RunAsAdmin) parts.Add("Run as administrator");
        int scripts = (game.PreLaunchScriptPath.Length > 0 ? 1 : 0) + (game.PostExitScriptPath.Length > 0 && !string.Equals(game.PostExitScriptPath, game.PreLaunchScriptPath, StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        if (scripts > 0) parts.Add(scripts == 1 ? "1 script" : "2 scripts");
        if (parts.Count == 0 && game.CloseLauncherOnExit && ClosesALauncher(game)) parts.Add("Closes its launcher");
        return parts.Count == 0 ? "Other options set" : string.Join(" · ", parts);
    }

    /// <summary>Writes the chosen items from <paramref name="from"/> onto <paramref name="to"/>. Not the DLSS Override, which
    /// lives in NVIDIA's driver: the caller writes that, after.</summary>
    public static void Apply(GameEntry from, GameEntry to, IReadOnlyCollection<CopyItem> items)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case CopyItem.RunAsAdmin: to.RunAsAdmin = from.RunAsAdmin; break;
                case CopyItem.CloseLauncher: to.CloseLauncherOnExit = from.CloseLauncherOnExit; break;
                case CopyItem.Profile: to.PerformanceProfile = from.PerformanceProfile; break;
                case CopyItem.CpuCores:
                    to.CpuAffinity = from.CpuAffinity;
                    to.CpuCoresDelaySeconds = from.CpuCoresDelaySeconds;
                    break;
                case CopyItem.Hdr:
                    to.Hdr = from.Hdr;
                    to.AutoHdr = from.AutoHdr;
                    break;
                case CopyItem.Display:
                    to.DisplayMonitorId = from.DisplayMonitorId;
                    to.DisplayWidth = from.DisplayWidth;
                    to.DisplayHeight = from.DisplayHeight;
                    to.DisplayRefreshHz = from.DisplayRefreshHz;
                    break;
                case CopyItem.Screens:
                    to.MakeMainDisplay = from.MakeMainDisplay;
                    to.DimOtherScreens = from.DimOtherScreens;
                    to.KeepMouseOnGameScreen = from.KeepMouseOnGameScreen;
                    break;
                case CopyItem.Sound:
                    to.AudioOutputDeviceId = from.AudioOutputDeviceId;
                    to.AudioInputDeviceId = from.AudioInputDeviceId;
                    break;
                case CopyItem.Scripts:
                    to.PreLaunchScriptPath = from.PreLaunchScriptPath;
                    to.PostExitScriptPath = from.PostExitScriptPath;
                    to.WaitForPreLaunchScript = from.WaitForPreLaunchScript;
                    to.PreLaunchScriptTimeoutSeconds = from.PreLaunchScriptTimeoutSeconds;
                    to.AbortLaunchOnScriptFailure = from.AbortLaunchOnScriptFailure;
                    to.RunScriptsHidden = from.RunScriptsHidden;
                    to.RunScriptsAsAdmin = from.RunScriptsAsAdmin;
                    to.ScriptArguments = from.ScriptArguments;
                    to.SkipDefaultScripts = from.SkipDefaultScripts;
                    break;
            }
        }
    }

    /// <summary>Everything Copy Settings can write, as a game had it: kept for Undo.</summary>
    public static GameEntry Snapshot(GameEntry game)
    {
        var copy = new GameEntry();
        Apply(game, copy, Enum.GetValues<CopyItem>());
        return copy;
    }

    /// <summary>Puts back what <see cref="Snapshot"/> kept: only <paramref name="items"/> when given, else everything.</summary>
    public static void Restore(GameEntry snapshot, GameEntry game, IReadOnlyCollection<CopyItem>? items = null) =>
        Apply(snapshot, game, items ?? Enum.GetValues<CopyItem>());

    /// <summary>"Forza Horizon 5: 8 settings copied from Forza Horizon 4", each old and new value in the detail.</summary>
    public static (string Text, string Detail) Describe(string fromName, string toName, IReadOnlyList<CopyLine> copied, int count) =>
        ($"{toName}: {Settings(count)} copied from {fromName}", string.Join("\n", copied.Select(l => $"{l.Label}: {l.Was} -> {l.Value}")));

    /// <summary>A copy made: the game, what it had before (for Undo), where the settings came from, and which were copied.
    /// <paramref name="DlssBefore"/>: the game's DLSS Override and preset before, when the copy changes them.
    /// <paramref name="IsReset"/>: Reset to Defaults, which copies from how a new game starts.</summary>
    public sealed record Done(GameEntry Target, GameEntry Before, string FromName, IReadOnlyList<CopyItem> Items,
        (bool On, DlssPresetChoice Preset)? DlssBefore = null, bool IsReset = false)
    {
        public int Count => Items.Count;
    }

    /// <summary>
    /// The copy: writes the ticked lines onto the game and records it in Activity &amp; History (a profile, CPU cores,
    /// HDR or Auto HDR change also as its own entry, as a change on a card's menu is). The caller saves the library.
    /// </summary>
    public static Done Copy(GameEntry from, GameEntry to, IReadOnlyList<CopyLine> lines) =>
        Write(from, to, lines, Describe(from.Name, to.Name, lines, lines.Count), reset: false);

    private static Done Write(GameEntry from, GameEntry to, IReadOnlyList<CopyLine> lines, (string Text, string Detail) said, bool reset)
    {
        var done = Write(from, to, lines, reset);
        RecordPerformance(done.Before, to);
        Record(said.Text, said.Detail, to.Name);
        return done;
    }

    private static Done Write(GameEntry from, GameEntry to, IReadOnlyList<CopyLine> lines, bool reset)
    {
        var before = Snapshot(to);
        var items = lines.Select(l => l.Item).ToList();
        Apply(from, to, items);
        return new Done(to, before, from.Name, items, items.Contains(CopyItem.Dlss) ? (HasDlss(to), to.DlssPreset) : null, reset);
    }

    private static void Record(string text, string? detail, string? game)
    {
        ActivityService.Add(ActivityLevel.Change, text, subject: game, detail: detail);
        LoggingService.Info("CopySettings", text);
    }

    // --- Several games at once ---

    /// <summary>
    /// Copies the ticked items onto each game, only what differs there and that it can take; a game with nothing to change is
    /// left out of what is returned. One Activity &amp; History entry for all of them, each game's changes on its own line.
    /// The caller saves the library.
    /// </summary>
    public static IReadOnlyList<Done> CopyToMany(GameEntry from, IReadOnlyList<GameEntry> to, IReadOnlyCollection<CopyItem> items, CopyNames names, Func<GameEntry, DlssHere> dlss)
    {
        var plan = to.Where(g => g.Id != from.Id).Select(g => (Game: g, Lines: (IReadOnlyList<CopyLine>)Lines(from, g, names, dlss(g)).Where(l => l.CanCopy && items.Contains(l.Item)).ToList()))
            .Where(p => p.Lines.Count > 0).ToList();
        if (plan.Count == 0) return [];
        var done = plan.Select(p => Write(from, p.Game, p.Lines, reset: false)).ToList();
        Record($"Settings copied from {from.Name} to {EnglishText.Count(done.Count, "game")}", DetailOf(plan), done.Count == 1 ? done[0].Target.Name : null);
        return done;
    }

    /// <summary>Reset to Defaults for each game that isn't already as a new game starts, with one Activity &amp; History entry.</summary>
    public static IReadOnlyList<Done> ResetMany(IReadOnlyList<GameEntry> games, PerformanceProfileMode newGameProfile, CopyNames names)
    {
        var plan = games.Select(g => (Game: g, Lines: ResetLines(g, newGameProfile, names))).Where(p => p.Lines.Count > 0).ToList();
        if (plan.Count == 0) return [];
        var done = plan.Select(p => Write(Defaults(newGameProfile), p.Game, p.Lines, reset: true)).ToList();
        Record($"{EnglishText.Count(done.Count, "game")} reset to defaults", DetailOf(plan), done.Count == 1 ? done[0].Target.Name : null);
        return done;
    }

    /// <summary>Undo for several games, as <see cref="Undo"/> does for one, with one entry.</summary>
    public static void UndoMany(IReadOnlyList<Done> done)
    {
        if (done.Count == 0) return;
        foreach (var one in done) Restore(one.Before, one.Target, one.Items);
        string games = EnglishText.Count(done.Count, "game");
        Record(done[0].IsReset ? $"{games}: reset to defaults undone" : $"{games}: settings copied from {done[0].FromName} put back",
            string.Join("\n", done.Select(d => d.Target.Name)), done.Count == 1 ? done[0].Target.Name : null);
    }

    private static string DetailOf(IEnumerable<(GameEntry Game, IReadOnlyList<CopyLine> Lines)> plan) =>
        string.Join("\n", plan.Select(p => $"{p.Game.Name} - {string.Join(" · ", p.Lines.Select(l => $"{l.Label}: {l.Was} -> {l.Value}"))}"));

    /// <summary>"Reset the settings of 8 games?", naming what goes back on any of them.</summary>
    public static (string Question, string Detail) ResetManyQuestion(IReadOnlyList<GameEntry> games, PerformanceProfileMode newGameProfile, CopyNames names)
    {
        var items = games.SelectMany(g => ResetLines(g, newGameProfile, names)).Select(l => l.Item).Distinct().OrderBy(i => i).Select(ShortName).ToList();
        return ($"Reset the settings of {EnglishText.Count(games.Count, "game")}?",
            $"Their {(items.Count == 0 ? "launch, performance, display, sound and script settings" : EnglishText.JoinList(items))} go back to how a new game starts. "
            + "Their titles, art, notes and play time stay as they are, and Undo is offered after.");
    }

    /// <summary>The toast after several games.</summary>
    public static string ToastText(IReadOnlyList<Done> done) => done.Count == 1 ? ToastText(done[0])
        : done[0].IsReset ? $"Reset to defaults · {done.Count} games" : $"Copied settings from {done[0].FromName} to {done.Count} games";

    // --- Reset to Defaults ---

    /// <summary>How a game newly added starts: a new game's settings, on the profile new games get (System).</summary>
    public static GameEntry Defaults(PerformanceProfileMode newGameProfile) => new() { Name = "defaults", PerformanceProfile = newGameProfile };

    /// <summary>
    /// What Reset to Defaults would change on <paramref name="game"/>, in the Settings tab's order: every setting Copy Settings
    /// covers that isn't as a new game has it. Unlike a copy, it takes a DLSS Override off. Close the launcher counts only for
    /// a game a launcher starts, as the Settings tab shows it only there, and only when it is on.
    /// </summary>
    public static IReadOnlyList<CopyLine> ResetLines(GameEntry game, PerformanceProfileMode newGameProfile, CopyNames names) =>
        Lines(Defaults(newGameProfile), game, names, DlssHere.Yes)
            .Where(l => !l.Same && (l.NotHere == null || l.Item == CopyItem.Dlss || (l.Item == CopyItem.CloseLauncher && ClosesALauncher(game) && l.Value != l.Was)))
            .Select(l => l with { NotHere = null })
            .ToList();

    /// <summary>Puts the lines back as a new game has them, and records it in Activity &amp; History with each old and new value.
    /// The caller saves the library, and takes a DLSS Override off in the driver.</summary>
    public static Done Reset(GameEntry game, IReadOnlyList<CopyLine> lines, PerformanceProfileMode newGameProfile) =>
        Write(Defaults(newGameProfile), game, lines,
            lines.Count == 0
                ? ($"{game.Name}: settings put back to defaults", "Nothing was different.")
                : ($"{game.Name}: {Settings(lines.Count)} put back to defaults", string.Join("\n", lines.Select(l => $"{l.Label}: {l.Was} -> {l.Value}"))),
            reset: true);

    /// <summary>The confirm's question and what it names: "Its Performance Profile, display and sound go back to how a new game starts."</summary>
    public static (string Question, string Detail) ResetQuestion(GameEntry game, IReadOnlyList<CopyLine> lines) =>
        ($"Reset {game.Name}'s settings?",
         $"Its {(lines.Count == 0 ? "launch, performance, display, sound and script settings" : EnglishText.JoinList(lines.Select(l => ShortName(l.Item)).ToList()))} go back to how a new game starts. " +
         "Its title, art, notes and play time stay as they are, and Undo is offered after.");

    private static string ShortName(CopyItem item) => item switch
    {
        CopyItem.RunAsAdmin => "Run as administrator",
        CopyItem.CloseLauncher => "Close the launcher",
        CopyItem.Profile => "Performance Profile",
        CopyItem.CpuCores => "CPU Cores",
        CopyItem.Hdr => "HDR",
        CopyItem.Dlss => "DLSS Override",
        CopyItem.Display => "display",
        CopyItem.Screens => "screen options",
        CopyItem.Sound => "sound",
        _ => "scripts",
    };


    /// <summary>
    /// Undo: puts back what the copy changed, as the game had it before, and records that too. Only what was copied: a
    /// setting changed some other way while Undo was on offer stays as it is now. The caller saves the library.
    /// </summary>
    public static void Undo(Done done)
    {
        var copied = Snapshot(done.Target);
        Restore(done.Before, done.Target, done.Items);
        RecordPerformance(copied, done.Target);
        string text = done.IsReset ? $"{done.Target.Name}: reset to defaults undone" : $"{done.Target.Name}: settings copied from {done.FromName} put back";
        ActivityService.Add(ActivityLevel.Change, text, subject: done.Target.Name);
        LoggingService.Info("CopySettings", text);
    }

    /// <summary>"Copied 8 settings from Forza Horizon 4", the toast's words; "Reset to defaults · Halo Infinite", with the
    /// words first so a long name is what gets cut.</summary>
    public static string ToastText(Done done) => done.IsReset
        ? $"Reset to defaults · {done.Target.Name}"
        : $"Copied {Settings(done.Count)} from {done.FromName}";

    private static void RecordPerformance(GameEntry was, GameEntry now)
    {
        if (was.PerformanceProfile != now.PerformanceProfile) PerformanceActivity.GameChanged(now, was.PerformanceProfile, now.PerformanceProfile);
        if (was.CpuAffinity != now.CpuAffinity) PerformanceActivity.GameChanged(now, was.CpuAffinity, now.CpuAffinity);
        if (was.Hdr != now.Hdr) PerformanceActivity.GameChanged(now, was.Hdr, now.Hdr);
        if (was.AutoHdr != now.AutoHdr) PerformanceActivity.AutoHdrGameChanged(now, was.AutoHdr, now.AutoHdr);
    }

    public static string Settings(int count) => count == 1 ? "1 setting" : $"{count} settings";

    // --- Which games the list offers first ---

    public enum Group { SimilarName, PlayedRecently, Other }

    /// <summary>
    /// The games to copy from, likely ones first: those whose name starts with the same word as this one's (Forza
    /// Horizon 4 for Forza Horizon 5), then those played in the last 60 days (latest first), then the rest by name.
    /// Only games with something set that this one doesn't have (one set up the same way has nothing to copy), and
    /// never the game itself. A hidden game is left out, as from every list but the Hidden tab, unless this one is hidden too.
    /// </summary>
    /// <param name="named">A game asked for by name (its id): offered even when it is hidden.</param>
    public static IReadOnlyList<(GameEntry Game, Group Group)> Candidates(GameEntry target, IEnumerable<GameEntry> games, DateTime utcNow, string? named = null)
    {
        string first = FirstWord(target.Name);
        var list = games.Where(g => g.Id != target.Id && (!g.IsHidden || target.IsHidden || g.Id == named) && HasSettings(g) && HasSomethingFor(g, target))
            .Select(g => (Game: g, Group: first.Length > 0 && FirstWord(g.Name) == first ? Group.SimilarName
                : g.LastPlayed is { } played && utcNow - played.ToUniversalTime() <= TimeSpan.FromDays(60) ? Group.PlayedRecently : Group.Other))
            .ToList();
        return InOrder(list);
    }

    /// <summary>
    /// The games to copy from onto several: any with something set that one of the others doesn't have, one of the selected
    /// games included, so it can be the one the rest follow. No similar names: they would be similar to one game of many.
    /// </summary>
    public static IReadOnlyList<(GameEntry Game, Group Group)> CandidatesForMany(IReadOnlyList<GameEntry> targets, IEnumerable<GameEntry> games, DateTime utcNow) =>
        InOrder(games.Where(g => (!g.IsHidden || targets.All(t => t.IsHidden)) && HasSettings(g) && targets.Any(t => t.Id != g.Id && HasSomethingFor(g, t)))
            .Select(g => (g, g.LastPlayed is { } played && utcNow - played.ToUniversalTime() <= TimeSpan.FromDays(60) ? Group.PlayedRecently : Group.Other)));

    private static List<(GameEntry Game, Group Group)> InOrder(IEnumerable<(GameEntry Game, Group Group)> list) => list
        .OrderBy(c => c.Group)
        .ThenByDescending(c => c.Group == Group.Other ? DateTime.MinValue : c.Game.LastPlayed ?? DateTime.MinValue)
        .ThenBy(c => c.Game.Name, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    public static string GroupLabel(Group group) => group switch
    {
        Group.SimilarName => "Similar Names",
        Group.PlayedRecently => "Played Recently",
        _ => "Other Games",
    };

    private static readonly HashSet<string> Skipped = new(StringComparer.Ordinal) { "the", "a", "an" };

    /// <summary>The first word of a name that says something: lower case, letters and digits only, never "the" or "a".</summary>
    internal static string FirstWord(string name)
    {
        foreach (var raw in name.ToLowerInvariant().Split([' ', ':', '-', '.', ',', '\'', '!', '&'], StringSplitOptions.RemoveEmptyEntries))
        {
            var word = new string(raw.Where(char.IsLetterOrDigit).ToArray());
            if (word.Length >= 2 && !Skipped.Contains(word)) return word;
        }
        return string.Empty;
    }

    // --- How each value reads ---

    private static string Id(string? id) => id?.Trim() ?? string.Empty;
    private static string YesNo(bool on) => on ? "Yes" : "No";

    private static string CpuText(GameEntry g) =>
        CpuTopology.MenuLabel(g.CpuAffinity) + (g.CpuAffinity != CpuAffinityMode.Default && g.CpuCoresDelaySeconds > 0 ? $", after {g.CpuCoresDelaySeconds} s" : string.Empty);

    private static string HdrWord(HdrMode mode) => mode switch { HdrMode.On => "on", HdrMode.Off => "off", _ => "as the profile says" };

    private static string HdrText(GameEntry g) => $"HDR {HdrWord(g.Hdr)} · Auto HDR {HdrWord(g.AutoHdr)}";

    /// <summary>The line's text; <paramref name="brief"/> for the list's summary, which leaves out "as Windows has it".</summary>
    private static string DisplayText(GameEntry g, CopyNames names, bool brief = false)
    {
        string monitor = names.Monitor(Id(g.DisplayMonitorId));
        return DisplayModeService.RequestedMode(g) is { } mode ? $"{monitor} · {mode}" : brief ? monitor : $"{monitor}, as Windows has it";
    }

    private static string ScreensText(GameEntry g)
    {
        var parts = new List<string>();
        if (g.MakeMainDisplay) parts.Add("Make main");
        if (g.DimOtherScreens) parts.Add("Dim the others");
        if (g.KeepMouseOnGameScreen) parts.Add("Keep the mouse on it");
        return parts.Count == 0 ? "None" : string.Join(" · ", parts);
    }

    private static string SoundText(GameEntry g, CopyNames names)
    {
        string output = names.Output(Id(g.AudioOutputDeviceId));
        return Id(g.AudioInputDeviceId).Length > 0 ? $"{output} · microphone: {names.Microphone(Id(g.AudioInputDeviceId))}" : output;
    }

    private static string ScriptsText(GameEntry g)
    {
        string files = ScriptFiles(g), arguments = g.ScriptArguments.Trim();
        // The arguments go to the game's scripts, or to the default ones when it has none and doesn't skip them.
        return arguments.Length > 0 && (g.HasScripts || !g.SkipDefaultScripts) ? $"{files} · arguments: {arguments}" : files;
    }

    private static string ScriptFiles(GameEntry g)
    {
        string before = g.PreLaunchScriptPath.Trim(), after = g.PostExitScriptPath.Trim();
        if (before.Length == 0 && after.Length == 0) return g.SkipDefaultScripts ? "None, and skip the default scripts" : "None";
        if (string.Equals(before, after, StringComparison.OrdinalIgnoreCase)) return $"Before and after: {Path.GetFileName(before)}";
        var parts = new List<string>();
        if (before.Length > 0) parts.Add($"Before: {Path.GetFileName(before)}");
        if (after.Length > 0) parts.Add($"After: {Path.GetFileName(after)}");
        return string.Join(" · ", parts);
    }

    /// <summary>With no script of its own, only Skip the default scripts and the arguments (which the default scripts get)
    /// do anything: the wait, timeout and run options left from a script since removed don't count as a difference.</summary>
    private static object ScriptsKey(GameEntry g) => g.HasScripts
        ? string.Join("|", g.PreLaunchScriptPath, g.PostExitScriptPath, g.WaitForPreLaunchScript, g.PreLaunchScriptTimeoutSeconds, g.AbortLaunchOnScriptFailure,
            g.RunScriptsHidden, g.RunScriptsAsAdmin, g.ScriptArguments, g.SkipDefaultScripts)
        : string.Join("|", "none", g.SkipDefaultScripts, g.ScriptArguments.Trim());
}
