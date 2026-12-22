using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>What a requirement line is about, from its Steam label.</summary>
public enum RequirementKind { Other, Os, Processor, Memory, Graphics, DirectX, Storage, Sound, Network }

/// <summary>How a requirement row reads on the Your PC card: the same marks as PC Checks' lines.</summary>
public enum RequirementMark
{
    /// <summary>No mark: a row TrayTrigger has nothing to say about (sound card, network), or one it couldn't read.</summary>
    None,
    /// <summary>A green tick: the PC has at least the number the line states.</summary>
    Fine,
    /// <summary>The amber alert: the PC is sure to fall short.</summary>
    Short,
    /// <summary>A grey dash: a processor or graphics card too close to call, or one TrayTrigger can't place.</summary>
    NotCompared,
}

/// <summary>One row of Game Details' Your PC card: Steam's label and text, this PC's part, and its mark: a tick
/// where the PC has the number the line states, a warning where it is sure to fall short.</summary>
public sealed record RequirementRow(string Label, RequirementKind Kind, string Value)
{
    public string Yours { get; init; } = "";
    public string Warning { get; init; } = "";
    public RequirementMark Mark { get; init; }
    /// <summary>Why a row has a dash ("Too close to call"), in grey under it.</summary>
    public string Note { get; init; } = "";
    public bool HasYours => Yours.Length > 0;
    public bool HasWarning => Warning.Length > 0;
    public bool HasNote => Note.Length > 0;
    public string MarkGlyph => Mark switch { RequirementMark.Fine => "\u2713", RequirementMark.Short => "\u26A0", RequirementMark.NotCompared => "\u2014", _ => "" };
    public bool IsFine => Mark == RequirementMark.Fine;
    public bool IsShort => Mark == RequirementMark.Short;
}

/// <summary>A requirements list split into labelled rows and the lines with no label (and Additional Notes).</summary>
public sealed record ParsedRequirements(IReadOnlyList<RequirementRow> Rows, IReadOnlyList<string> Notes)
{
    /// <summary>False when no line had a label the card knows: the card then shows Steam's text as it is.</summary>
    public bool HasRows => Rows.Any(r => r.Kind != RequirementKind.Other);
}

/// <summary>
/// Game Details' Your PC card: Steam's requirements as rows, this PC's part under each, and a mark. Only
/// the numbers a line states are judged: memory, graphics memory, DirectX level, Windows, and the game's
/// drive (or free space for a game not installed). Those get a tick when the PC has them and a warning
/// when it is sure to fall short. The processor and graphics card are compared by tier (HardwareTiers):
/// a tick when yours is clearly ahead, a dash with its reason otherwise; a graphics card short of the video
/// memory the line states gets the warning. A line without a clear number gets no mark.
/// </summary>
public static partial class SystemRequirements
{
    [GeneratedRegex(@"^(?<label>[A-Za-z][A-Za-z .&/-]{0,28}?)\s*\*?\s*:\s*(?<value>.+)$")]
    private static partial Regex LabelledLine();

