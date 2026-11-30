using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// A path to a place in the app ("Settings &gt; Launchers", "System &gt; Hardware Specs") names a tab or a card that exists.
/// Tabs get renamed and settings move between pages; an old path in Help or in a message sends the reader to a place
/// that isn't there ("Settings &gt; Performance Tweaks" after the restore-point option moved to System).
/// Help, README and the app's own strings are checked; CHANGELOG and What's New describe past releases and are not.
/// </summary>
public class PagePathGuardTests
{
    private static readonly Dictionary<string, string> Pages = new()
    {
        ["Settings"] = "Views/SettingsView.xaml",
        ["System"] = "Views/SystemView.xaml",
        ["About"] = "Views/AboutView.xaml",
    };

    // Paths in other apps' settings that Help walks the reader through: Windows, Steam, NVIDIA App, Discord, Medal,
    // Overwolf and the browsers. They start with "Settings >" too.
    private static readonly string[] OtherApps =
        ["System", "Apps", "Accessibility", "Gaming", "Privacy & security", "Display", "Advanced", "Features", "Game Overlay", "In Game", "Overlay"];

    [Fact]
    public void EveryPagePath_NamesATabOrCardThatExists()
    {
        var places = Pages.ToDictionary(p => p.Key, p => Places(Read(p.Value)));
        // Not after another ">": "Game Details > Settings > Artwork" is Edit Game's tab, not the Settings page.
        var path = new Regex(@"(?<!>\s)\b(Settings|System|About) (?:>|›) ([^""<>]+)");
        var found = new List<string>();
        foreach (var (file, line, text) in UserText())
            foreach (Match m in path.Matches(text))
            {
                string rest = m.Groups[2].Value;
                bool known = places[m.Groups[1].Value].Any(rest.StartsWith)
                          || (m.Groups[1].Value == "Settings" && OtherApps.Any(rest.StartsWith));
                if (!known) found.Add($"{file}:{line}  {m.Value.Trim()}");
            }
        Assert.True(found.Count == 0,
            "Name a tab or card that exists on that page (its tab buttons and card titles). Found:\n" + string.Join('\n', found));
    }

    /// <summary>The page's tab buttons and its cards' titles.</summary>
    private static List<string> Places(string xaml) =>
        Regex.Matches(xaml, @"Content=""([^""]+)""\s+Command=""\{Binding Select\w*TabCommand\}""")
            .Concat(Regex.Matches(xaml, @"CardHeaderTitle\}"" Text=""([^""]+)"""))
            .Select(m => WebUtility.HtmlDecode(m.Groups[1].Value))
            .ToList();

    /// <summary>
    /// What a user reads: Help pages and README in full, XAML outside its comments, and C# string literals outside comments.
    /// </summary>
    private static IEnumerable<(string File, int Line, string Text)> UserText()
    {
        foreach (string file in Sources("*.md").Where(f => f.StartsWith("Help/") || f == "README.md"))
        {
            var lines = File.ReadAllLines(Path.Combine(Root, file));
            for (int i = 0; i < lines.Length; i++) yield return (file, i + 1, lines[i]);
        }
        foreach (string file in Sources("*.xaml"))
        {
            string xaml = Regex.Replace(Read(file), @"<!--.*?-->", m => new string('\n', m.Value.Count(c => c == '\n')), RegexOptions.Singleline);
            var lines = xaml.Split('\n');
            for (int i = 0; i < lines.Length; i++) yield return (file, i + 1, WebUtility.HtmlDecode(lines[i]));
        }
        foreach (string file in Sources("*.cs"))
        {
            var lines = File.ReadAllLines(Path.Combine(Root, file));
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("//")) continue;
                foreach (Match s in Regex.Matches(lines[i], @"""((?:[^""\\]|\\.)*)"""))
                    yield return (file, i + 1, s.Groups[1].Value);
            }
        }
    }
}
