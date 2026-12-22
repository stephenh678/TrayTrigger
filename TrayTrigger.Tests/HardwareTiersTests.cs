using System.IO;
using System.Text.Json;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>The processor and graphics comparison on the Your PC card: the table's own cases
/// (Data/HardwareTiers.tests.json) and the hand-labelled reference set of real Steam lines
/// (Data/HardwareTiers.reference.json), both run through the card's real Compare.</summary>
public class HardwareTiersTests
{
    private static JsonElement Load(string file) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", file))).RootElement;

    private static RequirementRow Judge(string kind, string line, PcSummary pc)
    {
        string label = kind == "gpu" ? "Graphics" : "Processor";
        var rows = SystemRequirements.Parse($"• {label}: {line}").Rows;
        return SystemRequirements.Compare(rows, pc, new("C:", false))[0];
    }

    private static string Verdict(RequirementRow row) => row.Mark switch
    {
        RequirementMark.Fine => "pass",
        RequirementMark.Short => "warn_vram",
        _ => "dash",
    };

    [Fact]
    public void TheTablesOwnCases_AllGiveTheExpectedMark()
    {
        var failures = new List<string>();
        foreach (var c in Load("HardwareTiers.tests.json").GetProperty("cases").EnumerateArray())
        {
            string kind = c.GetProperty("kind").GetString()!, yours = c.GetProperty("yours").GetString()!;
            string line = c.GetProperty("required").GetString()!;
            if (c.TryGetProperty("requiredVramGb", out var need) && need.ValueKind == JsonValueKind.Number) line += $" {need.GetDouble()}GB";
            var pc = kind == "gpu"
                ? new PcSummary { Gpu = yours, GpuMemoryGb = c.TryGetProperty("yoursVramGb", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0 }
                : new PcSummary { Cpu = yours, CpuCores = c.TryGetProperty("yoursCores", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0 };
            string got = Verdict(Judge(kind, line, pc)), want = c.GetProperty("expected").GetString()!;
            if (got != want) failures.Add($"{kind} {yours} vs {line}: {got}, expected {want}");
        }
        Assert.Empty(failures);
    }

    [Fact]
    public void ReferenceSet_NoWrongTickOrAmber_AndMostDeservedTicksGiven()
    {
        var reference = Load("HardwareTiers.reference.json");
        var pcs = reference.GetProperty("pcs").EnumerateArray().ToList();
        var wrong = new List<string>();
        var given = new Dictionary<string, (int Ticks, int Deserved)> { ["gpu"] = (0, 0), ["cpu"] = (0, 0) };
        int i = 0;
        foreach (var l in reference.GetProperty("lines").EnumerateArray())
        {
            i++;
            string kind = l.GetProperty("kind").GetString()!, line = l.GetProperty("line").GetString()!;
            foreach (var p in pcs)
            {
                var pc = new PcSummary
                {
                    Gpu = p.GetProperty("gpu").GetString()!, GpuMemoryGb = p.GetProperty("vramGb").GetDouble(),
                    Cpu = p.GetProperty("cpu").GetString()!, CpuCores = p.GetProperty("cores").GetInt32(),
                };
                string want = l.GetProperty("expected").GetProperty(p.GetProperty("id").GetString()!).GetString()!;
                var row = Judge(kind, line, pc);
                var (ticks, deserved) = given[kind];
                if (want == "M") deserved++;
                if (row.Mark == RequirementMark.Fine)
                {
                    if (want == "M") ticks++;
                    // A line naming yours exactly ("i7-9700K / Ryzen 5 3600" for a 3600) ticks by rule: the game names it.
                    else if (!HardwareTiers.Find(kind, line).Found.Contains(HardwareTiers.Yours(kind, kind == "gpu" ? pc.Gpu : pc.Cpu, pc.GpuMemoryGb)!))
                        wrong.Add($"#{i} {p.GetProperty("id")}: wrong tick on {line}");
                }
                if ((row.Mark == RequirementMark.Short) != (want == "V")) wrong.Add($"#{i} {p.GetProperty("id")}: amber {row.Mark == RequirementMark.Short}, expected {want == "V"} on {line}");
                given[kind] = (ticks, deserved);
            }
        }
        Assert.Empty(wrong);
        // Measured 2026-12-21: graphics 79%, processors 85%. A change that gives fewer ticks should be a choice.
        Assert.True(given["gpu"].Ticks >= 0.78 * given["gpu"].Deserved, $"graphics ticks {given["gpu"]}");
        Assert.True(given["cpu"].Ticks >= 0.84 * given["cpu"].Deserved, $"processor ticks {given["cpu"]}");
    }

    [Theory]
    [InlineData("AMD Ryzen 5 3600 6-Core Processor", "Ryzen 5 3600")]
    [InlineData("Intel(R) Core(TM) i5-9400F CPU @ 2.90GHz", "Core i5-9400F")]
    [InlineData("12th Gen Intel(R) Core(TM) i5-12400F", "Core i5-12400F")]
    [InlineData("AMD Ryzen 7 5800X3D 8-Core Processor", "Ryzen 7 5800X3D")]
    public void YourProcessor_IsFoundFromWhatWindowsCallsIt(string windowsName, string part) =>
        Assert.Equal(part, HardwareTiers.Yours("cpu", windowsName)?.Name);

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3060", 12, "GeForce RTX 3060 12GB")]
    [InlineData("NVIDIA GeForce RTX 3060", 8, "GeForce RTX 3060 8GB")]
    [InlineData("NVIDIA GeForce GTX 1060 3GB", 3, "GeForce GTX 1060 3GB")]
    [InlineData("AMD Radeon RX 6600", 8, "Radeon RX 6600")]
    public void YourGraphicsCard_PicksItsVersionByVideoMemory(string windowsName, double vram, string part) =>
        Assert.Equal(part, HardwareTiers.Yours("gpu", windowsName, vram)?.Name);

    [Theory]
    [InlineData("Ryzen5 1600", " ryzen 5 1600 ")]
    [InlineData("AMD Ryzen™ 1300X", " amd ryzen 3 1300x ")]
    [InlineData("Radeon 6700 XT", " radeon rx 6700 xt ")]
    [InlineData("Radeon 7970", " radeon hd 7970 ")]
    [InlineData("Radeon 6800", " radeon 6800 ")]
    [InlineData("GTX 2070", " rtx 2070 ")]
    [InlineData("GTX1060 3GB", " gtx 1060 3gb ")]
    [InlineData("NVIDIA® GeForce® GTX 760", " nvidia geforce gtx 760 ")]
    public void Normalize_ReadsTheShorthandGamesUse(string text, string expected) =>
        Assert.Equal(expected, HardwareTiers.Normalize(text));

    [Fact]
    public void ALaptop_GetsADashWithItsReason_ForBothChips()
    {
        var pc = new PcSummary { Cpu = "Intel Core i9-14900K", CpuCores = 24, Gpu = "NVIDIA GeForce RTX 4090", GpuMemoryGb = 24, IsLaptop = true };
        Assert.Equal(HardwareTiers.LaptopNote, Judge("cpu", "Intel Core i5-2500K", pc).Note);
        Assert.Equal(HardwareTiers.LaptopNote, Judge("gpu", "GTX 970", pc).Note);
        Assert.Equal(HardwareTiers.LaptopNote, Judge("gpu", "GTX 970", pc with { IsLaptop = false, Gpu = "NVIDIA GeForce RTX 4060 Laptop GPU" }).Note);
    }

    [Fact]
    public void ACloseCall_AndAnUnknownModel_EachSayWhy()
    {
        var pc = new PcSummary { Cpu = "AMD Ryzen 5 3600", CpuCores = 6, Gpu = "NVIDIA GeForce RTX 3060", GpuMemoryGb = 12 };
        Assert.Equal(HardwareTiers.CloseNote, Judge("cpu", "Intel Core i5-8400", pc).Note);
        Assert.Equal(HardwareTiers.UnknownNote, Judge("gpu", "Radeon HD 4800 series", pc).Note);
        Assert.Equal("The game asks for 8 cores", Judge("cpu", "Intel Core i3-6100, 8 cores", pc).Note);
        Assert.Equal(HardwareTiers.YourGpuUnknownNote, Judge("gpu", "GTX 970", pc with { Gpu = "Some Future Card 9000" }).Note);
    }

    [Theory]
    [InlineData("Intel E6750 Core 2 Duo 2.66 GHz", null)] // a model number running into "Core"
    [InlineData("Intel i5 Core 3.0 GHz", null)]
    [InlineData("Intel Core i3-6100, 8 cores", 8)]
    [InlineData("AMD Ryzen 5 3600 6-Core Processor", 6)]
    [InlineData("Quad Core CPU", 4)]
    public void CoresAsked_IsACount_NotAModelNumber(string line, int? expected) =>
        Assert.Equal(expected, HardwareTiers.CoresAsked(line));

    [Fact]
    public void EveryGraphicsAndProcessorPartIsReachableByItsOwnName()
    {
        // A part whose name doesn't find itself (an alias swallowed by a longer one) could never be compared.
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRepo(), "Services", "Data", "HardwareTiers.json")));
        var missing = new List<string>();
        foreach (var kind in new[] { "gpu", "cpu" })
            foreach (var e in doc.RootElement.GetProperty(kind).EnumerateArray())
            {
                string name = e.GetProperty("name").GetString()!;
                var (found, _) = HardwareTiers.Find(kind, name);
                if (!found.Any(p => p.Name == name)) missing.Add(name);
            }
        Assert.Empty(missing);
    }

    private static string FindRepo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root");
    }
}
