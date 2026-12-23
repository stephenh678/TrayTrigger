using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TrayTrigger.Models;

/// <summary>
/// What each card on System > Hardware Specs says, as labelled rows. A row Windows gave nothing for is left out, never
/// shown empty or guessed. Copy Specs is the same rows as text.
/// </summary>
public static class HardwareSpecRows
{
    private static void Add(List<SpecRow> rows, string label, string? value, string check = "")
    {
        if (!string.IsNullOrWhiteSpace(value)) rows.Add(new SpecRow(label, value.Trim(), check));
    }

    public static IReadOnlyList<SpecRow> Processor(CpuHardwareInfo cpu, string coreLayout)
    {
        var rows = new List<SpecRow>();
        Add(rows, "Model", cpu.ModelName);
        if (cpu.PhysicalCores > 0)
            Add(rows, "Cores", $"{EnglishCount(cpu.PhysicalCores, "core")}, {EnglishCount(cpu.LogicalProcessors, "thread")}");
        // "Hybrid: 8 performance cores and 8 efficiency cores." under a label that already says what it is.
        const string hybrid = "Hybrid: ";
        Add(rows, "Core types", coreLayout.StartsWith(hybrid, StringComparison.Ordinal) ? coreLayout[hybrid.Length..].TrimEnd('.') : coreLayout);
        if (cpu.BaseSpeedGhz > 0) Add(rows, "Base speed", $"{cpu.BaseSpeedGhz:0.0} GHz");
        return rows;
    }

    public static IReadOnlyList<SpecRow> Motherboard(OsEnvironmentInfo os)
    {
        var rows = new List<SpecRow>();
        Add(rows, "PC model", os.PcModel);
        Add(rows, "Model", os.MotherboardName);
        Add(rows, "BIOS", os.BiosDisplay);
        if (os.SecureBootOn is bool secureBoot) Add(rows, "Secure Boot", secureBoot ? "On" : "Off");
        if (os.Tpm2Present is bool tpm) Add(rows, "TPM", tpm ? "2.0" : "No TPM 2.0 found");
        return rows;
    }

    public static IReadOnlyList<SpecRow> Memory(RamHardwareInfo ram)
    {
        var rows = new List<SpecRow>();
        double installed = ram.InstalledGigabytes > 0 ? ram.InstalledGigabytes : ram.TotalGigabytes;
        if (installed > 0) Add(rows, "Installed", $"{installed:0.#} GB {ram.MemoryType}");
        Add(rows, "Sticks", ram.SticksDisplay);
        if (ram.SpeedMhz > 0)
        {
            Add(rows, "Speed", ram.IsBelowRatedSpeed ? $"{ram.SpeedMhz} MHz (rated {ram.RatedSpeedMhz} MHz)" : $"{ram.SpeedMhz} MHz",
                ram.IsAtRatedSpeed ? "its rated speed" : "");
        }
        Add(rows, "Part number", string.Join(", ", ram.PartNumbers));
        return rows;
    }

    public static IReadOnlyList<SpecRow> Display(DisplayHardwareInfo display)
    {
        var rows = new List<SpecRow>();
        bool named = !string.IsNullOrWhiteSpace(display.MonitorName);
        Add(rows, "Model", named && display.IsPrimary ? $"{display.Title} (primary)" : display.Title);
        if (display.Width > 0) Add(rows, "Resolution", $"{display.Width} × {display.Height}");
        // 0 and 1 mean "the default rate" (remote and virtual displays): nothing to show.
        if (display.RefreshRateHz > 1)
        {
            Add(rows, "Refresh rate", display.IsBelowMaxRefresh ? $"{display.RefreshRateHz} Hz (max {display.MaxRefreshRateHz} Hz)" : $"{display.RefreshRateHz} Hz",
                display.IsAtFastestRefresh ? "its fastest at this resolution" : "");
        }
        if (display.HdrSupported) Add(rows, "HDR", display.HdrEnabled ? "On" : "Off");
        return rows;
    }

    public static IReadOnlyList<SpecRow> WindowsAndPower(OsEnvironmentInfo os, PowerBatteryInfo power)
    {
        var rows = new List<SpecRow>();
        Add(rows, "Windows", os.FullOsTitle);
        Add(rows, "DirectX", os.DirectXLabel);
        Add(rows, "Power plan", os.ActivePowerPlan);
        Add(rows, "Running for", os.UptimeDisplay);
        // Only a PC with a battery: on a desktop, "AC power" says nothing.
        if (power.HasBattery) Add(rows, "Battery", power.StatusText);
        return rows;
    }

