using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace TrayTrigger.Views;

/// <summary>One card a search found: where it lives, what to call it, and the line that matched.</summary>
internal sealed record CardHit(UIElement Card, Panel Host, object? Tab, string TabLabel, string Title, string Snippet);

/// <summary>
/// Card-level search for a sectioned page (Settings, About, System). <c>Query</c> goes on the panel
/// inside the page's ScrollViewer: each Panel child of that host is a section, the section child
/// marked <c>IsHeader</c> is its heading, and every other section child is a card. A section names its
/// tab with <c>Tab</c> and <c>TabLabel</c>.
/// <para>
/// The page never shrinks to the matches. <see cref="Find"/> reads every card on every tab - they are
/// only collapsed, so their text is still there - and the window's search (GlobalSearch, and Smart Search
/// through it) lists the hits. Choosing one runs the host's <c>GoTo</c> command with the card's tab, scrolls the card
/// into view and outlines it (<see cref="GoTo"/>). The query's words are marked inside the chosen row
/// (<see cref="SearchHighlight"/>); <c>Scope</c> re-runs that when the tab changes.
/// </para>
/// A card matches when every word of the query appears in its text - titles, descriptions, option
/// labels, tooltips - or its tab's name. What's typed into a TextBox is never read, so an API key
/// can't match.
/// </summary>
public static class CardSearch
{
    public static readonly DependencyProperty QueryProperty = DependencyProperty.RegisterAttached(
        "Query", typeof(string), typeof(CardSearch),
        new PropertyMetadata(null, (d, e) =>
        {
            if (d is not Panel host) return;
            // A new query ends the outline and the marked words of the last result.
            ClearOutline(host);
            host.ClearValue(HighlightRootProperty);
            Apply(host, e.NewValue as string);
        }));

    public static string? GetQuery(DependencyObject d) => (string?)d.GetValue(QueryProperty);
    public static void SetQuery(DependencyObject d, string? value) => d.SetValue(QueryProperty, value);

    /// <summary>
    /// What's on screen: the selected tab, plus anything else that adds, removes or rewrites cards. A
    /// change re-runs the highlight against what's there now, leaving the scroll position alone -
    /// deferred and coalesced, because this binding can update before the page's own visibility
    /// bindings do.
    /// </summary>
    public static readonly DependencyProperty ScopeProperty = DependencyProperty.RegisterAttached(
        "Scope", typeof(object), typeof(CardSearch),
        new PropertyMetadata(null, (d, _) => { if (d is Panel host) ScheduleReapply(host); }));

    public static object? GetScope(DependencyObject d) => d.GetValue(ScopeProperty);
    public static void SetScope(DependencyObject d, object? value) => d.SetValue(ScopeProperty, value);

    public static readonly DependencyProperty IsHeaderProperty = DependencyProperty.RegisterAttached(
        "IsHeader", typeof(bool), typeof(CardSearch), new PropertyMetadata(false));

    public static bool GetIsHeader(DependencyObject d) => (bool)d.GetValue(IsHeaderProperty);
    public static void SetIsHeader(DependencyObject d, bool value) => d.SetValue(IsHeaderProperty, value);

    /// <summary>On a section: the page's own name for the tab it belongs to (what the tab command takes).</summary>
    public static readonly DependencyProperty TabProperty = DependencyProperty.RegisterAttached(
        "Tab", typeof(object), typeof(CardSearch), new PropertyMetadata(null));

    public static object? GetTab(DependencyObject d) => d.GetValue(TabProperty);
    public static void SetTab(DependencyObject d, object? value) => d.SetValue(TabProperty, value);

    /// <summary>On a section: the tab's name as the tab strip shows it, for a result's breadcrumb.</summary>
    public static readonly DependencyProperty TabLabelProperty = DependencyProperty.RegisterAttached(
        "TabLabel", typeof(string), typeof(CardSearch), new PropertyMetadata(string.Empty));

