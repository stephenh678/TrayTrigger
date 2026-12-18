using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TrayTrigger.Tests;

/// <summary>
/// Search must find and land on every setting from a fresh start, whatever has been opened since TrayTrigger started.
/// WPF only builds a list's rows once their tab is shown, and System's tweaks are only read when System is first opened,
/// so search that read only what is built would find less on a fresh start than later. These guard the pieces that make
/// it the same: list rows read from their template and data, System's tweaks read as search opens, links that wait for
/// what they show, and Smart Search reading settings the same way. The whole of it is checked end to end by the dev
/// check <c>--test-search-coverage</c> (MainWindow.SearchCoverage.cs), run before each release.
/// </summary>
public class SearchFromAFreshStartGuardTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("TrayTrigger.csproj");
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), relative));

    private static string Body(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{signature}' not found");
        int open = source.IndexOf('{', start);
        int depth = 0;
        for (int i = open; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0) return source[start..(i + 1)];
        }
        return source[start..];
    }

    /// <summary>
    /// A list's rows that were never built are read from the list's own row template (CardSearch.CollectUnbuilt), so every
    /// list on the searched pages needs one search can find: an ItemTemplate, a selector, or a template for its item type.
    /// </summary>
    [Theory]
    [InlineData("Views/SettingsView.xaml")]
    [InlineData("Views/SystemView.xaml")]
    [InlineData("Views/AboutView.xaml")]
    public void EveryListOnASearchedPage_HasARowTemplateSearchCanRead(string page)
    {
        var xaml = XDocument.Parse(Read(page));
        var lists = xaml.Descendants().Where(e => e.Name.LocalName == "ItemsControl" && e.Attribute("ItemsSource") != null).ToList();
        Assert.NotEmpty(lists);
        var missing = lists.Where(e =>
                e.Attribute("ItemTemplate") == null && e.Attribute("ItemTemplateSelector") == null
                && !e.Elements().Any(c => c.Name.LocalName == "ItemsControl.ItemTemplate"))
            .Select(e => e.Attribute("ItemsSource")!.Value)
            .ToList();
        Assert.True(missing.Count == 0,
            $"{page}: these lists have no row template, so search can't read their rows before their tab is opened: {string.Join(", ", missing)}. Give each an ItemTemplate.");
    }

    [Fact]
    public void UnbuiltRows_AreReadFromTheirTemplate()
    {
        string search = Read("Views/CardSearch.cs");
        string collect = Body(search, "private static void Collect(object node, Action<string> add)");
        Assert.Contains("CollectUnbuilt(list, item, add)", collect);
        string unbuilt = Body(search, "private static void CollectUnbuilt(ItemsControl list, object item, Action<string> add)");
        Assert.Contains("ContentTemplate = template", unbuilt);
        Assert.Contains("Measure(", unbuilt);
    }

    [Fact]
    public void SearchOpening_ReadsSystemsTweaks()
    {
        string window = Read("MainWindow.xaml.cs");
        Assert.Contains("LoadSearchData();", Body(window, "internal void OpenGlobalSearch(string? query = null)"));
        Assert.Contains("SearchOverlay.Requery();", Body(window, "internal void LoadSearchData()"));
        Assert.Contains("LoadSearchData();", Body(Read("MainWindow.Ask.cs"), "private void PrepareAsk()"));
    }

    /// <summary>Every way a search or link lands goes through WhenShown, so it never outlines a row before its tab has built it.</summary>
    [Fact]
    public void Links_WaitForWhatTheyShow()
    {
        string search = Read("Views/CardSearch.cs");
        Assert.Contains("WhenShown(", Body(search, "internal static void GoTo(CardHit hit)"));
        Assert.Contains("WhenShown(", Body(search, "internal static void GoToElement(Panel host, object? tab, Func<FrameworkElement?> find)"));
        Assert.Contains("CardSearch.WhenShown(", Body(Read("MainWindow.xaml.cs"), "private void ShowCard("));
        Assert.Contains("CardSearch.GoToElement(panel, tab, () =>", Body(Read("MainWindow.Ask.cs"), "private static void ShowRow(Panel panel, object tweak)"));
    }

    /// <summary>
    /// Smart Search reads a page's controls once laid out, but skips those in a list's rows and the parts of a control of
    /// its own (a hotkey box's Clear button), which only exist once their tab is built: what it offers mustn't depend on
    /// where you have been. Rows that are settings (tweaks, profile switches) come from their data, named by the page's card.
    /// </summary>
    [Fact]
    public void SmartSearch_OffersTheSameWhereverYouHaveBeen()
    {
        string ask = Read("MainWindow.Ask.cs");
        string readPage = Body(ask, "private static void ReadPage(");
        Assert.Contains("ItemsControl.ContainerFromElement(null, fe) != null", readPage);
        Assert.Contains("InsideUserControl(fe, card)", readPage);
        string read = Body(ask, "internal static List<AskControl> Read(MainWindow window)");
        // Profile switches, tweaks with only a button, tweak switches.
        Assert.Equal(3, Regex.Matches(read, @"Card = rowCards\.GetValueOrDefault\(").Count);
    }
}
