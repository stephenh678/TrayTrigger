using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrayTrigger.Services;

/// <summary>A part in the tier table (Services/Data/HardwareTiers.json).</summary>
public sealed record TierPart(string Name, string Kind, int Low, int High, IReadOnlyList<double> VramGb, IReadOnlyList<string> NotFasterThan);

/// <summary>What the comparison found for one processor or graphics line.</summary>
public readonly record struct TierVerdict(bool Tick, string Note);

/// <summary>
/// The processor and graphics comparison on Game Details' Your PC card. A bundled table puts each common desktop
/// part in a broad tier (docs/hardware-tiers-spec.md, where every rule here is written down and measured). A tick
/// needs yours a clear tier above everything the line asks for, yours named in it, or a newer generation of the
/// same line. Anything closer, or a line naming a model the table doesn't know, gets a dash with its reason.
/// Nothing is fetched.
/// </summary>
public static partial class HardwareTiers
{
    public const string CloseNote = "Too close to call";
    public const string UnknownNote = "The game doesn't name a model TrayTrigger knows";
    public const string LaptopNote = "Laptop parts aren't compared";
    public const string YourCpuUnknownNote = "Your processor isn't in TrayTrigger's list";
    public const string YourGpuUnknownNote = "Your graphics card isn't in TrayTrigger's list";

    private sealed record Table(List<(string Alias, TierPart Part)> Gpu, List<(string Alias, TierPart Part)> Cpu,
        Dictionary<string, TierPart> ByName, List<(string Family, int Tier)> Families);

    private static readonly Lazy<Table> Data = new(Load);

    private static Table T => Data.Value;

    private static Table Load()
    {
        using var stream = typeof(HardwareTiers).Assembly.GetManifestResourceStream("HardwareTiers.json")
            ?? throw new InvalidOperationException("HardwareTiers.json is not embedded");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    private static Table Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var byName = new Dictionary<string, TierPart>(StringComparer.Ordinal);
        List<(string, TierPart)> Read(string kind)
        {
            var list = new List<(string, TierPart)>();
            foreach (var e in doc.RootElement.GetProperty(kind).EnumerateArray())
            {
                int tier = e.GetProperty("tier").GetInt32();
                int low = tier, high = tier;
                if (e.TryGetProperty("tierRange", out var r)) { low = r[0].GetInt32(); high = r[1].GetInt32(); }
                var part = new TierPart(e.GetProperty("name").GetString()!, kind, low, high,
                    e.TryGetProperty("vramGb", out var v) ? v.EnumerateArray().Select(x => x.GetDouble()).ToList() : [],
                    e.TryGetProperty("notFasterThan", out var n) ? n.EnumerateArray().Select(x => x.GetString()!).ToList() : []);
                byName[part.Name] = part;
                foreach (var a in e.GetProperty("aliases").EnumerateArray().Select(x => x.GetString()!).Append(part.Name))
                    list.Add((Normalize(a).Trim(), part));
            }
            return list.DistinctBy(x => x.Item1).OrderByDescending(x => x.Item1.Length).ToList();
        }
        var families = doc.RootElement.TryGetProperty("familyFloors", out var f)
            ? f.EnumerateObject().Select(p => (Normalize(p.Name).Trim(), p.Value.GetInt32())).ToList() : [];
        return new Table(Read("gpu"), Read("cpu"), byName, families);
    }

    // ---- Reading the names (docs/hardware-tiers-spec.md "Reading the names") ----

    /// <summary>A line or part name in one form: lower case, symbols gone, prefixes spaced, shorthand expanded.
    /// Padded with a space each side so whole-word matching needs no special case at the ends.</summary>
    internal static string Normalize(string text)
    {
        string s = Symbols().Replace(text.ToLowerInvariant(), " ");
        s = Spaces().Replace(s, " ");
        s = PhenomLl().Replace(s, "phenom ii");
        s = PrefixDigits().Replace(s, "$1 $2");
        s = JoinedSuffix().Replace(s, "$1 $2");
        s = GeForceNoGtx().Replace(s, "geforce gtx $1");
        s = GtxOnRtxNumber().Replace(s, "rtx $1");
        s = RShorthand().Replace(s, "ryzen $1 $2");
        s = RyzenJoined().Replace(s, "ryzen $1");
        s = RyzenJoinedModel().Replace(s, "ryzen $1 $2");
        s = RyzenNoClass().Replace(s, m =>
        {
            char c = m.Groups[2].Value[0] switch { '1' or '2' or '3' => '3', '4' or '5' or '6' => '5', '7' or '8' => '7', _ => '9' };
            return $"ryzen {c} {m.Groups[1].Value}{m.Groups[2].Value}{m.Groups[3].Value}";
        });
        s = RadeonNoRx().Replace(s, "radeon rx $1 $2");
        s = RadeonNoHd().Replace(s, m => m.Groups[1].Value.EndsWith("00", StringComparison.Ordinal) ? m.Value : $"radeon hd {m.Groups[1].Value}");
        s = RadeonNoR9().Replace(s, "radeon r9 $1");
        s = Spaces().Replace(Punctuation().Replace(s, " "), " ").Trim();
        return $" {s} ";
    }