    public static string GetTabLabel(DependencyObject d) => (string)d.GetValue(TabLabelProperty);
    public static void SetTabLabel(DependencyObject d, string value) => d.SetValue(TabLabelProperty, value);

    /// <summary>On the host: runs with a section's <c>Tab</c> to show that tab. A page already on its
    /// "All" tab leaves it there, since the card is on screen.</summary>
    public static readonly DependencyProperty GoToProperty = DependencyProperty.RegisterAttached(
        "GoTo", typeof(ICommand), typeof(CardSearch), new PropertyMetadata(null));

    public static ICommand? GetGoTo(DependencyObject d) => (ICommand?)d.GetValue(GoToProperty);
    public static void SetGoTo(DependencyObject d, ICommand? value) => d.SetValue(GoToProperty, value);

    private static readonly DependencyProperty ReapplyPendingProperty = DependencyProperty.RegisterAttached(
        "ReapplyPending", typeof(bool), typeof(CardSearch), new PropertyMetadata(false));

    private static void ScheduleReapply(Panel host)
    {
        if ((bool)host.GetValue(ReapplyPendingProperty)) return;
        host.SetValue(ReapplyPendingProperty, true);
        host.Dispatcher.InvokeAsync(() =>
        {
            host.SetValue(ReapplyPendingProperty, false);
            Apply(host, GetQuery(host));
        }, DispatcherPriority.DataBind);
    }

    /// <summary>Marks the query's words in the chosen card or row. Nothing is hidden.</summary>
    internal static void Apply(Panel host, string? query) =>
        SearchHighlight.Refresh(host, SplitTerms(query));

    /// <summary>The most cards one page gives a search; more than its group lists (GlobalSearch.MaxPerGroup).</summary>
    internal const int MaxHits = 12;

    /// <summary>
    /// Every card on every tab that matches, best first: a title with all the words, then a title with
    /// some, then the rest in page order. A card its own rule has hidden (a setting for hardware this PC
    /// lacks) isn't offered.
    /// </summary>
    internal static List<CardHit> Find(Panel host, string? query) => Find(host, query, out _);

    /// <param name="total">How many cards matched, of which the first <see cref="MaxHits"/> are returned.</param>
    internal static List<CardHit> Find(Panel host, string? query, out int total)
    {
        string[] terms = SplitTerms(query);
        var scored = new List<(int Rank, CardHit Hit)>();
        total = 0;
        if (terms.Length == 0) return [];

        Gather(host, terms, scored);

        total = scored.Count;
        return scored.OrderBy(s => s.Rank).Select(s => s.Hit).Take(MaxHits).ToList();
    }

    private static void Gather(Panel host, string[] terms, List<(int Rank, CardHit Hit)> scored)
    {
        foreach (var (card, tab, tabLabel) in ShownCards(host))
            Consider(host, card, tab, tabLabel, terms, scored);
    }

    /// <summary>Every card the page shows (not its headers), with its section's tab.</summary>
    private static IEnumerable<(UIElement Card, object? Tab, string TabLabel)> ShownCards(Panel host)
    {
        foreach (Panel section in host.Children.OfType<Panel>())
        {
            object? tab = GetTab(section);
            string tabLabel = GetTabLabel(section);
            foreach (UIElement card in section.Children)
                if (!GetIsHeader(card) && card.Visibility == Visibility.Visible) yield return (card, tab, tabLabel);
        }
    }

    private static void Consider(Panel host, UIElement card, object? tab, string tabLabel, string[] terms, List<(int Rank, CardHit Hit)> scored)
    {
        var pieces = new List<string>();
        Collect(card, pieces.Add);
        if (!Matches(string.Join(' ', pieces) + " " + tabLabel, terms)) return;

        string title = TitleOf(card, pieces);
        if (title.Length == 0) title = tabLabel;
        // The title first; then a card with a line that is the words ("Open Folder", a button), has them in order, or has
        // them all, over words scattered across a card; then a title with one of them.
        string phrase = string.Join(' ', terms);
        int rank = Matches(title, terms) ? 0
            : pieces.Any(p => p.Trim().Equals(phrase, StringComparison.OrdinalIgnoreCase)) ? 1
            : pieces.Any(p => p.Contains(phrase, StringComparison.OrdinalIgnoreCase)) ? 2
            : pieces.Any(p => Matches(p, terms)) ? 3
            : terms.Any(t => title.Contains(t, StringComparison.OrdinalIgnoreCase)) ? 4 : 5;
        scored.Add((rank, new CardHit(card, host, tab, tabLabel, title, SnippetOf(pieces, title, terms))));
    }

