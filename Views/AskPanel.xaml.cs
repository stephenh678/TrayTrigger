using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Services.Ask;

namespace TrayTrigger.Views;

/// <summary>
/// Smart Search's panel: a box at the bottom, what it offers for the words above it, and the replies so far
/// in a thread. Enter runs the top line; a line that changes a game or Windows shows its card first and runs on
/// a second Enter (or its button). What lines there are, and what they do, is <see cref="AskEngine"/>'s; the
/// window gives the engine its <see cref="IAskHost"/> and is told when the panel opens (<see cref="Opening"/>)
/// to say what "this game" is.
/// </summary>
public partial class AskPanel : UserControl
{
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private List<(AskItem Item, Button Row)> _rows = [];
    private int _selected;
    private IInputElement? _previousFocus;
    private (AskItem Item, Border Card)? _pending;
    /// <summary>What the last reply offered ("Check now"): Enter in an empty box, or "yes", takes it.</summary>
    private AskButton? _offer;
    /// <summary>
    /// The most of Smart Search's own lines listed while typing: a few to choose from. What Search everything finds is
    /// listed after them as it lists it, with its own caps per group, and the list scrolls.
    /// </summary>
    private const int MaxLines = 5;
    /// <summary>The list shows the recent picks (the box is empty): none is chosen until ↓, so Enter keeps its own jobs.</summary>
    private bool _recentShown;
    /// <summary>Something was asked since the panel started or was cleared: the conversation has the room, not Recent.</summary>
    private bool _asked;
    /// <summary>The result whose right-click menu is open.</summary>
    private GlobalHit? _menuHit;
    /// <summary>The filter chip chosen (Games, Tools, Settings, Help): only its lines are listed. Null is All.</summary>
    private string? _group;

    internal AskEngine? Engine { get; set; }
    internal AppSettings? Settings { get; set; }
    /// <summary>Called as the panel opens: the window updates the engine's context (this game, the page).</summary>
    internal Action? Opening { get; set; }
    /// <summary>Saves the settings after a use count or a learned wording changed.</summary>
    internal Action? SaveSettings { get; set; }
    /// <summary>The panel has closed.</summary>
    internal Action? Closed { get; set; }
    /// <summary>A wording Ask had no line for, when keeping that list is on.</summary>
    internal Action<string>? Missed { get; set; }
    /// <summary>Search everything's recent picks, as lines, for an empty box (none while that list is off).</summary>
    internal Func<IReadOnlyList<AskItem>>? Recent { get; set; }
    /// <summary>Empties the recent picks (Clear Recent).</summary>
    internal Action? ClearRecent { get; set; }
    /// <summary>A command was chosen from a result's right-click menu: kept as a recent pick, as Search everything does.</summary>
    internal Action<GlobalHit>? Acted { get; set; }
    /// <summary>Takes one result off the recent list (its x, or Delete), as in Search everything.</summary>
    internal Action<GlobalHit>? Forget { get; set; }
    /// <summary>While Smart Search's models load: what shows in place of lines ("Getting ready..."). Null once they are ready: Smart Search never answers without them.</summary>
    internal Func<string?>? NotReady { get; set; }
    /// <summary>The words with a typo fixed, or null when none needed fixing.</summary>
    internal Func<string, string?>? Spell { get; set; }
    /// <summary>Words searched as typed after "Search for …": not fixed again until they change.</summary>
    private string? _asTyped;
    /// <summary>The words the lines on screen are for: as typed, or with a typo fixed. What a pick of one is learned for, since they are what Ask is given next time.</summary>
    private string? _linesFor;

    public AskPanel()
    {
        InitializeComponent();
        _drawer = new SearchDrawer(this, Sheet, SlideIn, Scrim, "Resize Smart Search", () => Settings, () => SaveSettings);
        Thread.PreviewKeyDown += OnThreadKeyDown;
        // Back to the panel after changing something elsewhere (the window, the tray), its setting cards read it again.
        IsKeyboardFocusWithinChanged += (_, e) => { if (e.NewValue is true && IsOpen) ReadSwitchesAgain(); };
        // Typing while on a link goes on in the box.
        Thread.PreviewTextInput += (_, e) =>
        {
            if (!IsThreadStop(Keyboard.FocusedElement) || e.Text.Length == 0) return;
            Box.Focus();
            Box.Text += e.Text;
            Box.CaretIndex = Box.Text.Length;
            e.Handled = true;
        };
        _typing.Tick += (_, _) => { _typing.Stop(); Refresh(); };
        Unloaded += (_, _) => _typing.Stop();
        SearchDrawer.FillKeys(KeysHint, ("↑↓", "Choose"), ("Enter", "Ask"), ("Tab", "Complete"), ("Esc", "Close"));
        foreach (string key in new[] { "GameResultMenu", "ToolResultMenu" })
        {
            var menu = (ContextMenu)Resources[key];
            // A command on the menu closes the panel first, as choosing a line does: the dialog or page it opens gets the keyboard.
            menu.AddHandler(MenuItem.ClickEvent, new RoutedEventHandler(OnResultMenuClick));
            menu.Closed += (_, _) => { if (IsOpen) Box.Focus(); };
        }
    }

    private void OnResultMenuClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not MenuItem { Command: not null }) return;
        if (_menuHit is { } hit) Acted?.Invoke(hit);
        _menuHit = null;
        Close(restoreFocus: false);
    }

    public bool IsOpen => _drawer.IsOpen;

    private readonly SearchDrawer _drawer;
    /// <summary>The reply the offer is in: Show More taken by Enter opens out that reply, as its link does.</summary>
    private Border? _offerCard;

    /// <summary>Opens the panel with the cursor in the box; with <paramref name="text"/>, that typed in it.</summary>
    public void Open(string? text = null)
    {
        if (!IsOpen)
        {
            _previousFocus = Keyboard.FocusedElement;
            _drawer.Open();
            _group = null;
        }
        Opening?.Invoke();
        ReadSwitchesAgain();
        ShowContext();
        if (Thread.Children.Count == 0) AddWelcome();
        Box.Text = text ?? string.Empty;
        Box.CaretIndex = Box.Text.Length;
        _typing.Stop();
        Refresh();
        Dispatcher.BeginInvoke(() => { Box.Focus(); Keyboard.Focus(Box); }, DispatcherPriority.Input);
    }

    /// <summary>Hides the panel. The thread is kept for the next time it opens in this run.</summary>
    public void Close(bool restoreFocus = true)
    {
        if (!IsOpen) return;
        IInputElement? previous = restoreFocus ? _previousFocus : null;
        _previousFocus = null;
        _drawer.Close(() => { if (previous == null || !previous.Focus()) SearchDrawer.FocusWindow(this); });
        _typing.Stop();
        Box.Text = string.Empty;
        // A card left waiting is greyed, as typing something new does: its buttons would otherwise look live and do nothing.
        CancelPending();
        _offer = null;
        Closed?.Invoke();
    }

    /// <summary>The cursor is in the box or on a reply's link or button, where Escape has its own steps before it closes the panel.</summary>
    public bool TakesEscape => Box.IsKeyboardFocused || (Keyboard.FocusedElement is { } on && IsThreadStop(on));

    /// <summary>The box takes the cursor again (Ctrl+K while it is open).</summary>
    public void FocusBox()
    {
        Box.Focus();
        Box.SelectAll();
    }

    /// <summary>For tests: the line Enter would choose, or -1 for none (the recent picks before ↓).</summary>
    internal int SelectedLine => _selected;

    /// <summary>For dev captures and tests: types the text and lists its lines now.</summary>
    internal void SetQuery(string text)
    {
        Box.Text = text;
        Box.CaretIndex = text.Length;
        _typing.Stop();
        Refresh();
    }