    /// <summary>The parts a line names (whole words, longest first, never overlapping), and whether it also names
    /// a model the table doesn't know.</summary>
    internal static (List<TierPart> Found, bool Unknown) Find(string kind, string text)
    {
        string s = Normalize(text);
        var taken = new bool[s.Length];
        var found = new List<TierPart>();
        foreach (var (alias, part) in kind == "gpu" ? T.Gpu : T.Cpu)
        {
            int at = 0;
            while ((at = s.IndexOf(alias, at, StringComparison.Ordinal)) >= 0)
            {
                int end = at + alias.Length;
                bool whole = (at == 0 || !char.IsAsciiLetterOrDigit(s[at - 1])) && (end >= s.Length || !char.IsAsciiLetterOrDigit(s[end]));
                if (whole && !taken.AsSpan(at, alias.Length).Contains(true))
                {
                    taken.AsSpan(at, alias.Length).Fill(true);
                    if (!found.Contains(part)) found.Add(part);
                    at = end;
                }
                else at++;
            }
        }
        var rest = new string(s.Select((c, i) => taken[i] ? ' ' : c).ToArray());
        return (found, (kind == "gpu" ? GpuModel() : CpuModel()).IsMatch(rest));
    }

    /// <summary>This PC's part: the one entry its name matches, the version picked by measured video memory
    /// (Windows names both RTX 3060s plain "RTX 3060").</summary>
    internal static TierPart? Yours(string kind, string name, double vramGb = 0)
    {
        var (found, unknown) = Find(kind, name);
        if (found.Count != 1 || unknown) return null;
        var part = found[0];
        if (kind != "gpu" || vramGb <= 0) return part;
        string family = MemorySuffix().Replace(part.Name, "");
        var versions = T.ByName.Values.Where(p => p.Kind == "gpu" && MemorySuffix().Replace(p.Name, "") == family).ToList();
        return versions.Count < 2 ? part
            : versions.FirstOrDefault(p => p.VramGb.Any(v => Math.Abs(v - Math.Round(vramGb)) < 0.6)) ?? part;
    }

    internal static bool IsLaptopName(string name) => LaptopName().IsMatch(name);

    /// <summary>True for built-in graphics the table knows (Intel UHD, Radeon Vega): no video memory of its own.</summary>
    public static bool IsBuiltIn(string gpu) => Yours("gpu", gpu) is { } part && part.VramGb.Count > 0 && part.VramGb.All(v => v == 0);

    // ---- The rules ----

    /// <summary>A processor line against this PC's processor.</summary>
    public static TierVerdict JudgeCpu(string line, string yourCpu, int yourCores, bool laptop)
    {
        if (laptop || IsLaptopName(yourCpu)) return new(false, LaptopNote);
        if (Yours("cpu", yourCpu) is not { } mine) return new(false, YourCpuUnknownNote);
        int? asked = CoresAsked(line);
        var (found, unknown) = Find("cpu", line);
        if (found.Count == 0 && !unknown)
        {
            if (FloorTier(line) is not int floor) return new(false, UnknownNote);
            if (asked is int a && yourCores > 0 && yourCores < a) return new(false, $"The game asks for {a} cores");
            return mine.Low >= floor + 1 ? new(true, "") : new(false, CloseNote);
        }
        if (found.Count == 0 || unknown) return new(false, UnknownNote);
        if (asked is int n && yourCores > 0 && yourCores < n) return new(false, $"The game asks for {n} cores");
        return Beats(mine, found) ? new(true, "") : new(false, CloseNote);
    }

    /// <summary>A graphics line against this PC's card. Video memory is judged by the caller (it is a number in the line).</summary>
    public static TierVerdict JudgeGpu(string line, string yourGpu, double yourVramGb, bool laptop)
    {
        if (laptop || IsLaptopName(yourGpu)) return new(false, LaptopNote);
        if (Yours("gpu", yourGpu, yourVramGb) is not { } mine) return new(false, YourGpuUnknownNote);
        var (found, unknown) = Find("gpu", line);
        if (found.Count == 0 || unknown) return new(false, UnknownNote);
        return Beats(mine, found) ? new(true, "") : new(false, CloseNote);
    }