    /// <summary>A card's name: the first readable label in it, which every card leads with.</summary>
    private static string TitleOf(UIElement card, List<string> pieces)
    {
        // An icon-font glyph is one character; a title is a word. A card that opens with a sentence has no
        // heading of its own, and the sentence is its snippet, so the tab names it instead.
        foreach (string piece in pieces)
        {
            string text = piece.Trim();
            if (text.Length > 2) return text.Length <= MaxTitle ? text : string.Empty;
        }
        return string.Empty;
    }

    private const int MaxTitle = 60;

    /// <summary>The first line, other than the title, that holds one of the words - shortened around the match.</summary>
    private static string SnippetOf(List<string> pieces, string title, string[] terms)
    {
        // A line with every word first ("Open Folder" over "Open Log"), the words as typed before words apart ("Windows Game
        // Mode" over "Windowed Games (DirectFlip Model)"); else the first with one.
        foreach (string piece in pieces.Where(p => Matches(p, terms)).OrderBy(p => LineRank(p, terms)).Concat(pieces))
        {
            string text = piece.Trim();
            if (text.Length == 0 || text == title) continue;
            int at = terms.Select(t => text.IndexOf(AsFound(text, t), StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();
            if (at < 0) continue;
            const int Max = 110;
            if (text.Length <= Max) return text;
            int start = Math.Max(0, at - 40);
            int length = Math.Min(Max, text.Length - start);
            return (start > 0 ? "\u2026" : "") + text.Substring(start, length).Trim() + (start + length < text.Length ? "\u2026" : "");
        }
        return string.Empty;
    }

    /// <summary>How closely one line says the words: 0 is the line itself, 1 has them as typed, 2 has them apart, 3 lacks one.</summary>
    internal static int LineRank(string line, string[] terms)
    {
        string phrase = string.Join(' ', terms);
        string text = line.Trim();
        return text.Equals(phrase, StringComparison.OrdinalIgnoreCase) ? 0
            : text.Contains(phrase, StringComparison.OrdinalIgnoreCase) ? 1
            : Matches(text, terms) ? 2 : 3;
    }

    internal static string[] SplitTerms(string? query) =>
        string.IsNullOrWhiteSpace(query) ? [] : query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// A plural typed finds the word as the page writes it: "logs" finds "Diagnostic Logging" and "Reading the log". Only in
    /// matching: the words as typed still rank first ("windows game mode" is Windows Game Mode, not Windowed Games).
    /// </summary>
    private static string Singular(string term) =>
        term.Length >= 4 && term.EndsWith('s') && !term.EndsWith("ss", StringComparison.OrdinalIgnoreCase)
            && !term.Equals("news", StringComparison.OrdinalIgnoreCase) ? term[..^1] : term;

    /// <summary>A typed word as this text has it: itself, else its singular ("logs" is "log" in "Reading the log").</summary>
    /// Punctuation and spaces between words don't matter, as in every search box: "autohdr" and "auto-hdr" are "Auto HDR".
    internal static string AsFound(string text, string term) => Find(text, term) ?? term;

    internal static bool Matches(string text, IReadOnlyCollection<string> terms) => terms.All(term => Find(text, term) != null);

    /// <summary>The words of the text that a typed word is, as the text writes them; null when it isn't there.</summary>
    private static string? Find(string text, string term)
    {
        if (text.Contains(term, StringComparison.OrdinalIgnoreCase)) return term;
        if (Singular(term) is { } one && one.Length < term.Length && text.Contains(one, StringComparison.OrdinalIgnoreCase)) return one;
        string typed = Services.Ask.AskText.Clean(term);
        if (typed.Length == 0) return null;
        // Only its own punctuation or accents were in the way ("hdr's").
        if (!typed.Equals(term, StringComparison.OrdinalIgnoreCase) && text.Contains(typed, StringComparison.OrdinalIgnoreCase)) return typed;
        return RunTogether(text, typed.Replace(" ", string.Empty).Replace("'", string.Empty));
    }

    /// <summary>
    /// Whole words in a row, one character apart, that spell what was typed run together: "vcache" is "V-Cache". Four letters
    /// or more, so a short word isn't made of any two; never across the end of a sentence.
    /// </summary>
    private static string? RunTogether(string text, string typed)
    {
        if (typed.Length < 4) return null;
        for (int start = 0; start < text.Length; start++)
        {
            if (!char.IsLetterOrDigit(text[start]) || (start > 0 && char.IsLetterOrDigit(text[start - 1]))) continue;
            int at = start, matched = 0;
            while (at < text.Length && matched < typed.Length)
            {
                if (char.ToLowerInvariant(text[at]) == typed[matched]) { at++; matched++; }
                else if (matched > 0 && !char.IsLetterOrDigit(text[at]) && char.IsLetterOrDigit(text[at - 1])) at++;
                else break;
            }
            if (matched == typed.Length && (at == text.Length || !char.IsLetterOrDigit(text[at]))) return text[start..at];
        }
        return null;
    }

    /// <summary>
    /// Exposed for tests: everything a person can read in an element, as the search reads it: TextBlock text, string content and headers (check
    /// boxes, buttons, radio buttons), and string tooltips. Walks the logical tree, so collapsed rows
    /// count too. What's typed into a TextBox isn't included - an API key shouldn't match a search.
    /// </summary>
    internal static string CollectText(DependencyObject root)
    {
        var text = new StringBuilder();
        Collect(root, piece => text.Append(piece).Append(' '));
        return text.ToString();
    }

    private static void Collect(object node, Action<string> add)
    {
        if (node is string s)
        {
            add(s);
            return;
        }
        if (node is TextBlock block)
        {
            // Its words once, as TextOf reads them: its runs are its logical children, and walking them would add Learn more.
            if (TextOf(block) is { Length: > 0 } words) add(words);
            if (block.ToolTip is string blockTip) add(blockTip);
            return;
        }
        if (node is HeaderedContentControl { Header: string header }) add(header);
        // A control's own name, as a screen reader and Smart Search read it ("How often to back up", "Find Steam games"),
        // where the page shows only a value or a logo.
        if (node is Control and not TextBox && System.Windows.Automation.AutomationProperties.GetName((Control)node) is { Length: > 0 } name) add(name);

        // A feature tile's words are its own properties, drawn by its template (its name was read just above).
        if (node is FeatureTile feature)
        {
            add(feature.Description);
            if (feature.Pill.Length > 0) add(feature.Pill);
        }

        // A tooltip is read after what its element shows, so a card's title and the line that matched are
        // visible text and never a tooltip that happens to sit on the first control.
        string? tip = (node as FrameworkElement)?.ToolTip as string;
        if (node is TextBox)
        {
            if (tip != null) add(tip);
            return;
        }

        // Rows generated from an ItemsSource (About's help topics) aren't logical children, so read
        // what those rows show instead. A list that hasn't generated a row - a dropdown never opened,
        // a list never on screen - still offers its plain text items.
        if (node is ItemsControl { ItemsSource: not null } list)
        {
            foreach (object item in list.Items)
            {
                if (list.ItemContainerGenerator.ContainerFromItem(item) is DependencyObject row)
                    CollectShown(row, add);
                else if (item is string itemText)
                    add(itemText);
                else
                    CollectUnbuilt(list, item, add);
            }
            if (tip != null) add(tip);
            return;
        }

        if (node is DependencyObject d)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(d))
                Collect(child, add);
        }
        if (tip != null) add(tip);
    }

