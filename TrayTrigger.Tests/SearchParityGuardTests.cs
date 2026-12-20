using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// Smart Search replaces Search everything while it's on, so it must do everything Search everything does, and more.
/// These fail when Search everything gains something (a hook, a key, a menu, a kind of result) that Smart Search has
/// no answer for. To fix one: add the feature to Smart Search (AskPanel, MainWindow.Ask.cs), then list it in
/// <see cref="Hooks"/> or <see cref="Keys"/> here. See docs/ask-build-notes.md, "Parity with Search everything".
/// </summary>
public class SearchParityGuardTests
{
    /// <summary>Each of Search everything's hooks, and where Smart Search does the same.</summary>
    private static readonly Dictionary<string, string> Hooks = new()
    {
        ["Search"] = "Engine",          // IAskHost.Find runs window.RunGlobalSearch: the same results, merged after Smart Search's own lines.
        ["Chosen"] = "Engine",          // A Find line's Run calls MainWindow.ChooseGlobalHit, as Search everything's Chosen does.
        ["Recent"] = "Recent",
        ["ClearRecent"] = "ClearRecent",
        ["Acted"] = "Acted",
        ["Forget"] = "Forget",
        ["SaveSettings"] = "SaveSettings", // the drawer's width, one for both drawers
        ["Spell"] = "Spell",            // the typo fix, MainWindow.SpellSearch for both
    };

