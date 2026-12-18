#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TrayTrigger.Services.Ask;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

/// <summary>
/// Dev check: every setting and card the app has, run through every search from a fresh start. A warm run lists what
/// exists (every tab opened, System's tweaks loaded); cold runs then check, with nothing opened before them, that
/// Search everything and Smart Search find each one, and that opening it lands on it on
/// screen.
/// </summary>
public partial class MainWindow
{
    internal sealed record CoverageItem(string Kind, string Id, string Label, string Page, string Card, string TabKey, string Mechanism)
    {
        public string Line => string.Join('\t', Kind, Id, Label, Page, Card, TabKey, Mechanism);
        public static CoverageItem Parse(string line)
        {
            var p = line.Split('\t');
            return new CoverageItem(p[0], p[1], p[2], p[3], p[4], p[5], p[6]);
        }
    }

    private (Panel Panel, NavSection Section, string Page)[] CoveragePages =>
    [
        (SettingsPage.CardsPanel, NavSection.Settings, "Settings"),
        (SystemPage.CardsPanel, NavSection.System, "System"),
        (AboutPage.CardsPanel, NavSection.About, "About"),
    ];

    /// <summary>What a person would type for it: "Mouse Acceleration" for "Disable Mouse Acceleration (Enhanced Pointer Precision)".</summary>
    private static string CoverageQuery(CoverageItem item)
    {
        string q = System.Text.RegularExpressions.Regex.Replace(item.Label, @"\s*\([^)]*\)", string.Empty).Trim();
        if (q.StartsWith("Disable ", StringComparison.OrdinalIgnoreCase)) q = q["Disable ".Length..];
        return q.Length > 0 ? q : item.Label;
    }