    /// <summary>
    /// A row WPF hasn't built yet (its tab never shown): its own template, made off screen with the row's data, read the
    /// same way. So a list's rows are searchable before anyone has opened their tab, in the words the row shows.
    /// </summary>
    private static void CollectUnbuilt(ItemsControl list, object item, Action<string> add)
    {
        var template = list.ItemTemplate
            ?? list.ItemTemplateSelector?.SelectTemplate(item, list)
            ?? list.TryFindResource(new DataTemplateKey(item.GetType())) as DataTemplate;
        if (template == null) return;
        if (!UnbuiltWords.TryGetValue(item, out var words))
        {
            // Laid out on its own, never shown: a ContentPresenter applies the template with the row as its data, as the list would.
            var made = new ContentPresenter { Content = item, ContentTemplate = template };
            made.Measure(new Size(800, double.PositiveInfinity));
            var list2 = new List<string>();
            CollectShown(made, list2.Add);
            // Its bindings let go of the row now, not whenever it is collected: until then they would still follow the
            // row's changes, and a row read again after one (ForgetUnbuilt) would have one more of them listening.
            made.Content = null;
            made.ContentTemplate = null;
            words = list2.ToArray();
            UnbuiltWords.AddOrUpdate(item, words);
            // Read again once the row's data changes (a tweak's OPTIMAL / NOT APPLIED badge), so search never finds what a
            // row used to say. One handler per row; a static one, so the row keeps nothing alive.
            if (item is System.ComponentModel.INotifyPropertyChanged changing)
            {
                changing.PropertyChanged -= ForgetUnbuilt;
                changing.PropertyChanged += ForgetUnbuilt;
            }
        }
        foreach (string word in words) add(word);
    }