    /// <summary>Each key Search everything's box handles, and Smart Search's answer (it handles more: Tab, ↑ into replies).</summary>
    private static readonly HashSet<string> Keys = ["Down", "Up", "Enter", "Escape", "Delete"];

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("TrayTrigger.csproj");
    }

    private static string Source(params string[] parts) => File.ReadAllText(Path.Combine([RepoRoot(), .. parts]));

    /// <summary>
    /// The tray menu's search ends with a line that searches everything for the words, with Smart Search while it is on,
    /// so Enter with no game or tool matching still goes somewhere (docs/search-standard.md).
    /// </summary>
    [Fact]
    public void TraySearch_EndsWithSearchingEverything()
    {
        Assert.Contains("\"Smart Search\" : \"Search everything\")}: \\u201C", Source("App.TraySearch.cs"));
    }

    /// <summary>The text of a method: from its signature to the next member at the same indent.</summary>
    private static string Method(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Not found: {signature}");
        int end = source.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        int endCrlf = source.IndexOf("\n    }\r\n", start, StringComparison.Ordinal);
        int stop = new[] { end, endCrlf }.Where(i => i > 0).DefaultIfEmpty(source.Length).Min();
        return source[start..stop];
    }

    [Fact]
    public void EveryHookSearchEverythingHas_SmartSearchHasToo()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var searchHooks = typeof(GlobalSearchOverlay).GetProperties(flags)
            .Where(p => p.CanWrite && typeof(Delegate).IsAssignableFrom(p.PropertyType)).Select(p => p.Name).ToList();
        var missing = searchHooks.Where(h => !Hooks.ContainsKey(h)).ToList();
        Assert.True(missing.Count == 0,
            $"Search everything has new hook(s) {string.Join(", ", missing)}. Give Smart Search the same feature, then map it in SearchParityGuardTests.Hooks.");
        foreach (var (hook, mine) in Hooks)
        {
            Assert.Contains(hook, searchHooks);
            Assert.NotNull(typeof(AskPanel).GetProperty(mine, flags));
        }
    }

    [Fact]
    public void EveryKeySearchEverythingHandles_SmartSearchHandlesToo()
    {
        var search = Regex.Matches(Source("Views", "GlobalSearchOverlay.xaml.cs"), @"case Key\.(\w+)").Select(m => m.Groups[1].Value).ToHashSet();
        var mine = Regex.Matches(Method(Source("Views", "AskPanel.xaml.cs"), "internal bool BoxKey(Key key)"), @"case Key\.(\w+)").Select(m => m.Groups[1].Value).ToHashSet();
        var unlisted = search.Except(Keys).ToList();
        Assert.True(unlisted.Count == 0, $"Search everything handles new key(s) {string.Join(", ", unlisted)}. Handle them in AskPanel.BoxKey, then list them in SearchParityGuardTests.Keys.");
        var notHandled = Keys.Except(mine).ToList();
        Assert.True(notHandled.Count == 0, $"Smart Search's box doesn't handle {string.Join(", ", notHandled)}, which Search everything's does.");
    }

    [Fact]
    public void EveryMenuOnSearchEverythingsResults_IsOnSmartSearchsToo()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var overlay = new GlobalSearchOverlay();
            var panel = new AskPanel();
            var menus = overlay.Resources.MergedDictionaries.SelectMany(d => d.Keys.Cast<object>())
                .Concat(overlay.Resources.Keys.Cast<object>())
                .Where(k => overlay.Resources[k] is ContextMenu).Select(k => k.ToString()!).ToList();
            Assert.NotEmpty(menus);
            foreach (string key in menus)
            {
                Assert.True(panel.Resources.Contains(key), $"Search everything has the menu {key}; Smart Search's panel has none. Merge Views/SearchResultMenus.xaml or add it.");
                var theirs = ((ContextMenu)overlay.Resources[key]).Items.OfType<MenuItem>().Select(m => m.Header?.ToString());
                var mine = ((ContextMenu)panel.Resources[key]).Items.OfType<MenuItem>().Select(m => m.Header?.ToString());
                Assert.Equal(theirs, mine);
            }
            // And each is attached where the result is drawn.
            string build = Source("Views", "AskPanel.xaml.cs");
            foreach (string key in menus) Assert.Contains($"\"{key}\"", build);
        });
    }

    /// <summary>The controller works both drawers alike: a press on either never goes on to the games behind it.</summary>
    [Fact]
    public void TheController_DrivesBothDrawers()
    {
        string pad = Source("Views", "GamepadNavigator.cs");
        Assert.True(pad.Contains("main.AskPanel.IsOpen || main.SearchOverlay.IsOpen", StringComparison.Ordinal),
            "GamepadNavigator gives Smart Search's panel its own presses; give Search everything's drawer the same (D-pad, A, B and Y).");
    }

    /// <summary>Both drawers draw the same parts: filter chips above the box, the keys as key pills, bordered result rows.</summary>
    [Fact]
    public void BothDrawers_HaveTheChipsKeysAndRows()
    {
        foreach (string file in new[] { "AskPanel.xaml.cs", "GlobalSearchOverlay.xaml.cs" })
        {
            string code = Source("Views", file);
            Assert.True(code.Contains("SearchDrawer.FillChips(FilterChips", StringComparison.Ordinal), $"{file} should list its filter chips with SearchDrawer.FillChips.");
            Assert.True(code.Contains("SearchDrawer.FillKeys(KeysHint", StringComparison.Ordinal), $"{file} should show its keys with SearchDrawer.FillKeys.");
            Assert.True(code.Contains("\"SearchRowTemplate\"", StringComparison.Ordinal), $"{file} should draw its rows with SearchRowTemplate.");
        }
    }

    [Fact]
    public void EveryKindOfResult_SmartSearchDrawsOnPurpose()
    {
        string line = Method(Source("Views", "GlobalSearch.cs"), "internal static string GlyphOf(");
        var unnamed = Enum.GetNames<GlobalHitKind>().Where(k => !line.Contains($"GlobalHitKind.{k}", StringComparison.Ordinal)).ToList();
        Assert.True(unnamed.Count == 0,
            $"Search everything has new kind(s) of result {string.Join(", ", unnamed)}. Give each its glyph in GlobalSearch.GlyphOf, and a right-click menu in AskPanel.BuildRow if Search everything gives it one.");
    }
}