    /// <summary>Yours named in the line, a tier above the strongest option, or a newer generation of that option's line.</summary>
    private static bool Beats(TierPart mine, List<TierPart> options)
    {
        if (options.Contains(mine)) return true;
        int top = options.Max(p => p.High);
        if (mine.Low >= top + 1) return true;
        return options.Where(p => p.High == top).Any(p => NewerInLine(mine, p));
    }

    /// <summary>A newer generation of the same line and class with at least the same suffix (i5-7600K over i5-6600K),
    /// never where the table puts yours lower, and not for the pairs a part lists as notFasterThan.</summary>
    internal static bool NewerInLine(TierPart mine, TierPart req)
    {
        if (LineKey(mine.Name) is not { } a || LineKey(req.Name) is not { } b || a.Line != b.Line) return false;
        if (mine.NotFasterThan.Contains(req.Name)) return false;
        return a.Gen > b.Gen && a.Suffix >= b.Suffix && mine.Low >= req.High;
    }

    internal static (string Line, double Gen, double Suffix)? LineKey(string name)
    {
        if (IntelLine().Match(name) is { Success: true } i)
        {
            string num = i.Groups[2].Value, suf = i.Groups[3].Value;
            if (num.Length == 4 && num[0] != '9' && num[1] is '8' or '9') return null;   // HEDT (i7-5820K, i7-6900K): slower in games than the mainstream K; the i9-9900s are mainstream
            double? rank = suf switch { "" or "F" => 1, "K" or "KF" => 2, "KS" => 3, _ => null };
            int gen = num.Length == 5 ? int.Parse(num[..2], CultureInfo.InvariantCulture) : num[0] - '0';
            return rank is double r ? ($"intel-{i.Groups[1].Value}", gen, r) : null;
        }
        if (RyzenLine().Match(name) is { Success: true } z)
        {
            char gen = z.Groups[2].Value[0];
            if (gen is '4' or '8') return null;                                           // APU-derived, small caches
            return ($"ryzen-{z.Groups[1].Value}", gen - '0', z.Groups[3].Success ? 2 : 1);
        }
        if (NvidiaLine().Match(name) is { Success: true } g)
        {
            string num = g.Groups[1].Value;
            var (gen, cls) = num.Length == 3 ? (num[0] - '0', num[1..]) : (int.Parse(num[..2], CultureInfo.InvariantCulture), num[2..]);
            double suf = g.Groups[2].Value switch { " Ti SUPER" => 3, " Ti" or " SUPER" => 2, _ => 1 };
            return ($"nv-{cls}", gen, suf);
        }
        if (RadeonLine().Match(name) is { Success: true } x)
        {
            string num = x.Groups[1].Value;
            var (gen, cls) = num.Length == 3 ? ((num[0] - '0') / 10.0, num[1..]) : (num[0] - '0', num[1..3]);
            double suf = x.Groups[2].Value switch { " XTX" => 3, " XT" => 2, " GRE" => 1.5, _ => 1 };
            return ($"rx-{cls}", gen, suf);
        }
        return null;
    }

    /// <summary>A processor line with no model, as the tier it asks for at most: a family alone ("Intel Core i5") is its
    /// familyFloors tier; 2 or 4 cores, or only a clock up to 3.5 GHz, is tier 0. Null leaves a dash: a generation is
    /// named ("8th gen i5"), more than 4 cores are asked, or there is nothing to go on.</summary>
    internal static int? FloorTier(string line)
    {
        string t = Normalize(line);
        if (Generation().IsMatch(t) || GenerationPattern().IsMatch(t)) return null;
        var fams = T.Families.Where(f => Regex.IsMatch(t, $@"(?<![a-z0-9]){Regex.Escape(f.Family)}(?![a-z0-9])")).Select(f => f.Tier).ToList();
        if (fams.Count > 0) return fams.Max();
        if (CoresAsked(line) is int a) return a <= 4 ? 0 : null;
        var ghz = Ghz().Matches(t).Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        return ghz.Count > 0 && ghz.Max() <= 3.5 ? 0 : null;
    }

    /// <summary>The cores a line asks for: "6 cores", "4-core", "Quad Core".</summary>
    internal static int? CoresAsked(string line)
    {
        string t = line.ToLowerInvariant();
        if (CoresNumber().Match(t) is { Success: true } m) return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        return CoresWord().Match(t) is { Success: true } w
            ? w.Groups[1].Value switch { "dual" => 2, "quad" => 4, "hexa" or "six" => 6, _ => 8 } : null;
    }