    [GeneratedRegex(@"(?<n>\d+(?:\.\d+)?)\s*(?<unit>TB|GB|MB)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SizeAmount();

    [GeneratedRegex(@"\b(?<n>9|1[0-2])(?:\.\d+)?[a-z]?\b", RegexOptions.IgnoreCase)]
    private static partial Regex DirectXNumber();

    [GeneratedRegex(@"\bWin(?:dows)?(?:\s|®|™|\((?:R|TM)\))*11\b", RegexOptions.IgnoreCase)]
    private static partial Regex Windows11();

    [GeneratedRegex(@"\bWin(?:dows)?(?:\s|®|™|\((?:R|TM)\))*(?:10|8(?:\.1)?|7|XP|Vista)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OlderWindows();

    /// <summary>"Minimum:", "Recommended Requirements:", and "Minimum: Requires a 64-bit..." with the list's first line after it.</summary>
    [GeneratedRegex(@"^(?:Minimum|Recommended)(?:\s+(?:System\s+)?Requirements?)?\s*(?::\s*(?<rest>.*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex ListHeading();

    /// <summary>A part's label in the middle of a line, as in Steam text with no breaks between the parts
    /// ("OS: Windows 10 Processor: i5 Memory: 8 GB RAM"): each starts a line of its own.</summary>
    [GeneratedRegex(@"(?<=\S)\s+(?=(?:OS|Processor|Memory|Graphics|Video Card|DirectX|Storage|Hard Drive|Hard Disk Space|Sound Card|Network|VR Support|Additional Notes)\s*\*?\s*:)")]
    private static partial Regex MidLineLabel();

    /// <summary>Steam's cleaned text ("• OS: Windows 10\n• Memory: 8 GB RAM\n...") as rows and notes.</summary>
    public static ParsedRequirements Parse(string? text)
    {
        var rows = new List<RequirementRow>();
        var notes = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return new(rows, notes);

        foreach (string raw in MidLineLabel().Replace(text, "\n").Split('\n'))
        {
            string line = raw.Trim().TrimStart('•', '-', '·').Trim();
            if (ListHeading().Match(line) is { Success: true } heading)
                line = heading.Groups["rest"].Value.Trim().TrimStart('•', '-', '·').Trim();
            if (line.Length == 0) continue;

            var match = LabelledLine().Match(line);
            if (!match.Success)
            {
                notes.Add(line);
                continue;
            }
            string label = match.Groups["label"].Value.Trim().TrimEnd('*').Trim();
            string value = match.Groups["value"].Value.Trim();
            var (kind, display, isNote) = Classify(label);
            if (isNote) notes.Add(value);
            else rows.Add(new RequirementRow(display, kind, value));
        }
        return new(rows, notes);
    }

    private static (RequirementKind Kind, string Display, bool IsNote) Classify(string label) => label.ToLowerInvariant() switch
    {
        "os" or "operating system" or "os version" => (RequirementKind.Os, "OS", false),
        "processor" or "cpu" => (RequirementKind.Processor, "Processor", false),
        "memory" or "ram" or "system memory" => (RequirementKind.Memory, "Memory", false),
        "graphics" or "graphics card" or "video card" or "video" or "gpu" => (RequirementKind.Graphics, "Graphics", false),
        "directx" or "direct x" => (RequirementKind.DirectX, "DirectX", false),
        "storage" or "hard drive" or "hard disk" or "hard disk space" or "disk space" or "hdd" => (RequirementKind.Storage, "Storage", false),
        "sound card" or "sound" or "audio" => (RequirementKind.Sound, "Sound card", false),
        "network" or "internet" => (RequirementKind.Network, "Network", false),
        "additional notes" or "notes" or "additional" or "other" => (RequirementKind.Other, label, true),
        _ => (RequirementKind.Other, SentenceCase(label), false),
    };

    /// <summary>"Sound Card" reads "Sound card"; a word in capitals ("VR Support") keeps them.</summary>
    private static string SentenceCase(string label)
    {
        string[] words = label.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 1; i < words.Length; i++)
            if (words[i].Skip(1).All(char.IsLower)) words[i] = words[i].ToLowerInvariant();
        return string.Join(' ', words);
    }

    /// <summary>The game's install, as far as the storage row needs it.</summary>
    /// <param name="InstalledOn">The drive the game's folder is on ("C:"), or null when TrayTrigger can't see one.</param>
    /// <param name="NotInstalled">The game's launcher says it isn't installed (the Library's NOT INSTALLED): only then
    /// does free space matter. A game added from a Steam shortcut has no folder TrayTrigger can see, yet is installed.</param>
    /// <param name="Drive">What the drive checks found on that drive, once PC Checks have run.</param>
    public readonly record struct InstallState(string? InstalledOn, bool NotInstalled, GameDriveState? Drive = null);


    /// <summary>Adds this PC's part and its mark to each row. Rows stay as they are without a PC summary.</summary>
    public static IReadOnlyList<RequirementRow> Compare(IReadOnlyList<RequirementRow> rows, PcSummary? pc, InstallState install)
    {
        if (pc == null) return rows;
        return rows.Select(row => row.Kind switch
        {
            RequirementKind.Os => OsRow(row, pc),
            RequirementKind.Processor => Tiered(row with { Yours = Join(pc.Cpu, pc.CpuCores > 0 ? $"{pc.CpuCores} cores" : "") },
                HardwareTiers.JudgeCpu(row.Value, pc.Cpu, pc.CpuCores, pc.IsLaptop)),
            // The installed amount, else what Windows can use (shown, never judged: it reads short of what is fitted).
            RequirementKind.Memory => Judged(row with
            {
                Yours = pc.InstalledRamGb > 0 ? FormatGb(pc.InstalledRamGb) : pc.UsableRamGb > 0 ? FormatGb(pc.UsableRamGb) : "",
            }, SmallestGb(row.Value), pc.InstalledRamGb, need => $"Below: needs {FormatGb(need)}"),
            RequirementKind.Graphics => GraphicsRow(row, pc),
            RequirementKind.DirectX => RequiredDirectX(row.Value) is int want && pc.DirectXMajor is int have
                ? row with
                {
                    Yours = pc.DirectXLabel,
                    Mark = have < want ? RequirementMark.Short : RequirementMark.Fine,
                    Warning = have < want ? $"Below: your graphics card supports DirectX {have}" : "",
                }
                : row with { Yours = pc.DirectXLabel },
            RequirementKind.Storage => StorageRow(row, pc, install),
            // A playback device is all a "sound card" line can ask of a PC today; none found leaves the row unmarked.
            RequirementKind.Sound => pc.SoundDevice.Length > 0 ? row with { Yours = pc.SoundDevice, Mark = RequirementMark.Fine } : row,
            // Windows' own answer to "is this PC on the internet" (what the taskbar's network icon shows); nothing is sent.
            RequirementKind.Network => pc.InternetConnected switch
            {
                true => row with { Yours = "Connected to the internet", Mark = RequirementMark.Fine },
                false => row with { Yours = "Not connected", Mark = RequirementMark.Short, Warning = "Not connected to the internet" },
                null => row,
            },
            _ => row,
        }).ToList();
    }

    /// <summary>A tick when the PC has at least the amount, the warning when it has less; no mark when either number is unknown.</summary>
    private static RequirementRow Judged(RequirementRow row, double? need, double have, Func<double, string> warning) =>
        need is not double n || have <= 0 ? row
        : Short(n, have) is { } shortBy ? row with { Mark = RequirementMark.Short, Warning = warning(shortBy) }
        : row with { Mark = RequirementMark.Fine };

    /// <summary>The warning when the card's video memory is short of what the line states; otherwise the tier comparison.</summary>
    private static RequirementRow GraphicsRow(RequirementRow row, PcSummary pc)
    {
        row = row with { Yours = Join(pc.Gpu, pc.GpuMemoryGb > 0 ? FormatGb(pc.GpuMemoryGb) : "") };
        // Built-in graphics has no memory of its own (0, not unknown), so any amount the line asks for is short.
        double? need = pc.GpuMemoryGb <= 0 && HardwareTiers.IsBuiltIn(pc.Gpu) ? SmallestGb(row.Value) : Short(SmallestGb(row.Value), pc.GpuMemoryGb);
        return need is double n
            ? row with { Mark = RequirementMark.Short, Warning = $"Below: needs {FormatGb(n)} of graphics memory" }
            : Tiered(row, HardwareTiers.JudgeGpu(row.Value, pc.Gpu, pc.GpuMemoryGb, pc.IsLaptop));
    }

    /// <summary>A tick, or a dash with the reason in grey under it. A part Windows didn't name gets no mark.</summary>
    private static RequirementRow Tiered(RequirementRow row, TierVerdict verdict) =>
        row.Yours.Length == 0 ? row
        : verdict.Tick ? row with { Mark = RequirementMark.Fine }
        : row with { Mark = RequirementMark.NotCompared, Note = verdict.Note };

    private static RequirementRow StorageRow(RequirementRow row, PcSummary pc, InstallState install)
    {
        if (!install.NotInstalled)
        {
            // Installed: the drive checks on the game's drive, once PC Checks have run; until then only where it is.
            if (install.Drive is { } drive)
                return drive.HasProblem
                    ? row with { Yours = drive.Facts, Mark = RequirementMark.Short, Warning = string.Join(". ", drive.Problems) }
                    : row with { Yours = drive.Facts, Mark = RequirementMark.Fine };
            return install.InstalledOn != null ? row with { Yours = $"Installed on {install.InstalledOn}" } : row;
        }
        if (pc.Drives.Count == 0) return row;
        var roomiest = pc.Drives.MaxBy(d => d.FreeGb);
        // Free space is a real figure even at 0 (a full drive), unlike memory, where 0 means unknown.
        row = row with { Yours = $"{FormatGb(roomiest.FreeGb)} free on {roomiest.Letter}" };
        if (SmallestGb(row.Value) is not double need) return row;
        return roomiest.FreeGb + 0.25 < need
            ? row with { Mark = RequirementMark.Short, Warning = $"Not enough free space: needs {FormatGb(need)}" }
            : row with { Mark = RequirementMark.Fine };
    }

    /// <summary>The warning only for "Windows 11" with nothing older beside it, on a PC running Windows 10; a tick
    /// when the line names a Windows this PC's is at least.</summary>
    private static RequirementRow OsRow(RequirementRow row, PcSummary pc)
    {
        row = row with { Yours = pc.Os };
        if (pc.WindowsMajor == 10 && Windows11().IsMatch(row.Value) && !OlderWindows().IsMatch(row.Value))
            return row with { Mark = RequirementMark.Short, Warning = "Below: needs Windows 11" };
        bool named = Windows11().IsMatch(row.Value) || OlderWindows().IsMatch(row.Value);
        return named && pc.WindowsMajor >= 10 ? row with { Mark = RequirementMark.Fine } : row;
    }

    /// <summary>The smallest size the line states, in GB: "6 GB" in "GTX 1060 6GB or RX 580 8GB", so a
    /// line naming several only warns below the least it asks for.</summary>
    internal static double? SmallestGb(string value)
    {
        double? smallest = null;
        foreach (Match m in SizeAmount().Matches(value))
        {
            double n = double.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            double gb = m.Groups["unit"].Value.ToUpperInvariant() switch { "TB" => n * 1024, "MB" => n / 1024, _ => n };
            if (gb > 0 && (smallest == null || gb < smallest)) smallest = gb;
        }
        return smallest;
    }

    /// <summary>The DirectX version a line asks for ("Version 11", "DirectX 9.0c"), or null.</summary>
    internal static int? RequiredDirectX(string value) =>
        DirectXNumber().Match(value) is { Success: true } m ? int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>The amount needed when this PC has less, with a little slack for rounding (a "32 GB" PC can read 31.9).</summary>
    private static double? Short(double? need, double have) => need is double n && have > 0 && have + 0.25 < n ? n : null;

    internal static string FormatGb(double gb) =>
        gb >= 1024 ? $"{(gb / 1024).ToString("0.#", CultureInfo.CurrentCulture)} TB"
        : gb >= 10 || gb == Math.Floor(gb) ? $"{Math.Round(gb):0} GB"
        : $"{gb.ToString("0.#", CultureInfo.CurrentCulture)} GB";

    private static string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : $"{a}, {b}";
}