    /// <summary>
    /// An unbuilt row's words, made once per row and made again after the row's data changes (<see cref="ForgetUnbuilt"/>);
    /// a list read again (System's tweaks) brings new rows. Dropped with the row.
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, string[]> UnbuiltWords = new();

    private static void ForgetUnbuilt(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender != null) UnbuiltWords.Remove(sender);
    }

    /// <summary>
    /// What a TextBlock shows: its Text, or, built of runs, the runs' words (a tweak's description, which ends in a Learn
    /// more link). Learn more itself is left out, so every tweak doesn't match "more" and no snippet ends in it.
    /// </summary>
    internal static string TextOf(TextBlock block) =>
        block.Inlines.Count == 0 ? block.Text : string.Concat(block.Inlines.Select(InlineText)).Trim();

    private static string InlineText(System.Windows.Documents.Inline inline) => inline switch
    {
        System.Windows.Documents.Run run => run.Text,
        System.Windows.Documents.Hyperlink link when string.Concat(link.Inlines.Select(InlineText)).Replace('\u00A0', ' ').Trim() == "Learn more" => string.Empty,
        System.Windows.Documents.Span span => string.Concat(span.Inlines.Select(InlineText)),
        System.Windows.Documents.LineBreak => " ",
        _ => string.Empty,
    };

    private static void CollectShown(DependencyObject node, Action<string> add)
    {
        if (node is TextBox) return;
        if (node is TextBlock block && TextOf(block) is { Length: > 0 } words) add(words);
        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
            CollectShown(VisualTreeHelper.GetChild(node, i), add);
    }

    /// <summary>Every card a page shows, with its tab and heading: what Smart Search reads a page's settings from.</summary>
    internal static IEnumerable<(UIElement Card, object? Tab, string TabLabel, string Title)> Cards(Panel host)
    {
        foreach (var (card, tab, tabLabel) in ShownCards(host))
        {
            var pieces = new List<string>();
            Collect(card, pieces.Add);
            string title = TitleOf(card, pieces);
            yield return (card, tab, tabLabel, title.Length > 0 ? title : tabLabel);
        }
    }

    /// <summary>
    /// Shows one control on its page, as a link to a setting does: its tab, scrolled to, outlined. For Ask's
    /// commands, which name a single setting rather than a card.
    /// </summary>
    internal static void GoToElement(Panel host, object? tab, FrameworkElement target) =>
        GoToElement(host, tab, () => target);

    /// <summary>
    /// As <see cref="GoToElement(Panel, object?, FrameworkElement)"/>, for a control the tab builds as it is shown (a list's
    /// row): found once it exists.
    /// </summary>
    internal static void GoToElement(Panel host, object? tab, Func<FrameworkElement?> find)
    {
        if (GetGoTo(host) is { } command && command.CanExecute(tab)) command.Execute(tab);
        WhenShown(host, find, target =>
        {
            ScrollTo(host, target);
            Outline(host, target);
            EndAtNextInput(host);
        });
    }

    /// <summary>How long a link waits for what it shows to be on screen: a tab building its rows, a card shown once its data is read.</summary>
    internal static readonly TimeSpan ShowWait = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Runs <paramref name="show"/> once <paramref name="find"/> gives an element that is on screen: at once when it is, else
    /// as the page lays out, up to <see cref="ShowWait"/>. A link never outlines what isn't there yet; one still not on
    /// screen by then is logged, not shown. The newest link wins: one still waiting when another is opened gives up, so
    /// it never switches a tab or replaces an outline after you have moved on.
    /// </summary>
    internal static void WhenShown(Panel host, Func<FrameworkElement?> find, Action<FrameworkElement> show)
    {
        var deadline = DateTime.UtcNow + ShowWait;
        int link = ++_newestLink;
        // Looked for again every RetryEvery, not on every idle moment: a setting that never shows would otherwise lay the
        // page out again and again for the whole wait, keeping the app busy.
        var retry = new DispatcherTimer(DispatcherPriority.Background, host.Dispatcher) { Interval = RetryEvery };
        retry.Tick += (_, _) => { retry.Stop(); Try(); };
        void Try()
        {
            if (link != _newestLink) return;
            host.UpdateLayout();
            var target = find();
            if (target is { IsVisible: true }) { show(target); return; }
            if (DateTime.UtcNow < deadline) { retry.Start(); return; }
            TrayTrigger.Services.LoggingService.Warn("Search", $"What a link shows wasn't on screen after {ShowWait.TotalSeconds:0} s" + (target == null ? " (not found)." : " (hidden)."));
        }
        host.Dispatcher.InvokeAsync(Try, DispatcherPriority.Loaded);
    }

    /// <summary>How often <see cref="WhenShown"/> looks again while what it shows isn't on screen yet.</summary>
    internal static readonly TimeSpan RetryEvery = TimeSpan.FromMilliseconds(40);

    /// <summary>The newest <see cref="WhenShown"/>; an older one still waiting gives up.</summary>
    private static int _newestLink;

    /// <summary>Whether a list in the card has rows WPF hasn't built yet.</summary>
    private static bool HasUnbuiltRows(DependencyObject card)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(card))
        {
            if (child is ItemsControl { HasItems: true } list and not ComboBox && list.IsVisible && list.ItemContainerGenerator.ContainerFromIndex(0) == null) return true;
            if (child is DependencyObject d && HasUnbuiltRows(d)) return true;
        }
        return false;
    }

    private static void ScrollTo(Panel host, FrameworkElement target)
    {
        if (host.Parent is ScrollViewer viewer && viewer.ViewportHeight > 0 && target.IsVisible)
        {
            double y = target.TranslatePoint(new Point(0, 0), viewer).Y;
            viewer.ScrollToVerticalOffset(Math.Max(0, viewer.VerticalOffset + y - viewer.ViewportHeight * 0.15));
        }
    }

    /// <summary>
    /// Shows a hit: the host's tab command, then - once the new tab has a layout - the matched row (or
    /// the card, when it has no rows) scrolled to about a sixth of the way down and outlined. The outline
    /// stays while the search does: a new query, or the next result, replaces it.
    /// </summary>
    internal static void GoTo(CardHit hit)
    {
        Panel host = hit.Host;
        if (GetGoTo(host) is { } command && command.CanExecute(hit.Tab)) command.Execute(hit.Tab);

        // Once the card is on screen with its rows built: a row picked before the tab built its list would be the card.
        WhenShown(host, () => hit.Card.IsVisible && !HasUnbuiltRows(hit.Card) ? RowOf(hit.Card, SplitTerms(GetQuery(host))) : null, target =>
        {
            ScrollTo(host, target);
            Outline(host, target);
            host.SetValue(HighlightRootProperty, target);
            Apply(host, GetQuery(host));
            // Shown by a link or by Ask, with no search typed, nothing else would end it.
            if (string.IsNullOrWhiteSpace(GetQuery(host))) EndAtNextInput(host);
        });
    }

    /// <summary>
    /// An outline shown without a search (a link, Ask) goes at the next click or key press in the window, as
    /// Edit Game's does (<see cref="FieldHighlight"/>); a search's stays while its words are in the box.
    /// </summary>
    private static void EndAtNextInput(Panel host)
    {
        if (Window.GetWindow(host) is not { } window || host.GetValue(OutlineProperty) is not Adorner shown) return;
        void End(object? sender, InputEventArgs e)
        {
            window.PreviewMouseDown -= End;
            window.PreviewKeyDown -= End;
            if (ReferenceEquals(host.GetValue(OutlineProperty), shown)) ClearOutline(host);
        }
        window.PreviewMouseDown += End;
        window.PreviewKeyDown += End;
    }

    /// <summary>
    /// What to outline for a card: the list row holding the first match (a tweak among six), else the card
    /// itself. A big card outlined whole doesn't say where to look.
    /// </summary>
    internal static FrameworkElement? RowOf(UIElement card, string[] terms)
    {
        if (card is not FrameworkElement fallback) return null;
        // The row with the most of the words ("Windows Defender Exclusion for Game Files", not the first row that says
        // "game"); the first of equals. Words outside any row (the card's own title) leave the card itself.
        var found = new List<(FrameworkElement? Row, HashSet<string> Terms, int Rank)>();
        foreach (TextBlock block in SearchHighlight.VisibleTextBlocks(card))
        {
            string words = TextOf(block);
            var hit = terms.Where(t => words.Contains(AsFound(words, t), StringComparison.OrdinalIgnoreCase)).ToList();
            if (hit.Count == 0) continue;
            FrameworkElement? row = null;
            for (DependencyObject? up = block; up != null && up != card; up = VisualTreeHelper.GetParent(up))
                if (up is FrameworkElement r && ItemsControl.ItemsControlFromItemContainer(r) != null) { row = r; break; }
            int rank = LineRank(words, terms);
            int at = found.FindIndex(f => ReferenceEquals(f.Row, row));
            if (at < 0) found.Add((row, new HashSet<string>(hit, StringComparer.OrdinalIgnoreCase), rank));
            else
            {
                found[at].Terms.UnionWith(hit);
                if (rank < found[at].Rank) found[at] = found[at] with { Rank = rank };
            }
        }
        if (found.Count == 0) return fallback;
        // Of rows with as many words, the one that says them as typed ("Enable HDR", not "Enable Auto HDR").
        var best = found.OrderByDescending(f => f.Terms.Count).ThenBy(f => f.Rank).First();
        return best.Row ?? fallback;
    }

    /// <summary>On the host: the card or row whose words are marked. Null (no result chosen) marks nothing.</summary>
    internal static readonly DependencyProperty HighlightRootProperty = DependencyProperty.RegisterAttached(
        "HighlightRoot", typeof(FrameworkElement), typeof(CardSearch), new PropertyMetadata(null));

    internal static FrameworkElement? GetHighlightRoot(DependencyObject d) => (FrameworkElement?)d.GetValue(HighlightRootProperty);

    private static readonly DependencyProperty OutlineProperty = DependencyProperty.RegisterAttached(
        "Outline", typeof(Adorner), typeof(CardSearch), new PropertyMetadata(null));

    internal static void ClearOutline(DependencyObject host)
    {
        if (host.GetValue(OutlineProperty) is not Adorner old) return;
        (old as OutlineAdorner)?.Detach();
        (VisualTreeHelper.GetParent(old) as AdornerLayer)?.Remove(old);
        host.ClearValue(OutlineProperty);
    }

    /// <summary>The control outlined on the host now, if any: for dev checks that a link landed.</summary>
    internal static FrameworkElement? Outlined(DependencyObject host) => (host.GetValue(OutlineProperty) as Adorner)?.AdornedElement as FrameworkElement;

    internal static void Outline(DependencyObject host, FrameworkElement target)
    {
        ClearOutline(host);
        if (AdornerLayer.GetAdornerLayer(target) is not { } layer) return;
        var adorner = new OutlineAdorner(target);
        layer.Add(adorner);
        host.SetValue(OutlineProperty, adorner);
    }

    private sealed class OutlineAdorner : Adorner
    {
        private const double SideRoom = 8, EdgeRoom = 5;
        private readonly ScrollViewer? _viewer;
        private readonly FrameworkElement? _port;

        public OutlineAdorner(FrameworkElement target) : base(target)
        {
            IsHitTestVisible = false;
            for (DependencyObject? up = VisualTreeHelper.GetParent(target); up != null; up = VisualTreeHelper.GetParent(up))
            {
                if (up is not ScrollViewer viewer) continue;
                _viewer = viewer;
                _port = viewer.Template?.FindName("PART_ScrollContentPresenter", viewer) as FrameworkElement ?? viewer;
                viewer.ScrollChanged += OnScrolled;
                break;
            }
            // A row rebuilt under the search (System's Refresh) takes its outline with it, rather than
            // leaving a box drawn where it was.
            target.Unloaded += OnTargetUnloaded;
        }

        public void Detach()
        {
            if (_viewer != null) _viewer.ScrollChanged -= OnScrolled;
            if (AdornedElement is FrameworkElement target) target.Unloaded -= OnTargetUnloaded;
        }

        private void OnTargetUnloaded(object sender, RoutedEventArgs e)
        {
            Detach();
            (VisualTreeHelper.GetParent(this) as AdornerLayer)?.Remove(this);
        }

        private void OnScrolled(object sender, ScrollChangedEventArgs e) => InvalidateVisual();

        protected override void OnRender(DrawingContext drawingContext)
        {
            // The theme's accent, drawn a little outside the row so it clears the text - but never past
            // the scroll area's edge, where the page would cut it off: a card against the left or top
            // gets the room it has, not the room it would like.
            var pen = new Pen(TrayTrigger.Services.AppPalette.Brush("BrushAccent"), 1.5);
            Size size = AdornedElement.RenderSize;
            double left = SideRoom, right = SideRoom, top = EdgeRoom, bottom = EdgeRoom;
            if (_port != null && AdornedElement.IsDescendantOf(_port))
            {
                Point at = AdornedElement.TranslatePoint(new Point(0, 0), _port);
                left = Math.Clamp(at.X, 0, SideRoom);
                top = Math.Clamp(at.Y, 0, EdgeRoom);
                right = Math.Clamp(_port.ActualWidth - (at.X + size.Width), 0, SideRoom);
                bottom = Math.Clamp(_port.ActualHeight - (at.Y + size.Height), 0, EdgeRoom);
            }
            // Half the pen's width stays inside the clip too.
            drawingContext.DrawRoundedRectangle(null, pen,
                new Rect(-left + 1, -top + 1, size.Width + left + right - 2, size.Height + top + bottom - 2), 8, 8);
        }
    }
}