#if DEBUG
    /// <summary>For dev captures: presses the newest reply's button with this label, as a click does.</summary>
    internal void PressReplyButton(string label)
    {
        // A reply's buttons are links in a pill (Pill, LinkBlock).
        var link = AskPageReader.Descendants(this).OfType<TextBlock>().Where(t => t.IsVisible).SelectMany(t => t.Inlines.OfType<Hyperlink>())
            .LastOrDefault(h => new TextRange(h.ContentStart, h.ContentEnd).Text.StartsWith(label, StringComparison.Ordinal));
        if (link != null) { link.DoClick(); return; }
        // A game row in a reply is a button, named by its game.
        var row = AskPageReader.Descendants(Thread).OfType<Button>().Where(b => b.IsVisible)
            .LastOrDefault(b => AutomationProperties.GetName(b).StartsWith(label, StringComparison.Ordinal));
        row?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    /// <summary>For dev captures: ↑ from the empty box should land on the last reply's link, and ↓ from there come back.</summary>
    internal string DescribeLinkKeys()
    {
        SetQuery(string.Empty);
        Box.Focus();
        KeyEventArgs Press(IInputElement on, Key key) => new(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent, Source = on };
        OnBoxKeyDown(Box, Press(Box, Key.Up));
        static string Text(Hyperlink l) => string.Concat(l.Inlines.OfType<Run>().Select(r => r.Text));
        string up = Keyboard.FocusedElement is Hyperlink h ? "link '" + Text(h) + "'" : Keyboard.FocusedElement?.GetType().Name ?? "nothing";
        int links = Stops().OfType<Hyperlink>().Count();
        if (Keyboard.FocusedElement is Hyperlink) OnThreadKeyDown(Thread, Press((IInputElement)Keyboard.FocusedElement, Key.Down));
        string down = ReferenceEquals(Keyboard.FocusedElement, Box) ? "box" : Keyboard.FocusedElement?.GetType().Name ?? "nothing";
        string all = string.Join(" | ", Stops().OfType<Hyperlink>().Select(Text));
        return $"links={links} up→{up} down→{down} offer={_offer?.Label ?? "none"} [{all}]";
    }
#endif

    /// <summary>For dev captures: runs what Enter would.</summary>
    internal void PressEnter() => Enter();

    // --- the lines offered for the words ---

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        Ghost.Text = string.Empty;
        _typing.Stop();
        _typing.Start();
    }

    /// <summary>The lines for what's typed, worked out again: when the matching model finishes loading after the words were typed.</summary>
    internal void RefreshLines()
    {
        if (IsOpen && Box.Text.Trim().Length > 0) Refresh();
    }

    private void Refresh()
    {
        ResultsList.Children.Clear();
        _rows = [];
        _selected = 0;
        _recentShown = false;
        _linesFor = null;
        Ghost.Text = string.Empty;
        FilterChips.Visibility = Visibility.Collapsed;
        if (Engine == null) return;

        string text = Box.Text;
        if (text.Trim().Length == 0)
        {
            ShowRecent();
            return;
        }
        if (NotReady?.Invoke() is { } waiting)
        {
            ResultsScroll.Visibility = Visibility.Visible;
            ResultsList.Children.Add(Muted(waiting, new Thickness(10, 8, 10, 8)));
            return;
        }
        List<AskItem> items;
        int own = 0;
        // Smart Search's own lines, a few; then everything Search everything finds, in the order the engine put them.
        string? spelled = text.Trim() == _asTyped ? null : Spell?.Invoke(text);
        try
        {
            items = Engine.Ask(spelled ?? text).Where(i => i.Tier == AskTier.Find || own++ < MaxLines).ToList();
            // The fixed words find nothing: the words as typed, as before.
            if (spelled != null && items.Count == 0)
            {
                spelled = null;
                own = 0;
                items = Engine.Ask(text).Where(i => i.Tier == AskTier.Find || own++ < MaxLines).ToList();
            }
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, "listing lines");
            items = [];
        }
        _linesFor = (spelled ?? text).Trim();
        if (items.Count == 0)
        {
            ResultsScroll.Visibility = text.Trim().Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (text.Trim().Length > 0)
                ResultsList.Children.Add(Muted("Press Enter to ask.", new Thickness(10, 8, 10, 8)));
            return;
        }

        // The chips: All, then each section heading, with how many; a chosen one lists only the rows under it.
        _group = SearchDrawer.FillChips(FilterChips, items.Select(i => i.Group).ToList(), _group, picked =>
        {
            _group = picked;
            Refresh();
            Box.Focus();
        });
        if (_group != null) items = items.Where(i => i.Group == _group).ToList();

        ResultsScroll.Visibility = Visibility.Visible;
        if (spelled != null) ResultsList.Children.Add(SearchDrawer.SpellingNote(spelled, text, () =>
        {
            _asTyped = text.Trim();
            Refresh();
            Box.Focus();
        }));
        string? group = null;
        foreach (var item in items)
        {
            if (item.Group != group)
            {
                group = item.Group;
                ResultsList.Children.Add(SectionHeading(group, new Thickness(10, 6, 10, 2)));
            }
            var row = BuildRow(item);
            _rows.Add((item, row));
            ResultsList.Children.Add(row);
        }
        ResultsScroll.ScrollToTop();
        Paint();
        ShowGhost();
    }

    /// <summary>
    /// The box is empty: Search everything's recent picks, with Clear Recent, as it lists them. None is chosen until ↓,
    /// so Enter still takes a reply's offer or a waiting card, and ↑ still goes up into the replies.
    /// Only before anything is asked: after that the conversation has the room, and Clear brings Recent back.
    /// (The one place Smart Search differs from Search everything, which has no conversation.)
    /// </summary>
    private void ShowRecent()
    {
        if (_asked)
        {
            ResultsScroll.Visibility = Visibility.Collapsed;
            return;
        }
        IReadOnlyList<AskItem> recent;
        try { recent = Recent?.Invoke() ?? []; }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, "listing recent searches");
            recent = [];
        }
        if (recent.Count == 0)
        {
            ResultsScroll.Visibility = Visibility.Collapsed;
            return;
        }
        ResultsScroll.Visibility = Visibility.Visible;
        ResultsList.Children.Add(SectionHeading(recent[0].Group, new Thickness(10, 6, 10, 2)));
        foreach (var item in recent)
        {
            var row = BuildRow(item);
            if (item.Hit is GlobalHit hit && row.Content is DockPanel line)
                line.Children.Insert(0, RecentSearches.ForgetButton(item.Title, () => ForgetRecent(hit)));
            _rows.Add((item, row));
            ResultsList.Children.Add(row);
        }
        ResultsList.Children.Add(SearchDrawer.ClearRecentButton(() =>
        {
            ClearRecent?.Invoke();
            Refresh();
            Box.Focus();
        }));
        _recentShown = true;
        _selected = -1;
        ResultsScroll.ScrollToTop();
        Paint();
    }

    /// <summary>Takes one result off the recent list and lists the rest; after Delete, the next one is chosen.</summary>
    private void ForgetRecent(GlobalHit hit)
    {
        int at = _selected;
        Forget?.Invoke(hit);
        Refresh();
        if (at >= 0 && _rows.Count > 0) Select(Math.Min(at, _rows.Count - 1));
        Box.Focus();
    }

    /// <summary>The rest of the top line's wording, grey after what was typed, when the typing is its start.</summary>
    private void ShowGhost()
    {
        Ghost.Text = string.Empty;
        if (_rows.Count == 0) return;
        string typed = Box.Text;
        string phrase = _rows[0].Item.Phrase;
        if (typed.Length > 0 && phrase.Length > typed.Length && phrase.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            Ghost.Text = typed + phrase[typed.Length..];
    }

    private Button BuildRow(AskItem item)
    {
        var glyph = new TextBlock { Text = item.Glyph, Width = 22, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        glyph.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeSubhead");
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
        DockPanel.SetDock(glyph, Dock.Left);

        var tier = new TextBlock { Text = TierWord(item.Tier), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        tier.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        tier.SetResourceReference(TextBlock.ForegroundProperty, item.Tier == AskTier.Confirm ? "BrushWarning" : "BrushTextMuted");
        DockPanel.SetDock(tier, Dock.Right);

        var title = new TextBlock { Text = item.Title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 0, 0, 0) };
        title.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        title.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
        var words = new StackPanel();
        words.Children.Add(title);
        if (item.Detail.Length > 0)
        {
            var detail = Muted(item.Detail, new Thickness(6, 1, 0, 0));
            detail.TextTrimming = TextTrimming.CharacterEllipsis;
            detail.TextWrapping = TextWrapping.NoWrap;
            words.Children.Add(detail);
        }

        var line = new DockPanel { LastChildFill = true };
        line.Children.Add(glyph);
        line.Children.Add(tier);
        line.Children.Add(words);

        var button = new Button
        {
            Content = line,
            Template = (ControlTemplate)Resources["SearchRowTemplate"],
            Cursor = Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = Brushes.Transparent,
            FocusVisualStyle = null,
        };
        AutomationProperties.SetName(button, item.Detail.Length > 0 ? $"{item.Title}, {item.Detail}" : item.Title);
        button.Click += (_, _) => Choose(item);
        // A game or tool Search everything found: its right-click menu, the same as there.
        string? menu = item.Hit switch
        {
            GlobalHit { Kind: GlobalHitKind.Game or GlobalHitKind.Note, Target: ViewModels.GameCardViewModel } => "GameResultMenu",
            GlobalHit { Kind: GlobalHitKind.Tool, Target: ViewModels.ToolCardViewModel } => "ToolResultMenu",
            _ => null,
        };
        if (menu != null && item.Hit is GlobalHit hit)
        {
            button.DataContext = hit.Target;
            button.ContextMenu = (ContextMenu)Resources[menu];
            button.ContextMenuOpening += (_, _) =>
            {
                _menuHit = hit;
                int index = _rows.FindIndex(r => ReferenceEquals(r.Item, item));
                if (index >= 0) { _selected = index; Paint(); }
            };
        }
        return button;
    }

    /// <summary>What Enter does with the line, said beside it, so nothing that changes Windows is a surprise.</summary>
    private static string TierWord(AskTier tier) => tier switch
    {
        AskTier.Do => "Enter runs",
        AskTier.Confirm => "Asks first",
        AskTier.Open => "Shows it",
        AskTier.Answer => "Answer",
        AskTier.Go => "Opens",
        _ => string.Empty,
    };

    private void Paint() => SearchDrawer.Paint(_rows, _selected);

    private void Select(int index)
    {
        if (_rows.Count == 0) return;
        _selected = (index % _rows.Count + _rows.Count) % _rows.Count;
        Paint();
        _rows[_selected].Row.BringIntoView();
    }

    private void OnBoxKeyDown(object sender, KeyEventArgs e)
    {
        // A held Delete takes one recent pick off, not one after another.
        if (e.Key == Key.Delete && e.IsRepeat) return;
        // A held Enter chooses once: its repeat would say yes to the card it has just shown ("Remove DOOM?").
        if (e.Key == Key.Enter && e.IsRepeat)
        {
            e.Handled = true;
            return;
        }
        if (BoxKey(e.Key)) e.Handled = true;
    }

    /// <summary>What a key in the box does; true when it did something. Internal for tests.</summary>
    internal bool BoxKey(Key key)
    {
        switch (key)
        {
            case Key.Down: Select(_selected + 1); return true;
            // No line chosen (none, or the recent picks before ↓): ↑ goes up into the replies, to what Enter would take (Show More), else their last link.
            case Key.Up when _rows.Count == 0 || _selected < 0:
                var stops = Stops();
                return FocusStop(stops.OfType<Hyperlink>().LastOrDefault(l => _offer != null && ReferenceEquals(l.Tag, _offer)) ?? stops.LastOrDefault());
            case Key.Up: Select(_selected - 1); return true;
            case Key.Tab when Ghost.Text.Length > 0 && Keyboard.Modifiers == ModifierKeys.None:
                Box.Text = Ghost.Text + " ";
                Box.CaretIndex = Box.Text.Length;
                return true;
            // A recent pick chosen with ↓: Delete takes it off the list, as its x does.
            case Key.Delete when _recentShown && _selected >= 0 && _selected < _rows.Count && Box.Text.Length == 0:
                if (_rows[_selected].Item.Hit is GlobalHit gone) ForgetRecent(gone);
                return true;
            case Key.Enter: Enter(); return true;
            case Key.Escape:
                if (_pending != null) { CancelPending(); }
                else if (Box.Text.Length > 0) Box.Text = string.Empty;
                else Close();
                return true;
        }
        return false;
    }

    private void Enter()
    {
        if (_typing.IsEnabled) { _typing.Stop(); Refresh(); }
        // A recent pick chosen with ↓: that, before anything an empty box's Enter would otherwise take.
        if (_recentShown && _selected >= 0 && _selected < _rows.Count && Box.Text.Trim().Length == 0)
        {
            Choose(_rows[_selected].Item);
            return;
        }
        // A card waiting for its second Enter, and nothing new typed: go ahead.
        if (_pending is { } pending && Box.Text.Trim().Length == 0)
        {
            Confirmed(pending.Item, pending.Card);
            return;
        }
        string typed = Box.Text.Trim();
        // The models aren't ready: the line says so, and Enter waits for them.
        if (typed.Length > 0 && NotReady?.Invoke() != null)
        {
            Refresh();
            return;
        }
        // A yes to a card waiting for one: the same as its Enter. A search for "yes" would only cancel it.
        if (_pending is { } waiting && IsYes(typed) && !typed.StartsWith("check", StringComparison.OrdinalIgnoreCase))
        {
            AddAsked(typed);
            Box.Text = string.Empty;
            Confirmed(waiting.Item, waiting.Card);
            return;
        }
        // A no to a card or an offer waiting for an answer: let go, and said so. A search for "no" would open some page.
        if ((_pending != null || _offer != null) && IsNo(typed))
        {
            AddAsked(typed);
            Box.Text = string.Empty;
            CancelPending();
            _offer = null;
            AddReply(AskReply.Status("OK, nothing changed"));
            return;
        }
        // The last reply's offer: Enter on its own, or a yes.
        if (_offer is { } offer && (typed.Length == 0 || IsYes(typed)))
        {
            AddAsked(typed.Length > 0 ? typed : offer.Label);
            Box.Text = string.Empty;
            RunLink(offer, keepOpen: false, _offerCard);
            return;
        }
        // A yes with nothing offered: said so, rather than searched for ("yes" once found the Security card).
        if (_pending == null && IsYes(typed) && !typed.StartsWith("check", StringComparison.OrdinalIgnoreCase))
        {
            AddAsked(typed);
            Box.Text = string.Empty;
            AddReply(AskReply.Smart("There's nothing waiting for a yes")
                .Line("A yes takes the last reply's Enter action, such as Open Play Stats or Show Setting. That reply has none, so type what you'd like instead."));
            return;
        }
        if (typed.Length == 0) return;
        if (_rows.Count > 0) Choose(_rows[_selected].Item);
        else NotUnderstood(typed);
    }

    /// <summary>
    /// A line's title as a link in a sentence: without its state ("…: off") or a note in brackets, so
    /// "Show the NVIDIA DLSS overlays in games (asks for administrator permission): off" reads as the setting's name.
    /// </summary>
    internal static string ShortTitle(string title)
    {
        string t = System.Text.RegularExpressions.Regex.Replace(title, @":\s*(on|off|not set)$", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\s*\([^)]*\)", string.Empty).Trim();
        return t.Length > 0 ? t : title;
    }

    /// <summary>
    /// The top line is a guess: a near match, the matching model's suggestion, or a page whose name wasn't quite typed
    /// and wasn't asked for ("nvidia" is not "open NVIDIA DLSS"). A guess is offered, not done.
    /// </summary>
    internal static bool IsGuess(AskItem top, string typed)
    {
        if (top.Score < AskEngine.Confident || top.Group == "Did you mean") return true;
        if (top.Tier is not (AskTier.Go or AskTier.Open) || top.Score >= 0.95) return false;
        var words = typed.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return !words.Any(w => w is "open" or "show" or "go" or "goto" or "take" or "view" or "help");
    }

    private static readonly HashSet<string> Yeses = new(StringComparer.OrdinalIgnoreCase)
    {
        "yes", "y", "yeah", "yep", "yup", "sure", "ok", "okay", "please", "yes please", "do it", "go ahead", "go on", "check", "check now",
    };

    internal static bool IsYes(string typed) => Yeses.Contains(typed.Trim().TrimEnd('.', '!', '?').Trim());

    private static readonly HashSet<string> Noes = new(StringComparer.OrdinalIgnoreCase)
    {
        "no", "n", "nope", "nah", "no thanks", "no thank you", "cancel", "don't", "dont", "never mind", "nevermind",
    };

    internal static bool IsNo(string typed) => Noes.Contains(typed.Trim().TrimEnd('.', '!', '?').Trim());

    /// <summary>Nothing matched: said in the thread, as a person would, with where to go from there.</summary>
    private void NotUnderstood(string typed)
    {
        AddAsked(typed);
        Box.Text = string.Empty;
        if (Settings?.AskLearning == true) Missed?.Invoke(typed);
        var reply = AskReply.Smart("I don't know that one yet")
            .Line($"I couldn't match “{typed}” to anything in TrayTrigger. I know your games and tools, its settings and System's tweaks, your play time, this PC, and common problems. Try saying it another way.")
            .Button("What Can I Ask", () => AskExamples.Reply());
        AddReply(reply);
    }

    // --- running a line ---

    /// <param name="insteadOf">
    /// The words it was picked for, from a reply's "Also:" line: learned for it as picking a lower line
    /// is, and the pick shown as what was asked.
    /// </param>
    private void Choose(AskItem item, string? insteadOf = null)
    {
        if (Engine == null) return;
        string typed = insteadOf ?? Box.Text.Trim();
        // With a typo fixed, the words the line was found for: they are what Ask is given when the same is typed again.
        string meant = insteadOf ?? (typed.Length > 0 ? _linesFor : null) ?? typed;
        bool notTop = insteadOf != null || (_rows.Count > 1 && !ReferenceEquals(_rows[0].Item, item));
        // A card still waiting goes first: cancelling it clears what it would have learned, not what this pick will.
        CancelPending();
        Counted(item, meant, notTop);
        if (insteadOf != null) typed = ShortTitle(item.Title);

        if (item.Tier == AskTier.Find)
        {
            Close(restoreFocus: false);
            item.Run?.Invoke();
            return;
        }

        // Not sure what was meant (a near match, or the matching model's guess): the other lines are offered in the
        // reply, and a page isn't opened on a guess - it asks first.
        bool unsure = _rows.Count > 0 && ReferenceEquals(_rows[0].Item, item) && IsGuess(item, meant);
        var others = unsure ? _rows.Skip(1).Select(r => r.Item).Where(i => i.Key != item.Key).Take(2).ToList() : [];

        AddAsked(typed.Length > 0 ? typed : item.Title);
        Box.Text = string.Empty;

        // A Help topic answers here, so a guess at one is only an answer, not a page opened.
        if (unsure && item.Tier is AskTier.Go or AskTier.Open && item.Group != "Help")
        {
            // A guess at a page asks first; Enter opens it, as it would have. The grey line names the place, as the
            // app does: "Settings › General › Theme", "Library".
            Func<AskReply?> show = () => { var shown = Safe(item.Run); if (shown != null) Engine?.Remember(item, shown); return shown; };
            string where = item.Detail.Contains(" › ", StringComparison.Ordinal) ? $"{item.Detail} › {ShortTitle(item.Title)}" : item.Title;
            var ask = AskReply.Page(where, $"Do you mean {item.Title}?").Open(show);
            AddReply(Others(ask, others, meant));
            return;
        }

        if (item.Tier == AskTier.Confirm && item.Preview != null)
        {
            var card = Safe(item.Preview) ?? AskReply.Smart(item.Title);
            var shown = AddReply(card, confirm: item);
            _pending = (item, shown);
            return;
        }

        var reply = Safe(item.Run);
        if (reply == null) return;
        Engine.Remember(item, reply);
        AddReply(reply.ClosePanel ? reply : Others(reply, others, meant));
        ShowContext();
        if (reply.ClosePanel) Close(restoreFocus: reply.RestoreFocus);
    }

    /// <summary>The other lines a guess could have been, on its "Also:" line, each saying what it is; each runs as if chosen.</summary>
    private AskReply Others(AskReply reply, List<AskItem> others, string typed)
    {
        var named = others.Select(o => (Item: o, Name: ShortTitle(o.Title))).GroupBy(o => o.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First());
        foreach (var (other, name) in named)
            reply.AlsoOffer(name, KindOf(other), () => { Dispatcher.BeginInvoke(() => Choose(other, insteadOf: typed)); return null; });
        return reply;
    }

    /// <summary>What a line is, said after it on an "Also:" line.</summary>
    internal static string KindOf(AskItem item) => item.Group switch
    {
        "Games" => "game",
        "Tools" => "tool",
        "Settings" => "setting",
        "Help" => "Help",
        "Pages" => "page",
        "Problems" => "problem",
        "Answers" => "answer",
        _ => item.Key.StartsWith("control|", StringComparison.Ordinal) ? "setting" : "command",
    };

    private void Confirmed(AskItem item, Border card)
    {
        _pending = null;
        card.IsEnabled = false;
        if (_learnOnConfirm is { } learn && ReferenceEquals(learn.Item, item))
        {
            if (Engine?.Learn(learn.Typed, item) == true) { _justLearned = learn.Typed; SaveSettings?.Invoke(); }
        }
        _learnOnConfirm = null;
        var reply = Safe(item.Run);
        if (reply == null) return;
        Engine?.Remember(item, reply);
        AddReply(reply);
        ShowContext();
        if (reply.ClosePanel) Close(restoreFocus: reply.RestoreFocus);
    }

    private void CancelPending()
    {
        if (_pending is not { } pending) return;
        _pending = null;
        _learnOnConfirm = null;
        pending.Card.IsEnabled = false;
        pending.Card.Opacity = 0.6;
    }

    /// <summary>The words a pick was just learned for: undoing that pick's change forgets them. Taken by the next reply.</summary>
    private string? _justLearned;

    /// <summary>A pick that shows a card first: its wording is learned only when the card is confirmed, never on Cancel.</summary>
    private (string Typed, AskItem Item)? _learnOnConfirm;

    /// <summary>Use counts and, when another line than the top one was picked, the wording learned for it.</summary>
    private void Counted(AskItem item, string typed, bool notTop)
    {
        if (Settings == null) return;
        if (item.Tier != AskTier.Find)
        {
            Settings.AskUseCounts.TryGetValue(item.Key, out int n);
            Settings.AskUseCounts[item.Key] = Math.Min(n + 1, 50);
        }
        // Picked below the top line, or taken from "Did you mean": the words meant this line. One that shows a card
        // first waits for the card's yes, so cancelling it teaches nothing.
        _justLearned = null;
        _learnOnConfirm = null;
        bool learn = (notTop || item.Group == "Did you mean") && Settings.AskLearning && typed.Length > 0 && item.Tier != AskTier.Find;
        if (learn && item.Tier == AskTier.Confirm && item.Preview != null) _learnOnConfirm = (typed, item);
        else if (learn && Engine?.Learn(typed, item) == true) _justLearned = typed;
        SaveSettings?.Invoke();
    }

    private static AskReply? Safe(Func<AskReply?>? run)
    {
        if (run == null) return null;
        try { return run(); }
        catch (Exception ex)
        {
            LoggingService.Error("Ask", $"A line failed: {ex.Message}", ex);
            return AskReply.Status("That didn't work. The log has the details.");
        }
    }

    // --- the thread ---

    private void AddWelcome()
    {
        // As every reply: the source, the answer as its title, a short body, one action. The examples are in What can I ask,
        // the one reply allowed links in its lines.
        var reply = AskReply.Smart("I can find things, change settings and answer questions")
            .Line("Type a game, a setting, a command or a question. Nothing you type leaves this PC.")
            .Button("What Can I Ask", () => { AskNow("what can I ask"); return null; }, stay: true);
        AddReply(reply, keepOpen: true);
        _offer = null;
    }

    /// <summary>A link in a note's line: the browser, or Explorer on the folder; never runs anything.</summary>
    private static readonly System.Windows.Input.ICommand OpenNoteLink = new TrayTrigger.ViewModels.RelayCommand(p =>
    {
        if (p is TrayTrigger.Services.NotePart part) TrayTrigger.Services.TaskLogging.LogFailures(TrayTrigger.Services.NoteLinks.OpenAsync(part), "Notes");
    });

    /// <summary>What ↑ and ↓ step through in the replies, top to bottom: each card's setting switch, then its links.</summary>
    private List<IInputElement> Stops()
    {
        var found = new List<IInputElement>();
        foreach (var card in Thread.Children.OfType<Border>().Where(c => c.IsEnabled && c.IsVisible))
        {
            foreach (var s in _switches)
                if (ReferenceEquals(s.Card, card) && s.Toggle.IsVisible && s.Toggle.IsEnabled) found.Add(s.Toggle);
            foreach (var block in AskPageReader.Descendants(card).OfType<TextBlock>().Where(b => b.IsVisible && b.IsEnabled))
                foreach (var link in block.Inlines.OfType<Hyperlink>())
                    if (link.IsEnabled) found.Add(link);
        }
        return found;
    }

    private bool IsThreadStop(IInputElement? element) =>
        element is Hyperlink || (element is CheckBox box && _switches.Any(s => ReferenceEquals(s.Toggle, box)));

    private bool FocusStop(IInputElement? stop)
    {
        switch (stop)
        {
            case Hyperlink link:
                (link.Parent as FrameworkElement)?.BringIntoView();
                return link.Focus();
            case CheckBox toggle:
                toggle.BringIntoView();
                return toggle.Focus();
            default:
                return false;
        }
    }

    /// <summary>
    /// On a reply's link or setting switch: ↑ ← and ↓ → step through them, past the last back to the box; Enter (A)
    /// follows the link or flips the switch; Esc (B) or typing goes back to the box.
    /// </summary>
    private void OnThreadKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is not { } focused || !IsThreadStop(focused)) return;
        // Held, it presses once.
        if (e.Key is Key.Enter or Key.Space && e.IsRepeat)
        {
            e.Handled = true;
            return;
        }
        var stops = Stops();
        int at = stops.IndexOf(focused);
        switch (e.Key)
        {
            case Key.Up or Key.Left:
                if (at > 0) FocusStop(stops[at - 1]);
                e.Handled = true;
                break;
            case Key.Down or Key.Right:
                if (at >= 0 && at < stops.Count - 1) FocusStop(stops[at + 1]);
                else Box.Focus();
                e.Handled = true;
                break;
            case Key.Enter or Key.Space when focused is Hyperlink link:
                link.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, link));
                e.Handled = true;
                break;
            // As a click: the switch turns, then its Click changes the setting.
            case Key.Enter or Key.Space when focused is CheckBox toggle:
                toggle.IsChecked = toggle.IsChecked != true;
                toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, toggle));
                e.Handled = true;
                break;
            case Key.Escape or Key.Tab:
                Box.Focus();
                e.Handled = true;
                break;
        }
    }

    /// <summary>Asks the words as if typed and sent.</summary>
    private void AskNow(string text)
    {
        SetQuery(text);
        Enter();
        Box.Focus();
    }

    private void AddAsked(string text)
    {
        _asked = true;
        var bubble = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(40, 8, 0, 4),
            Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
        };
        bubble.SetResourceReference(Border.BackgroundProperty, "BrushAccentWash");
        bubble.SetResourceReference(Border.CornerRadiusProperty, "RadiusControl");
        ((TextBlock)bubble.Child).SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
        ((TextBlock)bubble.Child).SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        Thread.Children.Add(bubble);
        ScrollDown();
    }

    /// <param name="confirm">A confirm card: its buttons go ahead or cancel.</param>
    /// <param name="keepOpen">A button that returns no reply leaves the panel open (it typed in the box).</param>
    /// <param name="learned">For a reply that came later: the words its pick was learned for.</param>
    /// <param name="older">It came later than a newer reply, which keeps its Undo and its place on screen.</param>
    private Border AddReply(AskReply reply, AskItem? confirm = null, bool keepOpen = false, Border? replacing = null, string? learned = null, bool older = false)
    {
        // The wording just learned belongs to this reply only: its Undo forgets it; no later reply's does.
        string? learnedFrom = learned ?? (older ? null : _justLearned);
        // An Undo stays until the next reply, not on a timer: reading the reply must not cost the way back.
        if (!older)
        {
            _justLearned = null;
            foreach (var gone in _undos) gone.Visibility = Visibility.Collapsed;
            _undos.Clear();
        }
        Border card = new() { Margin = new Thickness(0, 4, 24, 6), Padding = new Thickness(12, 10, 12, 10), BorderThickness = new Thickness(1) };
        // A confirm card offers nothing to "yes": an older reply's offer must not be what a "yes" to it runs.
        _offer = confirm == null ? reply.EnterAction : null;
        _offerCard = card;
        if (reply.Kind == AskSourceKind.Status)
        {
            // Short news: one grey line, no card.
            card.Padding = new Thickness(2, 0, 2, 0);
            card.BorderThickness = new Thickness(0);
            card.Child = Muted(reply.Title, new Thickness(0));
            AutomationProperties.SetName(card, reply.Title);
            return Place(card, reply, replacing, learnedFrom, older);
        }
        var body = new StackPanel();
        Grid.SetIsSharedSizeScope(body, true);
        var head = new StackPanel();
        if (reply.Source.Length > 0) head.Children.Add(Muted(reply.Source, new Thickness(0, 0, 0, 2)));
        var titleBlock = Title(reply);
        head.Children.Add(titleBlock);
        if (reply.Switch is { } flip)
        {
            // A setting's switch, top right, as its page has it: a click changes it at once and the card is drawn again here.
            var top = new DockPanel();
            var toggle = SettingSwitch(flip, keepOpen, card);
            _switches.Add((card, toggle, titleBlock, flip));
            DockPanel.SetDock(toggle, Dock.Right);
            top.Children.Add(toggle);
            top.Children.Add(head);
            body.Children.Add(top);
        }
        else body.Children.Add(head);
        bool firstHelp = true;
        foreach (var line in reply.Lines)
        {
            // A block of a Help page, drawn as the Help window draws it.
            if (line.Help is { } block)
            {
                var drawn = HelpBlocks.Make(block);
                // The first sits under the reply's title as a reply's first line does.
                if (firstHelp && drawn is FrameworkElement fe) fe.Margin = new Thickness(fe.Margin.Left, 6, fe.Margin.Right, fe.Margin.Bottom);
                body.Children.Add(drawn);
                firstHelp = false;
                continue;
            }
            // One of your games, as Search draws it: a row that opens its Game Details.
            if (line.Row is { } row)
            {
                body.Children.Add(GameRow(row, keepOpen, card));
                continue;
            }
            // A list gets its heading and its items whole; a fact, a row of the reply's table.
            if (line.Items is { } examples && line.Fill)
            {
                body.Children.Add(Examples(line.Text, examples, first: !reply.Lines.TakeWhile(l => l != line).Any(l => l.Fill)));
                continue;
            }
            if (line.Items is { } given)
            {
                if (line.Text.Length > 0) body.Children.Add(SectionHeading(line.Text, new Thickness(0, 10, 0, 2)));
                body.Children.Add(ListItems(given.ToArray(), line.Tone));
                continue;
            }
            // A line of a game's note: its web addresses and paths are links, as on the Notes tab.
            if (line.Note)
            {
                var note = new NoteText { Parts = TrayTrigger.Services.NoteLinks.Split(line.Text), OpenCommand = OpenNoteLink, Margin = new Thickness(0, 6, 0, 0) };
                note.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                body.Children.Add(note);
                continue;
            }
            if (line.Label is { } label)
            {
                body.Children.Add(FactRow(label, line.Text, line.Tone));
                continue;
            }
            if (AskLine.ItemsIn(line.Text) is { } items)
            {
                body.Children.Add(ListItems(items, line.Tone));
                continue;
            }
            var text = new TextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            text.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
            text.SetResourceReference(TextBlock.ForegroundProperty, ToneBrush(line.Tone, "BrushTextSecondary"));
            body.Children.Add(text);
        }
        if (reply.Timeline is { Count: > 0 } rows) body.Children.Add(Timeline(rows));

        // One row of actions: Enter's first, then what does something (buttons), then where to go (links).
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        if (confirm != null)
        {
            var go = ReplyButton(reply.ConfirmLabel + "  ↵", primary: true);
            go.Click += (_, _) => { if (_pending is { } p && ReferenceEquals(p.Card, card)) Confirmed(p.Item, card); };
            var cancel = ReplyButton("Cancel  Esc", primary: false);
            cancel.Click += (_, _) => { CancelPending(); Box.Focus(); };
            actions.Children.Add(go);
            actions.Children.Add(cancel);
            foreach (var b in reply.Buttons)
            {
                var button = ReplyButton(b.Label, primary: false);
                button.Click += (_, _) => RunLink(b, keepOpen, card);
                actions.Children.Add(button);
            }
        }
        else
        {
            if (_offer is { } enter) actions.Children.Add(Pill(enter.Label + "  ↵", "primary", () => RunLink(enter, keepOpen, card), enter));
            if (reply.Undo != null) actions.Children.Add(UndoPill(reply, learnedFrom));
            // Every action is a button; only one that opens Help or a web page is a link, after them (docs/search-standard.md).
            foreach (var b in reply.Buttons.Where(b => !b.Link)) actions.Children.Add(Pill(b.Label, "button", () => RunLink(b, keepOpen, card), b));
            // Opened from another reply (Show More), or when Enter reads on here (a Help answer's Show More), the open action
            // isn't Enter's: Read in Help a link, else a button.
            AskButton? opens = (_offer == null || reply.EnterInstead != null) && reply.OpenRun is { } open && reply.Undo == null && reply.Kind != AskSourceKind.Smart
                ? new AskButton(reply.OpenLabel, open, Link: reply.Kind == AskSourceKind.Help) : null;
            if (opens is { Link: false }) actions.Children.Add(Pill(opens.Label, "button", () => RunLink(opens, keepOpen, card), opens));
            foreach (var b in reply.Buttons.Where(b => b.Link)) actions.Children.Add(LinkBlock(b.Label, () => RunLink(b, keepOpen, card), b));
            if (opens is { Link: true }) actions.Children.Add(LinkBlock(opens.Label, () => RunLink(opens, keepOpen, card), opens));
        }
        if (actions.Children.Count > 0) body.Children.Add(actions);
        if (reply.AlsoItems.Count > 0) body.Children.Add(AlsoLine(reply.AlsoItems, keepOpen, card));

        card.Child = body;
        card.SetResourceReference(Border.BackgroundProperty, "BrushSurface");
        card.SetResourceReference(Border.BorderBrushProperty, confirm != null ? "BrushWarningBorder" : "BrushBorder");
        card.SetResourceReference(Border.CornerRadiusProperty, "RadiusCard");
        AutomationProperties.SetName(card, reply.Title);
        return Place(card, reply, replacing, learnedFrom, older);
    }

    private readonly List<UIElement> _undos = [];
    /// <summary>The setting cards in the thread, read again each time Smart Search opens.</summary>
    private readonly List<(Border Card, CheckBox Toggle, TextBlock Title, AskSwitch Switch)> _switches = [];

    /// <summary>
    /// A setting changed on its page, or anywhere, since its card was drawn: the card's switch and title follow it, as
    /// the page would show it now, so a card in the thread never says what is no longer so.
    /// </summary>
    private void ReadSwitchesAgain(Border? except = null)
    {
        _switches.RemoveAll(s => !Thread.Children.Contains(s.Card));
        foreach (var (card, toggle, title, flip) in _switches)
        {
            // The card just drawn says what its reply found; a System tweak still being written would read as before.
            if (flip.Read == null || ReferenceEquals(card, except)) continue;
            bool now;
            try { now = flip.Read(); }
            catch (Exception ex) { LoggingService.Error("Ask", $"Reading {flip.Name} again failed: {ex.Message}", ex); continue; }
            if (toggle.IsChecked == now) continue;
            toggle.IsChecked = now;
            toggle.Tag = now ? "On" : "Off";
            if (flip.Heading != null) title.Text = flip.Heading(now);
        }
    }

    /// <summary>The app's On/Off switch (ToggleSwitch, as System's tweaks), for a setting's card: its state beside it, its name read out.</summary>
    private CheckBox SettingSwitch(AskSwitch flip, bool keepOpen, Border card)
    {
        var toggle = new CheckBox { IsChecked = flip.On, Tag = flip.On ? "On" : "Off", VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 2, 0, 0) };
        toggle.SetResourceReference(FrameworkElement.StyleProperty, "ToggleSwitch");
        toggle.SetResourceReference(FrameworkElement.FocusVisualStyleProperty, "KeyboardFocusRing");
        AutomationProperties.SetName(toggle, flip.Name);
        bool done = false;
        // To the state it was clicked to: what the card showed, read again on opening, turned the other way.
        void Flip()
        {
            if (done) return;
            done = true;
            bool to = toggle.IsChecked == true;
            RunLink(new AskButton(flip.Name, () => flip.Flip(to)?.Also(r => r.Replaces = true), Stay: true), keepOpen, card);
            if (!Thread.Children.Contains(card)) return;
            // Its card is still here, so the change failed: the switch shows how it is, and can be tried again.
            done = false;
            toggle.IsChecked = !to;
            toggle.Tag = to ? "Off" : "On";
            ReadSwitchesAgain();
        }
        toggle.Click += (_, _) => Flip();
        return toggle;
    }

    private Border Place(Border card, AskReply reply, Border? replacing, string? learned, bool older)
    {
        int at = replacing == null ? -1 : Thread.Children.IndexOf(replacing);
        if (at >= 0)
        {
            Thread.Children.RemoveAt(at);
            Thread.Children.Insert(at, card);
        }
        else Thread.Children.Add(card);
        while (Thread.Children.Count > 60) Thread.Children.RemoveAt(0);
        // A change here ("hags off", or a newer card's switch): the earlier cards for it say so at once.
        ReadSwitchesAgain(except: card);
        if (!older) ScrollTo(card);
        if (reply.Then is { } then) Follow(then, card, learned);
        return card;
    }

    /// <summary>The answer: its leading Yes or No in green or yellow when the reply says so, the rest as any title.</summary>
    private static TextBlock Title(AskReply reply)
    {
        var title = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        title.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
        string text = reply.Title;
        string? lead = reply.TitleTone is AskTone.Good or AskTone.Warn
            ? new[] { "Yes", "No" }.FirstOrDefault(w => text.StartsWith(w, StringComparison.Ordinal) && (text.Length == w.Length || !char.IsLetter(text[w.Length])))
            : null;
        if (lead != null)
        {
            var word = new Run(lead);
            word.SetResourceReference(TextElement.ForegroundProperty, ToneBrush(reply.TitleTone, "BrushTextPrimary"));
            title.Inlines.Add(word);
            title.Inlines.Add(new Run(text[lead.Length..]));
        }
        else title.Text = text;
        return title;
    }

    /// <summary>
    /// An action drawn as a button: the app's link inside the accent fill (Enter's action) or an outline (one that does
    /// something). It stays a link, so ↑ from the box and the controller step through it as through the others.
    /// </summary>
    private Border Pill(string label, string look, Action run, AskButton? action, string? kind = null)
    {
        var block = LinkBlock(label, run, action);
        block.Margin = new Thickness(0);
        var link = block.Inlines.OfType<Hyperlink>().First();
        // What it is, quieter after the name ("Auto HDR · Help"), never a second pair of brackets; inside the link, so it clicks too.
        if (kind != null)
        {
            var quiet = new Run(" · " + kind);
            quiet.SetResourceReference(TextElement.ForegroundProperty, "BrushTextMuted");
            link.Inlines.Add(quiet);
        }
        var pill = new Border { Child = block, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 10, 4), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
        pill.SetResourceReference(Border.CornerRadiusProperty, "RadiusSmall");
        if (look == "primary")
        {
            pill.SetResourceReference(Border.BackgroundProperty, "BrushAccent");
            pill.SetResourceReference(Border.BorderBrushProperty, "BrushAccent");
            link.SetResourceReference(TextElement.ForegroundProperty, "BrushTextOnSolid");
        }
        else
        {
            pill.SetResourceReference(Border.BorderBrushProperty, "BrushBorderStrong");
            link.SetResourceReference(TextElement.ForegroundProperty, "BrushTextPrimary");
        }
        // The whole button is the click, not only its words.
        pill.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is not Run) { run(); e.Handled = true; } };
        return pill;
    }

    private Border UndoPill(AskReply reply, string? learnedFrom)
    {
        var undoAction = reply.Undo!;
        // On the engine's undo list (a chosen line's reply): typed "undo" can take it from there.
        bool listed = Engine?.UndoStack.Any(u => u.Undo == undoAction) == true;
        Border? pill = null;
        pill = Pill("Undo", "button", () =>
        {
            if (!pill!.IsEnabled) return;
            pill.IsEnabled = false;
            string what = reply.UndoText.Length > 0 ? reply.UndoText : reply.Title;
            // Typed "undo" may have taken it already: running it again would toggle back (a suspended game resumed).
            if (Engine != null && Engine.UndoStack.RemoveAll(u => u.Undo == undoAction) == 0 && listed)
            {
                AddReply(AskReply.Status("Already undone: " + what));
                return;
            }
            try { undoAction(); }
            catch (Exception ex)
            {
                LoggingService.Error("Ask", $"Undo failed: {ex.Message}", ex);
                AddReply(AskReply.Status("That didn't work. The log has the details."));
                return;
            }
            // Undone straight away: the pick was a mistake, so its wording isn't learned.
            if (learnedFrom != null && Engine != null) { Engine.Unlearn(learnedFrom); SaveSettings?.Invoke(); }
            AddReply(AskReply.Status("Undone: " + what));
        }, null);
        _undos.Add(pill);
        return pill;
    }

    /// <summary>"Also: [Glossary · Help] [Enable HDR · setting]": each item a button saying what it is, as every action is
    /// (docs/search-standard.md, Actions).</summary>
    private WrapPanel AlsoLine(IReadOnlyList<AskAlso> items, bool keepOpen, Border card)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(Lead("Also:", "BrushTextMuted", FontWeights.Normal));
        foreach (var item in items)
        {
            var action = new AskButton(item.Label, item.Run);
            panel.Children.Add(Pill(item.Label, "button", () => RunLink(action, keepOpen, card), action, item.Kind));
        }
        return panel;
    }

    /// <summary>The words before a row of buttons ("Also:", "Play:"), level with the buttons' words.</summary>
    private static TextBlock Lead(string text, string brush, FontWeight weight)
    {
        // As a link beside buttons: at the bottom of the row, 8 under it (LinkBlock).
        var lead = new TextBlock { Text = text, FontWeight = weight, Margin = new Thickness(0, 0, 10, 8), VerticalAlignment = VerticalAlignment.Bottom };
        lead.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        lead.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return lead;
    }

    /// <summary>A reply that comes later (NVIDIA's answer): it takes the place of the "Asking..." note when it arrives.</summary>
    /// <param name="learned">The words the pick was learned for, for the later reply's Undo to forget.</param>
    private async void Follow(Func<System.Threading.Tasks.Task<AskReply?>> then, Border waiting, string? learned)
    {
        AskReply? next;
        try { next = await then(); }
        catch (Exception ex)
        {
            LoggingService.Error("Ask", $"A follow-up failed: {ex.Message}", ex);
            next = AskReply.Status("That didn't work. The log has the details.");
        }
        // Cleared meanwhile: the note is gone, and so is the conversation it belonged to.
        if (next == null || !Thread.Children.Contains(waiting)) return;
        // Closed meanwhile: the answer still takes the note's place, so it is there when Ask opens again; it offers nothing to Enter then.
        bool open = IsOpen;
        // A change that finished later (a System tweak) can be undone by typing "undo", like one that finished at once.
        if (next.Undo != null) Engine?.RememberUndo(next.UndoText.Length > 0 ? next.UndoText : next.Title, next.Undo);
        // In the note's place, so a setting's card changed by its switch stays where it was. Enter stays with the newest
        // card when something was asked meanwhile: the reply that lands above it doesn't take it.
        bool newest = ReferenceEquals(Thread.Children[^1], waiting);
        var (offer, offerCard) = (_offer, _offerCard);
        AddReply(next, replacing: waiting, learned: learned, older: !newest);
        // The last step of a chain opened a page or started a game: the panel goes, as it does when nothing was waited for.
        if (open && newest && next.ClosePanel) Close(restoreFocus: next.RestoreFocus);
        if (!open) _offer = null;
        else if (!newest) (_offer, _offerCard) = (offer, offerCard);
    }

    /// <summary>Runs a reply's link: its reply goes in the thread; one that gives none closes the panel unless it stays.</summary>
    private void RunLink(AskButton link, bool keepOpen, Border? card = null)
    {
        _offer = null;
        // Another reply's button lets a card waiting for its yes go, so the next Enter is never a yes to that card. A Help
        // link on the card itself leaves it waiting.
        if (!ReferenceEquals(_pending?.Card, card)) CancelPending();
        var next = Safe(link.Run);
        if (next != null)
        {
            CancelPending();
            AddReply(next, replacing: next.Replaces ? card : null);
            if (next.ClosePanel) Close(restoreFocus: next.RestoreFocus);
        }
        else if (!keepOpen && !link.Stay) Close(restoreFocus: false);
        if (IsOpen) Box.Focus();
    }

    /// <summary>A link in a reply: the app's inline link (accent, underlined on hover), running <paramref name="run"/>.</summary>
    private static Hyperlink Link(string label, Action run, AskButton? action = null)
    {
        var link = new Hyperlink(new Run(label)) { Tag = action };
        link.SetResourceReference(FrameworkContentElement.StyleProperty, "InlineHelpLink");
        // The style opens a Help topic; this link does its own thing.
        link.SetValue(Hyperlink.CommandProperty, null);
        // Unlike a Help link, a reply's link can take focus: ↑ from the box, or the controller, steps through them.
        // Focused, it is underlined, as the style shows for keyboard focus.
        link.Focusable = true;
        link.Click += (_, _) => run();
        return link;
    }

    /// <summary>A link on its own after a reply's text, kept whole when the row wraps.</summary>
    private static TextBlock LinkBlock(string label, Action run, AskButton? action = null)
    {
        // Beside the buttons, a link sits at the bottom of their row, its words level with theirs: a button is the words, 3 of
        // padding, 1 of border and 4 under it. A button made from this sets its own margin.
        var block = new TextBlock { Margin = new Thickness(0, 0, 18, 8), VerticalAlignment = VerticalAlignment.Bottom };
        block.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        block.Inlines.Add(Link(label, run, action));
        return block;
    }

    /// <summary>A launch preview's table: what changes, as it is now, while the game runs, and after it exits.</summary>
    private static Grid Timeline(IReadOnlyList<AskTimelineRow> rows)
    {
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Cell(int row, int column, string text, bool head, string? brush = null)
        {
            var cell = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 8, 2), FontWeight = head ? FontWeights.SemiBold : FontWeights.Normal };
            cell.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
            cell.SetResourceReference(TextBlock.ForegroundProperty, brush ?? (head ? "BrushTextMuted" : "BrushTextSecondary"));
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            grid.Children.Add(cell);
        }
        grid.RowDefinitions.Add(new RowDefinition());
        Cell(0, 0, "", true);
        Cell(0, 1, "BEFORE", true);
        Cell(0, 2, "WHILE PLAYING", true);
        Cell(0, 3, "AFTER", true);
        for (int i = 0; i < rows.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            var r = rows[i];
            Cell(i + 1, 0, r.What, false, "BrushTextPrimary");
            Cell(i + 1, 1, r.Before, false);
            Cell(i + 1, 2, r.During, false, "BrushAccentText");
            Cell(i + 1, 3, r.After, false, r.PutBack ? "BrushSuccessText" : "BrushWarning");
        }
        return grid;
    }

    private static Button ReplyButton(string label, bool primary)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 4) };
        button.SetResourceReference(FrameworkElement.StyleProperty, primary ? "ModernAccentButton" : "ModernOutlineButton");
        button.SetResourceReference(Control.PaddingProperty, "ButtonPaddingCompact");
        return button;
    }

    /// <summary>The small capitals heading the results list uses for its groups, for a reply's lists too.</summary>
    private static TextBlock SectionHeading(string text, Thickness margin)
    {
        var heading = new TextBlock { Text = text.ToUpperInvariant(), Margin = margin, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        heading.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBadge");
        heading.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccentText");
        return heading;
    }

    /// <summary>
    /// "Play", as a heading on its own line (a Help heading's look), then [play witcher] [play last game] wrapping under it.
    /// Each example a button that types it into the box, ready for Enter, as some of them change things; a note in brackets
    /// is its tooltip. The first area sits closer to the line above it than the areas after it sit to each other.
    /// </summary>
    private StackPanel Examples(string area, IReadOnlyList<string> examples, bool first)
    {
        var heading = (FrameworkElement)HelpBlocks.Make(new HelpBlock(HelpBlockKind.Heading, area));
        heading.Margin = new Thickness(0, first ? 10 : 14, 0, 6);
        var panel = new WrapPanel();
        foreach (string example in examples)
        {
            int note = example.IndexOf("  (", StringComparison.Ordinal);
            string typed = note > 0 ? example[..note] : example;
            var pill = Pill(typed, "button", () => { SetQuery(typed + " "); Box.Focus(); }, null);
            if (note > 0) pill.ToolTip = example[(note + 3)..].TrimEnd(')');
            panel.Children.Add(pill);
        }
        var block = new StackPanel();
        block.Children.Add(heading);
        block.Children.Add(panel);
        return block;
    }

    /// <summary>
    /// One of your games in a reply that lists them, drawn as <see cref="BuildRow"/> draws a game Search found: its icon, its
    /// name and a grey line, the same hover and keyboard focus, and the same right-click menu. A click opens its Game Details.
    /// </summary>
    private Button GameRow(AskRow row, bool keepOpen, Border card)
    {
        var glyph = new TextBlock { Text = Glyphs.Game, Width = 22, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        glyph.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeSubhead");
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
        DockPanel.SetDock(glyph, Dock.Left);
        var title = new TextBlock { Text = row.Title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 0, 0, 0) };
        title.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        title.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
        var words = new StackPanel();
        words.Children.Add(title);
        if (row.Detail.Length > 0)
        {
            var detail = Muted(row.Detail, new Thickness(6, 1, 0, 0));
            detail.TextTrimming = TextTrimming.CharacterEllipsis;
            detail.TextWrapping = TextWrapping.NoWrap;
            words.Children.Add(detail);
        }
        var line = new DockPanel { LastChildFill = true };
        line.Children.Add(glyph);
        line.Children.Add(words);
        var button = new Button
        {
            Content = line,
            Template = (ControlTemplate)Resources["SearchRowTemplate"],
            Cursor = Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = Brushes.Transparent,
            FocusVisualStyle = null,
            Margin = new Thickness(0, 2, 0, 0),
        };
        AutomationProperties.SetName(button, row.Detail.Length > 0 ? $"{row.Title}, {row.Detail}" : row.Title);
        var open = new AskButton("Open Game Details", row.Open);
        button.Click += (_, _) => RunLink(open, keepOpen, card);
        if (row.Card is ViewModels.GameCardViewModel)
        {
            button.DataContext = row.Card;
            button.ContextMenu = (ContextMenu)Resources["GameResultMenu"];
        }
        return button;
    }

    /// <summary>A list's items, each kept whole and wrapped as a unit (a filled list is drawn by <see cref="Examples"/>).</summary>
    private static WrapPanel ListItems(string[] items, AskTone tone)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        foreach (string item in items)
        {
            var text = new TextBlock { Text = item, Margin = new Thickness(0, 0, 18, 2) };
            text.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
            text.SetResourceReference(TextBlock.ForegroundProperty, ToneBrush(tone, "BrushTextSecondary"));
            panel.Children.Add(text);
        }
        return panel;
    }

    /// <summary>"CPU   12th Gen Core i9": the label muted in a column the reply's rows share, the value beside it.</summary>
    private static Grid FactRow(string label, string value, AskTone tone)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "AskFactLabel" });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var name = new TextBlock { Text = label, Margin = new Thickness(0, 0, 16, 0) };
        name.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        name.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextMuted");
        var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
        text.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        text.SetResourceReference(TextBlock.ForegroundProperty, ToneBrush(tone, "BrushTextPrimary"));
        Grid.SetColumn(text, 1);
        row.Children.Add(name);
        row.Children.Add(text);
        return row;
    }

    private static string ToneBrush(AskTone tone, string normal) => tone switch
    {
        AskTone.Good => "BrushSuccessText",
        AskTone.Warn => "BrushWarning",
        AskTone.Muted => "BrushTextMuted",
        _ => normal,
    };

    private static TextBlock Muted(string text, Thickness margin)
    {
        var block = new TextBlock { Text = text, Margin = margin, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        block.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextMuted");
        return block;
    }

    private void ScrollDown() => Dispatcher.BeginInvoke(() => ThreadScroll.ScrollToEnd(), DispatcherPriority.Loaded);

    /// <summary>To the end, unless the reply is taller than the thread: then to its top, with the question above it in view, so it reads from its title.</summary>
    private void ScrollTo(FrameworkElement card) => Dispatcher.BeginInvoke(() =>
    {
        if (card.ActualHeight + 48 <= ThreadScroll.ViewportHeight || !card.IsDescendantOf(ThreadScroll))
        {
            ThreadScroll.ScrollToEnd();
            return;
        }
        double top = card.TranslatePoint(new Point(0, 0), Thread).Y;
        ThreadScroll.ScrollToVerticalOffset(Math.Max(0, top - 48));
    }, DispatcherPriority.Loaded);

    /// <summary>
    /// The game "this game" means, as a chip by the filter chips ("Modern Warfare 4 · Showcase"), so "this" is never a
    /// guess; and what "it" still means, when that is another game. Each chip's x forgets it until the panel next opens.
    /// </summary>
    private void ShowContext()
    {
        ContextChips.Children.Clear();
        var context = Engine?.Context;
        if (context?.ThisGame is { } game)
            ContextChips.Children.Add(ContextChip($"{game.Name} · {Where(context.ThisGameWhy)}",
                $"“This game” means {game.Name}" + (context.ThisGameWhy.Length > 0 ? $", {context.ThisGameWhy}" : string.Empty) + ", so you can say “play it” or “how long did I play this game”.",
                $"Forget {game.Name} as this game", () =>
                {
                    context.ThisGame = null;
                    context.ThisGameWhy = string.Empty;
                    if (context.Carried is AskGame same && same.Named.Id == game.Named.Id) context.Carried = null;
                }));
        // By its id: the Library's list is made anew each time the panel opens.
        if (context != null && context.CarriedIsFresh(DateTime.UtcNow) && context.Carried is AskGame carried && carried.Named.Id != context.ThisGame?.Named.Id)
            ContextChips.Children.Add(ContextChip($"“it”: {carried.Name}",
                "“It” is the game of the last reply, for five minutes.", $"Forget {carried.Name} as “it”", () => context.Carried = null));
        ContextChips.Visibility = ContextChips.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Where "this game" came from, short for its chip: Showcase, Selected, Running.</summary>
    internal static string Where(string why) =>
        why.Contains("Showcase", StringComparison.OrdinalIgnoreCase) ? "Showcase"
        : why.Length > 0 ? char.ToUpperInvariant(why[0]) + why[1..] : "This game";

    private Border ContextChip(string text, string tip, string forgetName, Action forget)
    {
        var words = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        words.SetResourceReference(TextBlock.FontSizeProperty, "FontSizeBody");
        words.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccentText");
        var x = RecentSearches.ForgetButton(text, () => { forget(); ShowContext(); Refresh(); Box.Focus(); });
        x.ToolTip = forgetName;
        x.Margin = new Thickness(6, 0, 0, 0);
        x.Padding = new Thickness(5, 0, 5, 0); // as tall as the text, so the chip matches the filter chips' height
        AutomationProperties.SetName(x, forgetName);
        var line = new DockPanel();
        line.Children.Add(x);
        line.Children.Add(words);
        // The filter chips' look (SearchChipButton): the same outline, corners and size.
        var chip = new Border { Child = line, Padding = new Thickness(10, 3, 3, 3), Margin = new Thickness(0, 0, 0, 4), BorderThickness = new Thickness(1), ToolTip = tip, HorizontalAlignment = HorizontalAlignment.Left };
        chip.SetResourceReference(Border.CornerRadiusProperty, "RadiusSmall");
        chip.SetResourceReference(Border.BorderBrushProperty, "BrushBorderStrong");
        return chip;
    }

    private void OnScrimClick(object sender, MouseButtonEventArgs e)
    {
        Close();
        e.Handled = true;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    /// <summary>Clear: the thread goes, "it" is forgotten, a card left waiting is cancelled, and Ask starts again with its welcome.</summary>
    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        CancelPending();
        _offer = null;
        Thread.Children.Clear();
        _switches.Clear();
        _asked = false;
        _group = null;
        if (Engine?.Context is { } context)
        {
            context.Carried = null;
            context.LastRepeat = null;
        }
        AddWelcome();
        ShowContext();
        Box.Text = string.Empty;
        Refresh();
        Box.Focus();
    }
}