    /// <summary>Warm: opens every page and tab and loads System's tweaks, then lists every setting and card.</summary>
    internal void WriteSearchCoverageTruth(string path, Action<TimeSpan, Func<bool>?> pump)
    {
        var vm = (MainViewModel)DataContext;
        if (vm.SystemVM.Tweaks.Count == 0) _ = vm.SystemVM.LoadTweaksAsync();
        pump(TimeSpan.FromSeconds(10), () => vm.SystemVM.Tweaks.Count > 0);
        var tabOfCard = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (panel, section, page) in CoveragePages)
        {
            vm.CurrentSection = section;
            pump(TimeSpan.FromMilliseconds(300), null);
            foreach (var tab in CardSearch.Cards(panel).Select(c => c.Tab).Distinct().ToList())
            {
                if (CardSearch.GetGoTo(panel) is { } go && go.CanExecute(tab)) go.Execute(tab);
                pump(TimeSpan.FromMilliseconds(300), null);
            }
            foreach (var (_, tab, _, title) in CardSearch.Cards(panel))
                tabOfCard.TryAdd(page + "|" + title, page + "|" + tab);
        }
        vm.CurrentSection = NavSection.Library;
        PrepareAsk();
        var items = new List<CoverageItem>();
        foreach (var c in _askHost!.Controls)
        {
            string mechanism = vm.SystemVM.Tweaks.Any(t => c.Id == $"System|{t.Category}|{t.Name}") ? "tweak"
                : c.Id.StartsWith("System|Optimized Profile|", StringComparison.Ordinal) || c.Id.StartsWith("System|Aggressive Profile|", StringComparison.Ordinal) ? "profile"
                : "control";
            // A tweak's card is its category; the tab is Performance Tweaks.
            string tab = tabOfCard.GetValueOrDefault(c.Page + "|" + c.Card)
                ?? (mechanism == "tweak" ? "System|" + SystemSubSection.PerformanceTweaks : mechanism == "profile" ? "System|" + SystemSubSection.GameProfiles : c.Page + "|?");
            items.Add(new CoverageItem("control", c.Id, c.Label, c.Page, c.Card, tab, mechanism));
        }
        foreach (var place in _askHost.Places.Where(p => p.Id.StartsWith("card.", StringComparison.Ordinal)))
        {
            string title = place.Id["card.".Length..];
            string page = place.Detail.Split(" › ")[0];
            items.Add(new CoverageItem("card", place.Id, title, page, title, tabOfCard.GetValueOrDefault(page + "|" + title) ?? page + "|?", "card"));
        }
        File.WriteAllLines(path, items.Select(i => i.Line));
    }

    /// <summary>Cold: whether each search finds each item, nothing opened first. One line per item: id, then Everything/Smart/Page as yes or no.</summary>
    internal void WriteSearchCoverageFind(string truthPath, string outPath, Action<TimeSpan, Func<bool>?> pump)
    {
        var vm = (MainViewModel)DataContext;
        var items = File.ReadAllLines(truthPath).Where(l => l.Length > 0).Select(CoverageItem.Parse).ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"#start tweaks loaded: {vm.SystemVM.Tweaks.Count}, system tab: {vm.SystemVM.CurrentSubSection}, settings tab: {vm.SettingsVM.SelectedTab}");
        var everything = new Dictionary<string, bool>();
        var smart = new Dictionary<string, bool>();

        // Search everything, as Ctrl+K opens it: given the moment a person takes to type.
        RealizeSearchPages();
        LoadSearchData();
        pump(TimeSpan.FromSeconds(10), () => vm.SystemVM.Tweaks.Count > 0);
        foreach (var item in items)
        {
            var kind = item.Page switch { "Settings" => GlobalHitKind.Setting, "System" => GlobalHitKind.System, _ => GlobalHitKind.About };
            everything[item.Id] = RunGlobalSearch(CoverageQuery(item)).SelectMany(g => g.Hits)
                .Any(h => h.Kind == kind && h.Target is CardHit ch && ch.Title == item.Card);
        }
        sb.AppendLine($"#after Search everything: tweaks loaded {vm.SystemVM.Tweaks.Count}");

        // Smart Search, as it opens: given the few seconds a person takes to type.
        PrepareAsk();
        pump(TimeSpan.FromSeconds(3), () => vm.SystemVM.Tweaks.Count > 0);
        // A setting shown only in some states (Copy Results once there are results) is "n/a" while its page doesn't show it.
        var available = _askHost!.Controls.Select(c => c.Id).Concat(_askHost.Places.Select(p => p.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            var top = _askEngine!.Ask(CoverageQuery(item) + " ", includeFind: false).Take(5).Select(i => i.Key).ToList();
            // An About card says what a feature does, so it comes after the page it describes ("Activity & History" is the
            // page and its tabs first); the panel still lists it by its Find line, as Search everything does.
            bool aboutListed = item.Page == "About" && _askEngine.Ask(CoverageQuery(item) + " ").Any(i => i.Key == "find|About|" + item.Card);
            smart[item.Id] = item.Kind == "card"
                ? top.Any(k => k == "place|" + item.Id) || aboutListed
                : top.Any(k => k.StartsWith("control|" + item.Id, StringComparison.Ordinal));
        }

        foreach (var item in items)
            sb.AppendLine(available.Contains(item.Id) || item.Mechanism is "tweak" or "profile"
                ? string.Join('\t', item.Id, OnCards(item, everything), Yes(smart[item.Id]))
                : string.Join('\t', item.Id, "n/a", "n/a"));
        File.WriteAllText(outPath, sb.ToString());
        static string Yes(bool b) => b ? "yes" : "no";
        // A page bar's control (Add Game, Clear History, System's Refresh) is on no card (its tab is "?"): Search everything reads
        // cards, so only Smart Search is asked for it; the inventory check lists it if neither search reaches it.
        string OnCards(CoverageItem item, Dictionary<string, bool> found) =>
            CoveragePages.Any(p => p.Page == item.Page) && !item.TabKey.EndsWith("|?", StringComparison.Ordinal) ? Yes(found.GetValueOrDefault(item.Id)) : "n/a";
    }

    /// <summary>
    /// Cold: opens each item of one tab and mechanism from one search, from the Library with every page on another tab,
    /// and says where it landed. The first is opened before anything has built that tab; the rest after.
    /// </summary>
    internal void WriteSearchCoverageLand(string truthPath, string outPath, string tabKey, string mechanism, string search, Action<TimeSpan, Func<bool>?> pump)
    {
        var vm = (MainViewModel)DataContext;
        var items = File.ReadAllLines(truthPath).Where(l => l.Length > 0).Select(CoverageItem.Parse)
            .Where(i => i.TabKey == tabKey && i.Mechanism == mechanism).ToList();
        var sb = new StringBuilder();
        if (search == "smart")
        {
            PrepareAsk();
            pump(TimeSpan.FromSeconds(3), () => vm.SystemVM.Tweaks.Count > 0);
        }
        else
        {
            // As Ctrl+K opens it, given a moment to type.
            RealizeSearchPages();
            LoadSearchData();
            pump(TimeSpan.FromSeconds(10), () => vm.SystemVM.Tweaks.Count > 0);
        }
        bool first = true;
        foreach (var item in items)
        {
            var (panel, section, _) = CoveragePages.First(p => p.Page == item.Page);
            // Every page on a tab the item isn't on, and the Library on screen.
            foreach (var (other, _, page) in CoveragePages)
            {
                var away = CardSearch.Cards(other).Select(c => c.Tab).Distinct().FirstOrDefault(t => page + "|" + t != item.TabKey);
                if (away != null && CardSearch.GetGoTo(other) is { } go && go.CanExecute(away)) go.Execute(away);
            }
            CardSearch.ClearOutline(SettingsPage.CardsPanel);
            CardSearch.ClearOutline(SystemPage.CardsPanel);
            CardSearch.ClearOutline(AboutPage.CardsPanel);
            vm.CurrentSection = NavSection.Library;
            pump(TimeSpan.FromMilliseconds(150), null);

            string how;
            if (search == "smart")
            {
                if (item.Kind == "card") { var place = _askHost!.Places.FirstOrDefault(p => p.Id == item.Id); place?.Go(); how = place == null ? "not offered" : "opened"; }
                else { var c = _askHost!.Controls.FirstOrDefault(x => x.Id == item.Id); c?.Show?.Invoke(); how = c?.Show == null ? "no Show" : "shown"; }
            }
            else
            {
                string q = CoverageQuery(item);
                var kind = item.Page switch { "Settings" => GlobalHitKind.Setting, "System" => GlobalHitKind.System, _ => GlobalHitKind.About };
                var hit = RunGlobalSearch(q).SelectMany(g => g.Hits).FirstOrDefault(h => h.Kind == kind && h.Target is CardHit ch && ch.Title == item.Card);
                if (hit != null) ChooseGlobalHit(hit, q);
                how = hit == null ? "not found" : "chosen";
            }
            pump(CardSearch.ShowWait + TimeSpan.FromMilliseconds(500), () => CardSearch.Outlined(panel) is { IsVisible: true });
            var outlined = CardSearch.Outlined(panel);
            string text = outlined == null ? string.Empty : string.Join(" ", TextsAround(outlined, item.Label));
            bool onScreen = outlined is { IsVisible: true } && vm.CurrentSection == section;
            string first1 = AskCatalogue.KeyWords(item.Kind == "card" ? item.Card : item.Label).FirstOrDefault() ?? string.Empty;
            // A control's own name counts (a drop-down shows its value); Search everything lands on the card when the words
            // aren't in one row, so its title counts there.
            if (outlined != null) text = System.Windows.Automation.AutomationProperties.GetName(outlined) + " " + text;
            string card1 = AskCatalogue.KeyWords(item.Card).FirstOrDefault() ?? string.Empty;
            bool Has(string w) => w.Length > 0 && (AskText.Clean(text).Contains(w, StringComparison.Ordinal) || AskText.Fold(AskText.Clean(text)).Contains(w));
            bool right = onScreen && (Has(first1) || search == "everything" && Has(card1) && outlined is Border);
            string result = right ? "ok" : outlined == null ? "none" : !onScreen ? "hidden" : "other";
            sb.AppendLine(string.Join('\t', item.Id, search, first ? "cold" : "warm", how, result,
                $"section={vm.CurrentSection} systemTab={vm.SystemVM.CurrentSubSection} settingsTab={vm.SettingsVM.SelectedTab}",
                result == "other" ? text[..Math.Min(60, text.Length)] : string.Empty));
            first = false;
        }
        File.WriteAllText(outPath, sb.ToString());
    }

    /// <summary>
    /// Dev check: every button and setting on every page, tab and the game and tool editors, and whether each search
    /// reaches it by its name. One line per control: where, its label and kind, then Smart Search's and Search everything's
    /// first results, and yes or no for each (the label among a result's title or key).
    /// </summary>
    internal void WriteSearchInventory(string path, Action<TimeSpan, Func<bool>?> pump)
    {
        var vm = (MainViewModel)DataContext;
        if (vm.SystemVM.Tweaks.Count == 0) _ = vm.SystemVM.LoadTweaksAsync();
        pump(TimeSpan.FromSeconds(10), () => vm.SystemVM.Tweaks.Count > 0);
        var found = new List<(string Where, string Label, string Kind)>();
        void Take(string where, DependencyObject root)
        {
            foreach (var (label, kind) in AskPageReader.InventoryOf(root))
                if (!found.Any(f => f.Where == where && f.Label == label)) found.Add((where, label, kind));
        }

        foreach (var (section, page, root) in new (NavSection, string, FrameworkElement)[]
                 {
                     (NavSection.Library, "Library", LibraryPage), (NavSection.Tools, "Tools", ToolsPage), (NavSection.PlayStats, "Play Stats", PlayStatsPage),
                 })
        {
            vm.CurrentSection = section;
            pump(TimeSpan.FromMilliseconds(500), null);
            Take(page, root);
        }
        foreach (var tab in Enum.GetValues<ActivityTab>())
        {
            vm.ActivityVM.Tab = tab;
            vm.CurrentSection = NavSection.Activity;
            pump(TimeSpan.FromMilliseconds(400), null);
            Take("Activity › " + tab, ActivityPage);
        }
        foreach (var (panel, section, page) in CoveragePages)
        {
            vm.CurrentSection = section;
            pump(TimeSpan.FromMilliseconds(300), null);
            foreach (var tab in CardSearch.Cards(panel).Select(c => c.Tab).Distinct().ToList())
            {
                if (CardSearch.GetGoTo(panel) is { } go && go.CanExecute(tab)) go.Execute(tab);
                pump(TimeSpan.FromMilliseconds(400), null);
                Take(page + " › " + tab, page == "About" ? AboutPage : panel);
            }
        }

        // The editors are modal: read from a timer while each is up, then closed.
        void WhileUp<T>(Action open, Action<T> read) where T : Window
        {
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            timer.Tick += (_, _) =>
            {
                if (Application.Current.Windows.OfType<T>().FirstOrDefault(w => w.IsVisible) is not { } w) return;
                timer.Stop();
                read(w);
                w.Close();
            };
            timer.Start();
            open();
            timer.Stop();
        }
        vm.CurrentSection = NavSection.Library;
        if (vm.Library.Games.FirstOrDefault() is { } card)
            WhileUp<GameDetailsDialog>(() => vm.Library.OpenGameDetails(card), dialog =>
            {
                var details = (GameDetailsViewModel)dialog.DataContext;
                foreach (var tab in new[] { GameDetailsTab.Overview, GameDetailsTab.Media })
                {
                    details.SelectedTab = tab;
                    pump(TimeSpan.FromMilliseconds(600), null);
                    Take("Game Details › " + tab, dialog);
                }
                foreach (var section in Enum.GetValues<GameEditSection>())
                {
                    details.ShowSettings(section);
                    pump(TimeSpan.FromMilliseconds(600), null);
                    Take("Game Details › Settings › " + section, dialog);
                }
            });
        if (vm.Tools.Tools.FirstOrDefault() is { } tool)
            WhileUp<ToolEditDialog>(() => vm.Tools.Edit(tool), dialog => { pump(TimeSpan.FromMilliseconds(600), null); Take("Edit Tool", dialog); });

        // The rest from the source: every dialog, every right-click menu and every control the pages show only in some
        // states, by the label written in its XAML (a bound label changes, so it isn't a name to search for).
        foreach (var (where, label, kind) in XamlInventory())
            if (!found.Any(f => Norm(f.Label) == Norm(label))) found.Add((where, label, kind));

        RealizeSearchPages();
        LoadSearchData();
        PrepareAsk();
        pump(TimeSpan.FromSeconds(3), null);
        // A toggle button's name ends in its state ("Show poster details on hover, off"): the words are the rest.
        static string Norm(string s) => AskText.Clean(System.Text.RegularExpressions.Regex.Replace(s, ", (on|off)$", string.Empty).Replace("…", string.Empty).Replace("...", string.Empty).Replace("+", string.Empty)).Trim();
        var sb = new StringBuilder();
        sb.AppendLine("where\tlabel\tkind\tsmart\teverything\tsmart first\teverything first");
        foreach (var (where, label, kind) in found)
        {
            string q = Norm(label);
            var smart = _askEngine!.Ask(q + " ", includeFind: false).Take(5).ToList();
            var hits = RunGlobalSearch(q).SelectMany(g => g.Hits).Take(8).ToList();
            bool smartYes = q.Length > 0 && smart.Any(i => Norm(i.Title).Contains(q) || Norm(i.Key).Contains(q));
            bool everyYes = q.Length > 0 && hits.Any(h => Norm(h.Title).Contains(q) || Norm(h.Snippet).Contains(q));
            sb.AppendLine(string.Join('\t', where, label, kind, smartYes ? "yes" : "NO", everyYes ? "yes" : "NO",
                smart.FirstOrDefault()?.Title ?? "-", hits.FirstOrDefault() is { } h ? $"{h.Kind}: {h.Title}" : "-"));
        }
        File.WriteAllText(path, sb.ToString());
    }

    /// <summary>
    /// Each control with a written label in the Views' XAML: buttons, switches, choices and menu items, with the file
    /// (dialog or page) it is in. Read from the source tree, so it is a dev check only.
    /// </summary>
    internal static IEnumerable<(string Where, string Label, string Kind)> XamlInventory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        if (dir == null) yield break;
        System.Xml.Linq.XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (var file in Directory.GetFiles(Path.Combine(dir.FullName, "Views"), "*.xaml").Append(Path.Combine(dir.FullName, "MainWindow.xaml")))
        {
            var doc = System.Xml.Linq.XDocument.Load(file);
            string where = Path.GetFileNameWithoutExtension(file);
            foreach (var e in doc.Descendants())
            {
                string kind = e.Name.LocalName switch
                {
                    "Button" or "ToggleButton" or "RepeatButton" => "button",
                    "MenuItem" => "menu",
                    "CheckBox" or "RadioButton" => "toggle",
                    "ComboBox" or "Slider" => "choice",
                    _ => string.Empty,
                };
                if (kind.Length == 0) continue;
                string? label = new[] { "Content", "Header", "AutomationProperties.Name" }
                    .Select(n => (string?)e.Attribute(n)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v) && !v.StartsWith('{'));
                if (label == null) continue;
                // A menu item's place: the menu or item it sits under, for a person reading the report.
                string? under = e.Ancestors().Select(a => (string?)a.Attribute(x + "Key") ?? (string?)a.Attribute("Header")).FirstOrDefault(v => v != null && !v.StartsWith('{'));
                yield return (where + (under != null ? " › " + under : string.Empty), label.Replace("_", string.Empty), kind);
            }
        }
    }

    /// <summary>Runs the dispatcher until the condition holds or the time is up.</summary>
    internal void WaitFor(Func<bool> until, TimeSpan timeout)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var deadline = DateTime.UtcNow + timeout;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
        timer.Tick += (_, _) => { if (until() || DateTime.UtcNow >= deadline) { timer.Stop(); frame.Continue = false; } };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    /// <summary>The words around an outlined element: up to its card, or until the label is among them.</summary>
    private static List<string> TextsAround(FrameworkElement outlined, string label)
    {
        var texts = new List<string>();
        for (DependencyObject? up = outlined; up != null && texts.Count < 400; up = VisualTreeHelper.GetParent(up))
        {
            texts.AddRange(AskPageReader.TextsOf(up));
            if (up is Border || texts.Any(t => t.Contains(label, StringComparison.OrdinalIgnoreCase))) break;
        }
        return texts;
    }
}
#endif