    public static IReadOnlyList<SpecRow> Network(NetworkTelemetryInfo network)
    {
        var rows = new List<SpecRow>();
        Add(rows, "Connection", network.ConnectionType);
        Add(rows, "Adapter", network.AdapterName);
        Add(rows, "Link speed", LinkSpeed(network.LinkBitsPerSecond));
        return rows;
    }

    /// <summary>"1 Gbps", "2.5 Gbps", "866 Mbps"; empty when Windows gives none.</summary>
    internal static string LinkSpeed(long bitsPerSecond) => bitsPerSecond switch
    {
        <= 0 => "",
        >= 1_000_000_000 => string.Create(CultureInfo.CurrentCulture, $"{bitsPerSecond / 1e9:0.#} Gbps"),
        _ => string.Create(CultureInfo.CurrentCulture, $"{bitsPerSecond / 1e6:0} Mbps"),
    };

    /// <summary>Copy Specs: every card's rows as plain text. No serial numbers, PC name or drive names, which are personal.</summary>
    public static string ToText(IEnumerable<(string Title, IReadOnlyList<SpecRow> Rows)> cards, IEnumerable<DriveStorageInfo> drives)
    {
        var text = new StringBuilder();
        foreach (var (title, rows) in cards)
        {
            if (rows.Count == 0) continue;
            text.AppendLine(title);
            foreach (var row in rows) text.Append("  ").AppendLine(row.ToString());
            text.AppendLine();
        }
        var lines = drives.Select(d => "  " + d.DriveLetter + " "
            + string.Join(", ", new[] { d.ModelName, d.MediaTypeDisplay, $"{d.FreeGigabytes:0.#} GB free of {d.TotalGigabytes:0.#} GB" }.Where(p => p.Length > 0))).ToList();
        if (lines.Count > 0)
        {
            text.AppendLine("Storage");
            foreach (string line in lines) text.AppendLine(line);
        }
        return text.ToString().TrimEnd();
    }

    private static string EnglishCount(int count, string word) => count == 1 ? $"1 {word}" : $"{count} {word}s";

    // ---- What firmware leaves in a name it never filled in ----------------------------------------

    private static readonly string[] Placeholders =
    [
        "System Product Name", "System Version", "System Name", "System manufacturer", "To Be Filled By O.E.M.", "To be filled by OEM", "Default string",
        "Not Applicable", "Not Available", "Not Specified", "Unknown", "Undefined", "None", "N/A", "INVALID", "O.E.M.", "OEM", "SKU", "Type1ProductConfigId", "Base Board Product Name",
    ];

    /// <summary>The name, or empty when it is only what a maker leaves when it fills nothing in ("System Product Name").</summary>
    internal static string RealName(string? name)
    {
        string text = Regex.Replace(name ?? "", @"\s+", " ").Trim();
        return text.Length < 2 || Placeholders.Contains(text, StringComparer.OrdinalIgnoreCase) || !text.Any(char.IsLetterOrDigit) || text.Distinct().Count() == 1 ? "" : text;
    }

    /// <summary>
    /// A laptop's or prebuilt's own name, "Lenovo Legion 5 15ARH05". Empty for a PC someone built: its firmware gives a
    /// placeholder, or the board's name or code again. Lenovo keeps the name people know in the version, and a code
    /// ("82B5") as the product.
    /// </summary>
    internal static string PcModelOf(string? maker, string? product, string? version, string? boardModel)
    {
        string make = RealName(maker);
        string model = make.StartsWith("Lenovo", StringComparison.OrdinalIgnoreCase) && RealName(version) is { Length: > 0 } known ? known : RealName(product);
        if (model.Length == 0) return "";
        string board = RealName(boardModel);
        if (board.Contains(model, StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(model, @"^MS-\w{4}$", RegexOptions.IgnoreCase)) return "";
        return make.Length == 0 || model.StartsWith(make, StringComparison.OrdinalIgnoreCase) ? model : $"{make} {model}";
    }

    /// <summary>"Corsair CMK32GX5M2B5600C36". Some memory gives its maker as a code ("04CB"), which is left out.</summary>
    internal static string MemoryPartOf(string? maker, string? part)
    {
        string number = RealName(part);
        string make = RealName(maker);
        if (number.Length == 0) return "";
        return make.Length == 0 || Regex.IsMatch(make, @"^(0x)?[0-9A-F]{4,}$", RegexOptions.IgnoreCase) || number.StartsWith(make, StringComparison.OrdinalIgnoreCase) ? number : $"{make} {number}";
    }

    /// <summary>The DDR generation from SMBIOS' memory type; empty for one it doesn't name.</summary>
    internal static string MemoryTypeOf(int smbiosType) => smbiosType switch
    {
        24 => "DDR3", 26 => "DDR4", 29 => "LPDDR3", 30 => "LPDDR4", 34 => "DDR5", 35 => "LPDDR5", _ => ""
    };
}