    [GeneratedRegex(@"\((?:r|tm)\)|[®™]")] private static partial Regex Symbols();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"\bphenom ll\b")] private static partial Regex PhenomLl();
    [GeneratedRegex(@"\b(gtx|rtx|rx|gts|gt|hd|r9|r7)(\d)")] private static partial Regex PrefixDigits();
    [GeneratedRegex(@"(\d)(ti|xtx|xt|super|gre)\b")] private static partial Regex JoinedSuffix();
    [GeneratedRegex(@"\bgeforce (?!gtx|rtx|gt |gts )((?:[2-9]\d0|1[06]\d0)\b)")] private static partial Regex GeForceNoGtx();
    [GeneratedRegex(@"\bgtx (20[5-8]0|30[5-9]0|40[5-9]0)\b")] private static partial Regex GtxOnRtxNumber();
    [GeneratedRegex(@"\br([3579]) (\d{4}[a-z0-9]*)\b")] private static partial Regex RShorthand();
    [GeneratedRegex(@"\bryzen([3579])\b")] private static partial Regex RyzenJoined();
    [GeneratedRegex(@"\bryzen([3579]) ?(\d{4})")] private static partial Regex RyzenJoinedModel();
    [GeneratedRegex(@"\bryzen (\d)(\d)(\d\d[a-z0-9]*)\b")] private static partial Regex RyzenNoClass();
    [GeneratedRegex(@"\bradeon (\d{4}) (xt|xtx)\b")] private static partial Regex RadeonNoRx();
    [GeneratedRegex(@"\bradeon ([2-8]\d{3})\b(?! (?:xt|xtx|series))")] private static partial Regex RadeonNoHd();
    [GeneratedRegex(@"\bradeon ((?:28|29|38|39)0x?)\b")] private static partial Regex RadeonNoR9();
    [GeneratedRegex(@"[^a-z0-9.+\-]+")] private static partial Regex Punctuation();
    [GeneratedRegex(@" \d+GB$")] private static partial Regex MemorySuffix();
    [GeneratedRegex(@"laptop|mobile|max-q|notebook|\bi[3579]-\d{4,5}(?:h|hx|hs|hk|u|p|g\d)\b|ryzen \d \d{4}(?:h|hs|hx|u)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LaptopName();
    [GeneratedRegex(@"(?<![a-z0-9])(?:(?:gtx|rtx|gts|gt|rx|hd|r9|r7|r5|arc|titan|quadro|vega|iris|uhd|radeon)\s?[a-z]?\d{2,4}(?!\s?(?:mb|gb)\b)[a-z]*(?:\s(?:ti|super|xt|xtx|gre))?|radeon\s(?:vii|pro\s\w+)|rx\svega\s\d+)(?![a-z0-9])")]
    private static partial Regex GpuModel();
    [GeneratedRegex(@"(?<![a-z0-9])(?:i[3579][\s-]\d{3,5}[a-z]*|ryzen\s?[3579]?\s\d{4}[a-z0-9]*|fx[\s-]\d{4}[a-z]*|a(?:4|6|8|10|12)[\s-]\d{4}[a-z]*|q\d{4}|e\d{4}|g\d{4}|core\s2\s(?:duo|quad)\s[a-z]?\d{4}|athlon\s[\w ]{2,8}?\d{3,4}[a-z]*|phenom\s[\w ]+?\d{3,4}[a-z]*|pentium\s\w*\d{3,4}|xeon\s[\w-]+|core\sultra\s[579]\s\d{3}[a-z]*|celeron\s\w*\d{3,4})(?![a-z0-9])")]
    private static partial Regex CpuModel();
    [GeneratedRegex(@"^Core (i[3579])-(\d{4,5})(|F|K|KF|KS)$")] private static partial Regex IntelLine();
    [GeneratedRegex(@"^Ryzen ([3579]) (\d)\d{3}(X|XT)?$")] private static partial Regex RyzenLine();
    [GeneratedRegex(@"^GeForce (?:GTX|RTX) (\d{3,4})( Ti SUPER| Ti| SUPER)?(?: \d+GB)?$")] private static partial Regex NvidiaLine();
    [GeneratedRegex(@"^Radeon RX (\d{3,4})( XTX| XT| GRE)?$")] private static partial Regex RadeonLine();
    [GeneratedRegex(@"\d+(?:st|nd|rd|th) gen|\bgen(?:eration)?\b")] private static partial Regex Generation();
    [GeneratedRegex(@"\bi[3579] ?-? ?\d?x{2,3}\b")] private static partial Regex GenerationPattern();
    [GeneratedRegex(@"(\d+(?:\.\d+)?) ?ghz")] private static partial Regex Ghz();
    // Not a model number running into "Core": "E6750 Core 2 Duo", "i5 Core".
    [GeneratedRegex(@"(?<![a-z0-9.])(\d{1,2})\s*\+?\s*-?\s*cores?\b")] private static partial Regex CoresNumber();
    [GeneratedRegex(@"\b(dual|quad|hexa|six|octa|eight)[\s-]?cores?\b")] private static partial Regex CoresWord();
}
