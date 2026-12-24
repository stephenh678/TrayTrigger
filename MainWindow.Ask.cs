using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Services.Ask;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

/// <summary>
/// Smart Search in the window: the panel that takes Search everything's place while Settings › Smart Search
/// is on, and the <see cref="IAskHost"/> it reads and drives - the games' cards and their commands, the tools, every
/// setting the Settings and System pages show (read from the pages, so each has the label it has there), the
/// pages and Help topics. Everything Ask changes goes through the same command, switch or click a person would use.
/// </summary>
public partial class MainWindow
{
    private AskEngine? _askEngine;
    private AskWindowHost? _askHost;
    private PcSummary? _askPc;

    /// <summary>Ask is on in Settings: the sidebar's Search, Ctrl+K and the tray's search open Ask instead.</summary>
    internal bool AskIsOn => _viewModel.Settings.AskEnabled;

    private void InitializeAsk()
    {
        AskPanel.Settings = _viewModel.Settings;
        // Search everything opens in the same drawer, at the same width.
        SearchOverlay.Settings = _viewModel.Settings;
        SearchOverlay.SaveSettings = () => _viewModel.SettingsVM.AutoSaveSettings();
        AskPanel.SaveSettings = () => { _viewModel.SettingsVM.AutoSaveSettings(); _viewModel.SettingsVM.RefreshAskLearned(); };
        AskPanel.Opening = PrepareAsk;
        AskPanel.Missed = RecordAskMiss;
        AskPanel.Closed = ReleaseAskModel;
        // As Search everything: the recent picks while the box is empty, and a right-click menu's command kept as one.
        AskPanel.Recent = () => [.. RecentGlobalGroups().SelectMany(g => g.Hits.Select(h => SearchLine(h, g.Name, string.Empty)))];
        AskPanel.ClearRecent = ClearRecentSearches;
        AskPanel.Acted = RememberChoice;
        AskPanel.Forget = ForgetRecentSearch;
        AskPanel.NotReady = AskNotReady;

        _ = LoadAskPcAsync();
        UpdateAskButton();
        _viewModel.SettingsVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsViewModel.AskEnabled))
            {
                UpdateAskButton();
                if (!AskIsOn) AskPanel.Close();
            }
        };
    }

    private async System.Threading.Tasks.Task LoadAskPcAsync()
    {
        try { _askPc = await SystemInfoService.GetPcSummaryAsync(); }
        catch (Exception ex) { LoggingService.Swallowed("Ask", ex, "reading this PC's parts"); }
    }

    /// <summary>The sidebar's Search button: it keeps Search's name and place; the bolt in the magnifier says Smart Search is on.</summary>
    private void UpdateAskButton()
    {
        bool ask = AskIsOn;
        SearchNavGlyph.ShowBolt = ask;
        AutomationProperties.SetName(SearchNavButton, ask ? "Smart Search" : "Search");
        SearchNavButton.ToolTip = ask ? "Smart Search (Ctrl+K)" : "Search everything (Ctrl+K)";
    }

    /// <summary>Opens Ask, or Search everything while Ask is off or in Fullscreen mode (Smart Search is the desktop's).</summary>
    internal void OpenAskOrSearch(string? text = null)
    {
        if (!AskIsOn || _viewModel.IsFullScreenLibrary)
        {
            OpenGlobalSearch(text);
            return;
        }
        if (SearchOverlay.IsOpen) SearchOverlay.Close(restoreFocus: false);
        AskPanel.Open(text);
    }

    /// <summary>
    /// As the panel opens: the pages are laid out so their settings can be read, the lists are taken again
    /// (a tool added, a setting that appeared), and "this game" is worked out from what is on screen.
    /// </summary>
    private void PrepareAsk()
    {
        RealizeSearchPages();
        EnsureAskHost();
        _askHost!.Refresh();
        _askEngine!.Reload();
        _spellKey = string.Empty;
        LoadSearchData();
        UpdateAskContext(_askEngine.Context);
        TryLoadAskModel();
    }

    private void EnsureAskHost()
    {
        if (_askHost != null) return;
        _askHost = new AskWindowHost(this);
        _askEngine = new AskEngine(_askHost);
        _askEngine.ActedOn = RememberAskSubject;
        AskPanel.Engine = _askEngine;
    }

    private HashSet<string> _spellWords = [];
    private string _spellKey = string.Empty;

    /// <summary>
    /// The words typed with a typo fixed, toward TrayTrigger's own words (<see cref="AskSpelling"/>), for both
    /// searches; null when nothing needed fixing. The words are read again when the games, tools, settings or pages change.
    /// </summary>
    internal string? SpellSearch(string text)
    {
        try
        {
            if (_askHost == null)
            {
                RealizeSearchPages();
                EnsureAskHost();
                _askHost!.Refresh();
            }
            var host = _askHost!;
            // The games and tools as they are now, not as the host last read them: it is read again only when Smart Search
            // opens, so a game added since (Smart Search off, or Fullscreen's Search everything) is known at once.
            var games = LiveGameNames();
            var tools = LiveToolNames();
            // The notes by how many and when last edited, so a note's new words are known as soon as it is saved.
            var noted = _viewModel.Games.Where(c => c.Game.HasNotes).ToList();
            long notesStamp = noted.Aggregate(0L, (sum, c) => unchecked(sum * 31 + c.Game.NotesStamp));
            string key = $"{games.Count}|{NamesStamp(games)}|{tools.Count}|{NamesStamp(tools)}|{host.Controls.Count}|{host.Places.Count}|{host.Help.Count}|{noted.Count}|{notesStamp}";
            if (key != _spellKey)
            {
                _spellWords = AskSpelling.Known(SpellingTexts(host));
                _spellKey = key;
            }
            return AskSpelling.Correct(text, _spellWords);
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Ask", ex, "fixing a typo");
            return null;
        }
    }

    private List<string> LiveGameNames() => _viewModel.Games.Select(c => c.Name ?? string.Empty).ToList();

    private List<string> LiveToolNames() =>
        _viewModel.IsToolsEnabled ? _viewModel.Tools.Tools.Select(t => t.Name ?? string.Empty).ToList() : [];

    /// <summary>The names, in any order, as one number: a rename changes it, as an added or removed one changes the count.</summary>
    private static int NamesStamp(List<string> names)
    {
        int stamp = 0;
        foreach (string name in names) stamp = unchecked(stamp + StringComparer.Ordinal.GetHashCode(name));
        return stamp;
    }

    private IEnumerable<string?> SpellingTexts(IAskHost host)
    {
        foreach (var name in LiveGameNames()) yield return name;
        foreach (var name in LiveToolNames()) yield return name;
        foreach (var c in host.Controls)
        {
            yield return c.Label;
            yield return c.Card;
            foreach (var a in c.Aliases) yield return a;
            foreach (var o in c.Options) yield return o;
        }
        foreach (var p in host.Places)
        {
            yield return p.Title;
            yield return p.Words;
            yield return p.Detail;
        }
        foreach (var h in host.Help)
        {
            yield return h.TopicTitle;
            yield return h.Heading;
            yield return h.Text;
        }
        if (_askEngine != null)
            foreach (var command in _askEngine.Commands)
                foreach (var w in command.Words.Concat(command.Also).Concat(command.Values)) yield return w;
        foreach (var (from, to) in AskText.Words) { yield return from; yield return to; }
        foreach (var (from, to) in AskText.Phrases) { yield return from; yield return to; }
        yield return GlobalSearch.ActivityWords;
        yield return GlobalSearch.PlayStatsWords;
        // The player's own notes: their words are searched too (the Notes group), so a typo toward one is fixed, and one
        // of their own words is never "fixed" away.
        foreach (var card in _viewModel.Games)
            if (card.Game.HasNotes && !card.Game.IsHidden) yield return card.Game.AllNotesText;
    }

    private void UpdateAskContext(AskContext context)
    {
        AskGame? Of(GameCardViewModel? card) => card == null ? null : _askHost!.Games.FirstOrDefault(g => ReferenceEquals(g.Card, card));
        var running = _viewModel.Games.FirstOrDefault(c => c.IsPlaying);
        context.Running = Of(running);
        context.Page = _viewModel.CurrentSection.ToString();
        context.Controller = _viewModel.SettingsVM.ControllerNavigation || _viewModel.IsFullScreenLibrary;

        var showcase = _viewModel.Library.Showcase;
        var selected = _viewModel.Games.Where(c => c.IsSelected).Take(2).ToList();
        if (LibraryPage.IsVisible && showcase.IsShown && showcase.Current is { } picked)
        {
            context.ThisGame = Of(picked);
            context.ThisGameWhy = "picked in the Showcase";
        }
        else if (selected.Count == 1)
        {
            context.ThisGame = Of(selected[0]);
            context.ThisGameWhy = "selected";
        }
        else if (running != null)
        {
            context.ThisGame = context.Running;
            context.ThisGameWhy = "running";
        }
        else
        {
            context.ThisGame = null;
            context.ThisGameWhy = string.Empty;
        }
    }

    /// <summary>"Keep a list of what Ask didn't understand": one line per wording, in the data folder, never sent anywhere.</summary>
    private void RecordAskMiss(string text)
    {
        try
        {
            string path = Path.Combine(_viewModel.StorageService.BaseDirectory, AskMissesFile);
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm}\t{text.Replace('\t', ' ').Replace('\n', ' ')}";
            string[] kept = File.Exists(path) ? File.ReadAllLines(path) : [];
            if (kept.Length < AskMissesKept) File.AppendAllText(path, line + Environment.NewLine);
            else File.WriteAllLines(path, kept.TakeLast(AskMissesKept - 1).Append(line));
        }
        catch (Exception ex) { LoggingService.Swallowed("Ask", ex, "keeping a wording Ask didn't understand"); }
    }

    internal const string AskMissesFile = "ask-not-understood.txt";

    /// <summary>The newest wordings kept in <see cref="AskMissesFile"/>.</summary>
    private const int AskMissesKept = 500;

    // --- the models ---

    private AskModelHook? _askModel;

#if DEBUG
    /// <summary>For dev captures without "+model": Smart Search's own words only, so the lines don't change as the models load.</summary>
    internal bool AskModelsOffForCapture { get; set; }

    /// <summary>For dev captures with "+model": the models have loaded.</summary>
    internal bool AskModelsReadyForCapture => _askModel?.IsReady == true;

    /// <summary>For dev captures: how long the last load took.</summary>
    internal long AskModelLoadMs => _askModel?.LastLoadMs ?? -1;
#endif

    /// <summary>
    /// Smart Search's models, which ship with TrayTrigger: loaded as the panel opens and let go when it closes (what they
    /// worked out for the phrasings is kept, so the next open is quick). Missing or broken, Smart Search turns off.
    /// </summary>
    private void TryLoadAskModel()
    {
        if (_askEngine == null || _askHost == null) return;
#if DEBUG
        if (AskModelsOffForCapture) return;
#endif
        _askModel ??= new AskModelHook(_askHost, _viewModel.StorageService.LocalCacheDirectory,
            status => Dispatcher.BeginInvoke(() =>
            {
                if (_askModel?.Failed == true)
                {
                    AskPanel.Close();
                    _viewModel.SettingsVM.TurnOffAskForBrokenModels(status);
                    return;
                }
                // Words typed while they loaded get their lines now, not at the next key.
                if (_askModel?.IsReady == true) AskPanel.RefreshLines();
            }));
        _askEngine.Nearest = _askModel.Nearest;
        _askEngine.NearestHelp = _askModel.NearestHelp;
        _askEngine.NearestGames = _askModel.NearestGames;
        _askEngine.NearestActivity = _askModel.NearestActivity;
        _askEngine.NearestLearned = _askModel.NearestLearned;
        _askModel.Start();
    }

    /// <summary>The panel closed: the models' memory is given back.</summary>
    private void ReleaseAskModel() => _askModel?.Dispose();

    /// <summary>What the panel shows in place of lines while the models load; null once they are ready.</summary>
    private string? AskNotReady()
    {
#if DEBUG
        if (AskModelsOffForCapture) return null;
#endif
        return _askModel?.IsReady == true ? null : "Getting ready...";
    }

    /// <summary>A game is starting: Smart Search closes, so its models aren't in memory while you play.</summary>
    internal void CloseAskForGame()
    {
        if (AskPanel.IsOpen) AskPanel.Close(restoreFocus: false);
    }

#if DEBUG
    /// <summary>For dev captures: every line Ask offers for the text, with its tier and score.</summary>
    internal List<string> DescribeAsk(string text)
    {
        if (_askEngine == null) PrepareAsk();
        return _askEngine!.Ask(text).Select(i => $"{i.Group}: {i.Title} [{i.Tier}] {i.Score:0.00}  ({i.Key})").ToList();
    }

    /// <summary>For dev captures: the top line only shows an answer or a confirm card - Enter on it changes nothing.</summary>
    internal bool AskTopIsSafe(string text) => _askEngine?.Ask(text).FirstOrDefault() switch
    {
        null => true,
        { Tier: AskTier.Answer or AskTier.Confirm } => true,
        // A page on a guess only asks.
        { Tier: AskTier.Go or AskTier.Open } top => AskPanel.IsGuess(top, text),
        _ => false,
    };

    /// <summary>
    /// For --screenshot-ask-vectors: every text the matching model compares with that can be known ahead of time: Help's
    /// passages and questions, the phrasings (commands, settings, pages) and the questions written ahead for them.
    /// Learned wordings are the user's own.
    /// </summary>
    internal IReadOnlyList<string> AskStoredTexts()
    {
        PrepareAsk();
        return [.. AskHelpVectors.Texts(_askHost!.Help).Select(t => t.Text),
            .. AskModelHook.Phrasings(_askHost).Where(p => !_askHost.Settings.AskLearnedPhrases.Any(l => l.Phrase == p)),
            .. AskQuestions.ByPhrase.SelectMany(p => p.Value)];
    }

    /// <summary>For dev captures: how many games, tools, settings and places Ask has read.</summary>
    internal string DescribeAskHost()
    {
        if (_askHost == null) return "no host";
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"games={_askHost.Games.Count} tools={_askHost.Tools.Count} controls={_askHost.Controls.Count} places={_askHost.Places.Count} commands={_askEngine!.Commands.Count}");
        foreach (var c in _askHost.Controls) sb.AppendLine($"  control {c.Kind} {c.Tier} {c.Id}" + (c.Options.Count > 0 ? " [" + string.Join(", ", c.Options) + "]" : string.Empty) + (c.HelpTopic.Length > 0 ? " help=" + c.HelpTopic : "") + (c.Note.Length > 0 ? " note=" + c.Note[..Math.Min(40, c.Note.Length)] : ""));
        foreach (var p in _askHost.Places) sb.AppendLine($"  place {p.Id} | {p.Title} | {p.Detail}");
        foreach (var c in _askEngine.Commands)
            sb.AppendLine($"  command {c.Id} | words={string.Join(" ", c.Words)} | also={string.Join(" ", c.Also)} | game={c.Game} tool={c.Tool}"
                + (c.Period ? " period" : "") + (c.OnOff ? " onoff" : "") + (c.Number ? " number" : "") + (c.Values.Length > 0 ? " values=" + string.Join(",", c.Values) : ""));
        return sb.ToString();
    }

    /// <summary>
    /// For dev checks: each setting's Show it, pressed from the Library, and whether it outlined a control on its page
    /// whose text has the setting's name in it ("ok"), another control ("other: ..."), or nothing ("none").
    /// </summary>
    internal string CheckAskShows(Action<TimeSpan> pump)
    {
        if (_askHost == null) PrepareAsk();
        var vm = (MainViewModel)DataContext;
        var sb = new System.Text.StringBuilder();
        int ok = 0, bad = 0;
        // Whether the tweak rows exist before anything opened their tab: a Show must not depend on them.
        int built = vm.SystemVM.Tweaks.Count(t => AskPageReader.Descendants(SystemPage.CardsPanel).OfType<FrameworkElement>().Any(e => ReferenceEquals(e.DataContext, t)));
        sb.AppendLine($"  tweak rows built at the start: {built} of {vm.SystemVM.Tweaks.Count}");
        // The tweak rows first, so the first of them is shown before anything else has opened their tab.
        foreach (var c in _askHost!.Controls.OrderBy(c => vm.SystemVM.Tweaks.Any(t => c.Id == $"System|{t.Category}|{t.Name}") ? 0 : 1))
        {
            if (c.Show == null) { sb.AppendLine($"  noshow {c.Id}"); continue; }
            ClearOutlines();
            // From the Library, with System and Settings on tabs the setting is not on, as a fresh start leaves them:
            // Show must switch to its tab, not count on it being open.
            vm.CurrentSection = NavSection.Library;
            vm.SystemVM.CurrentSubSection = c.Id.StartsWith("System|", StringComparison.Ordinal) && vm.SystemVM.CurrentSubSection != SystemSubSection.HardwareSpecs
                ? SystemSubSection.HardwareSpecs : SystemSubSection.Checks;
            pump(TimeSpan.FromMilliseconds(150));
            c.Show();
            pump(TimeSpan.FromMilliseconds(400));
            // Outlined and on screen: an outline on a row of a hidden tab is not landing on it.
            var outlined = AnyOutlined();
            if (outlined is { IsVisible: false }) outlined = null;
            // A switch or a drop-down shows its value, not its name: the row it sits in has the name.
            // A slider's label can sit beside its grid: up to three levels up, stopping at the card.
            var texts = new List<string>();
            for (DependencyObject? up = outlined; up != null && texts.Count < 400; up = VisualTreeHelper.GetParent(up))
            {
                texts.AddRange(AskPageReader.TextsOf(up));
                if (up is Border || texts.Any(t => t.Contains(c.Label, StringComparison.OrdinalIgnoreCase))) break;
            }
            // A control's own name counts: an icon-only button (More ways to add games) or bar (Tools view) has no text.
            string text = (outlined == null ? string.Empty : AutomationProperties.GetName(outlined) + " ") + string.Join(" ", texts);
            string first = AskCatalogue.KeyWords(c.Label).FirstOrDefault() ?? string.Empty;
            bool right = outlined != null && AskText.Clean(text).Contains(first.Length > 0 ? first : AskText.Clean(c.Label), StringComparison.Ordinal)
                || outlined != null && AskText.Fold(AskText.Clean(text)).Contains(first);
            if (right) ok++; else bad++;
            sb.AppendLine((right ? "  ok    " : outlined == null ? "  none  " : "  other ") + c.Id + (outlined != null && !right ? " -> " + text[..Math.Min(60, text.Length)] : string.Empty));
        }
        // The card lines (a Settings or System card by its heading) land on the card; the page and tab lines open their page.
        int cardsOk = 0, cardsBad = 0, pagesOk = 0, pagesBad = 0;
        foreach (var place in _askHost.Places.Where(pl => pl.Id.StartsWith("card.", StringComparison.Ordinal) || pl.Id.StartsWith("page.", StringComparison.Ordinal) || pl.Id.StartsWith("tab.", StringComparison.Ordinal)))
        {
            ClearOutlines();
            vm.CurrentSection = place.Id == "page.Library" ? NavSection.About : NavSection.Library;
            pump(TimeSpan.FromMilliseconds(150));
            place.Go();
            pump(TimeSpan.FromMilliseconds(400));
            if (place.Id.StartsWith("card.", StringComparison.Ordinal))
            {
                var outlined = AnyOutlined();
                string text = outlined == null ? string.Empty : string.Join(" ", AskPageReader.TextsOf(outlined));
                bool right = outlined is { IsVisible: true } && text.Contains(place.Id["card.".Length..], StringComparison.Ordinal);
                if (right) cardsOk++; else cardsBad++;
                sb.AppendLine((right ? "  ok    " : outlined == null ? "  none  " : "  other ") + place.Id + (outlined != null && !right ? " -> " + text[..Math.Min(60, text.Length)] : string.Empty));
            }
            else
            {
                // A page or tab line: the page is the one shown, and the tab its title names.
                string page = place.Id.StartsWith("page.", StringComparison.Ordinal) ? place.Id["page.".Length..] : place.Title.Split(" › ")[0].Replace("Activity & History", "Activity");
                bool right = vm.CurrentSection.ToString().Equals(page, StringComparison.OrdinalIgnoreCase)
                    && (!place.Id.StartsWith("tab.settings.", StringComparison.Ordinal) || vm.SettingsVM.SelectedTab.ToString() == place.Id["tab.settings.".Length..])
                    && (!place.Id.StartsWith("tab.system.", StringComparison.Ordinal) || vm.SystemVM.CurrentSubSection.ToString() == place.Id["tab.system.".Length..]);
                if (right) pagesOk++; else pagesBad++;
                sb.AppendLine((right ? "  ok    " : "  wrong ") + place.Id + (right ? string.Empty : " -> " + vm.CurrentSection));
            }
        }
        // Settings, System and About outline on their cards panel; a page bar's control (FieldHighlight) on the window.
        void ClearOutlines()
        {
            CardSearch.ClearOutline(SettingsPage.CardsPanel);
            CardSearch.ClearOutline(SystemPage.CardsPanel);
            CardSearch.ClearOutline(AboutPage.CardsPanel);
            CardSearch.ClearOutline(this);
        }
        FrameworkElement? AnyOutlined() => CardSearch.Outlined(SettingsPage.CardsPanel) ?? CardSearch.Outlined(SystemPage.CardsPanel)
            ?? CardSearch.Outlined(AboutPage.CardsPanel) ?? CardSearch.Outlined(this);
        return $"show it: {ok} landed, {bad} didn't\ncards: {cardsOk} landed, {cardsBad} didn't\npages and tabs: {pagesOk} opened, {pagesBad} didn't\n" + sb;
    }
#endif

    /// <summary>A Search everything result as a Smart Search line: choosing it goes where Search's would.</summary>
    private AskItem SearchLine(GlobalHit hit, string group, string query) => new()
    {
        Key = $"find|{hit.Kind}|{hit.Title}",
        Title = hit.Title,
        Detail = hit.Snippet.Length > 0 ? $"{hit.Detail} · {hit.Snippet}" : hit.Detail,
        Tier = AskTier.Find,
        Group = group,
        Score = 1,
        Glyph = GlobalSearch.GlyphOf(hit.Kind),
        Hit = hit,
        Run = () =>
        {
            ChooseGlobalHit(hit, query);
            return AskReply.Status("Opened " + hit.Title).Also(r => r.ClosePanel = true);
        },
    };

    /// <summary>A game or tool Smart Search played, opened, edited or changed goes into Recent, as choosing it in Search everything does.</summary>
    private void RememberAskSubject(object subject)
    {
        if (subject is AskGame { Card: GameCardViewModel game }) RememberChoice(new GlobalHit(GlobalHitKind.Game, game.Name, game.Category, string.Empty, game));
        else if (subject is AskTool { Card: ToolCardViewModel tool }) RememberChoice(new GlobalHit(GlobalHitKind.Tool, tool.Name, tool.Category, string.Empty, tool));
    }

    /// <summary>What Ask reads and drives in this window.</summary>
    private sealed class AskWindowHost(MainWindow window) : IAskHost
    {
        private readonly MainViewModel _vm = window._viewModel;
        private List<AskGame> _games = [];
        private List<AskTool> _tools = [];
        private List<AskControl> _controls = [];
        private List<AskPlace> _places = [];

        public IReadOnlyList<AskGame> Games => _games;
        public IReadOnlyList<AskTool> Tools => _tools;
        public IReadOnlyList<AskControl> Controls => _controls;
        public IReadOnlyList<AskPlace> Places => _places;
        public AppSettings Settings => _vm.Settings;
        public IReadOnlyList<PlaySession> Sessions => PlaySessionLog.Current?.Sessions ?? [];
        public IReadOnlyList<ActivityEntry> Activity => ActivityService.Current?.Entries ?? [];
        public IReadOnlyList<AttentionItem> Attention => ActivityService.Current?.States ?? [];
        public PcSummary? Pc => window._askPc;
        public IReadOnlyList<AskHelpSection> Help => AskHelp.Sections;

        /// <summary>The dedicated card's driver (else the first), from Hardware Specs; its check is that page's own button.</summary>
        public AskDriver? Driver
        {
            get
            {
                var system = _vm.SystemVM;
                if (!system.HasSpecs) return null;
                var card = system.GpuCards.FirstOrDefault(c => c.Info.IsDedicated) ?? system.GpuCards.FirstOrDefault();
                if (card == null) return null;
                string vendor = card.Info.Vendor switch { GpuVendor.Nvidia => "NVIDIA", GpuVendor.Amd => "AMD", GpuVendor.Intel => "Intel", _ => "Its maker" };
                Func<System.Threading.Tasks.Task<AskDriverCheck>>? check = card.Info.Vendor == GpuVendor.Nvidia && card.CheckDriverCommand is AsyncRelayCommand command
                    ? async () =>
                    {
                        await command.ExecuteAsync();
                        return new AskDriverCheck(card.CheckState == DriverCheckState.NewerAvailable, card.CheckState == DriverCheckState.Problem, card.CheckMessage);
                    }
                    : null;
                string? found = card.CheckState == DriverCheckState.NewerAvailable ? card.CheckMessage : null;
                return new AskDriver(card.Name, vendor, card.Info.DriverVersion, card.Info.DriverDateValue, found, check,
                    () => (card.CheckState == DriverCheckState.NewerAvailable ? card.OpenDriverPageCommand : card.CheckDriverCommand).Execute(null));
            }
        }

        public System.Threading.Tasks.Task LoadDriverAsync() => _vm.SystemVM.HasSpecs ? System.Threading.Tasks.Task.CompletedTask : _vm.SystemVM.LoadHardwareSpecsAsync();
        public DateTime NowLocal => DateTime.Now;
        public string Version => UpdateService.CurrentVersionDisplay;

        /// <summary>Takes the lists again from the window as it is now.</summary>
        public void Refresh()
        {
            _games = _vm.Games.Select(card => new AskGame
            {
                Named = new AskNamed(card.Id, card.Name, card.Game.LastPlayed),
                Entry = card.Game,
                Card = card,
                Command = name => card.GetType().GetProperty(name)?.GetValue(card) as ICommand,
                // Read each time: a game started or suspended since the list was taken says so.
                RunningNow = () => card.IsPlaying,
                SuspendedNow = () => card.IsSuspended,
                Settled = () => Outcome(card),
                IsInstalled = !card.IsNotInstalled,
            }).ToList();
            _tools = _vm.IsToolsEnabled
                ? _vm.Tools.Tools.Select(card => new AskTool
                {
                    Named = new AskNamed(card.Id, card.Name),
                    Entry = card.Tool,
                    Card = card,
                    Command = name => card.GetType().GetProperty(name)?.GetValue(card) as ICommand,
                }).ToList()
                : [];
            try { _controls = AskPageReader.Read(window); }
            catch (Exception ex)
            {
                LoggingService.Swallowed("Ask", ex, "reading the settings on the pages");
                _controls = [];
            }
            _places = AskPageReader.Places(window);
        }

        public SteamAppDetails? SteamDetails(AskGame game) =>
            game.Entry.SteamAppId is { Length: > 0 } id && SteamMetadataService.TryGetCached(id, out var details) ? details : null;

        public IReadOnlyList<AskItem> Find(string text)
        {
            string query = text.Trim();
            if (query.Length == 0) return [];
            var items = new List<AskItem>();
            // Every group as Search everything lists it, with its own caps and "Show all N games".
            foreach (var group in window.RunGlobalSearch(query))
                // Smart Search's own Settings card holds example questions, so it would match most of them; it's found by "smart".
                // Help's pages are Smart Search's own lines already (its Help places), and each setting's card has Read in Help.
                foreach (var hit in group.Hits.Where(h => h.Kind != GlobalHitKind.Help && !(h.Kind == GlobalHitKind.Setting && h.Title.StartsWith("Smart Search", StringComparison.Ordinal)
                             && !query.Contains("smart", StringComparison.OrdinalIgnoreCase))))
                    items.Add(window.SearchLine(hit, group.Name, query));
            return items;
        }

        /// <summary>After the panel has closed, so a dialog it opens has the keyboard and the panel isn't left behind it.</summary>
        private void Later(Action action) => window.Dispatcher.BeginInvoke(action, DispatcherPriority.Background);

        private static GameCardViewModel CardOf(AskGame game) => (GameCardViewModel)game.Card!;

        // Playing, opening or editing a game or tool puts it in Recent, from a line or from a reply's button alike.
        public void Play(AskGame game, bool withoutChanges)
        {
            window.RememberAskSubject(game);
            Later(() => _vm.Library.LaunchGame(CardOf(game), withoutChanges));
        }

        public void OpenDetails(AskGame game, string? tab = null)
        {
            window.RememberAskSubject(game);
            Later(() => _vm.Library.OpenGameDetails(CardOf(game), startTab: Enum.TryParse<GameDetailsTab>(tab, true, out var t) ? t : null));
        }

        public void EditGame(AskGame game, string? section = null)
        {
            window.RememberAskSubject(game);
            Later(() =>
            {
                // A button that names one setting lands on it, on its tab, outlined.
                var field = GameEditViewModel.LandingFor(section);
                _vm.Library.OpenGameDetails(CardOf(game), startOnSettings: true, showField: field);
            });
        }

        public void EditTool(AskTool tool)
        {
            window.RememberAskSubject(tool);
            Later(() => _vm.Tools.Edit((ToolCardViewModel)tool.Card!));
        }

        public void LaunchTool(AskTool tool)
        {
            window.RememberAskSubject(tool);
            Later(() => _vm.Tools.Launch((ToolCardViewModel)tool.Card!));
        }

        /// <summary>What the command just pressed on a running game comes to; null when none was pressed.</summary>
        private static System.Threading.Tasks.Task<AskOutcome>? Outcome(GameCardViewModel card)
        {
            if (card.SessionCommandSettled is not { } settled) return null;
            card.SessionCommandSettled = null;
            return Read();

            async System.Threading.Tasks.Task<AskOutcome> Read()
            {
                var (done, message) = await settled;
                return new AskOutcome(done, message);
            }
        }

        // Smart Search's card has asked already, so neither goes through the Library's own dialog, which would ask again.
        public bool ForceClose(AskGame game)
        {
            var card = CardOf(game);
            if (!card.IsPlaying) return false;
            _vm.Library.ForceCloseConfirmed(card);
            return true;
        }

        public bool RemoveGame(AskGame game)
        {
            if (!_vm.Library.RemoveConfirmed(CardOf(game))) return false;
            _games = _games.Where(g => g.Card != game.Card).ToList();
            return true;
        }

        public void SaveGame(AskGame game)
        {
            CardOf(game).RefreshProperties();
            _vm.Library.SaveLibrary();
        }

        public void SaveTool(AskTool tool) => _vm.Tools.SaveChanged((ToolCardViewModel)tool.Card!);

        public void RunStutterCheck() => RunCheck("Stutter Check");
        public void RunGamingCheck() => RunCheck("Gaming Check");
        public StutterCheckReport? LastStutterCheck => PcChecksState.Stutter;
        public StutterCheckReport? LastGamingCheck => PcChecksState.Gaming;

        /// <summary>One run fills both cards; the one asked for is shown.</summary>
        private void RunCheck(string card)
        {
            _vm.CurrentSection = NavSection.System;
            window.ShowSystemCard(card);
            if (_vm.SystemVM.RunStutterCheckCommand.CanExecute(null)) _vm.SystemVM.RunStutterCheckCommand.Execute(null);
        }

        public void ShowLibraryFilter(string text)
        {
            _vm.CurrentSection = NavSection.Library;
            _vm.SearchText = text;
        }

        public void ShowInLibrary(IReadOnlyList<string> filterKeys, string? tab = null)
        {
            var library = _vm.Library;
            _vm.CurrentSection = NavSection.Library;
            // Everything else that narrows the list is put back, so the Library shows the games the answer listed.
            library.SearchText = string.Empty;
            // "collection:" and a name picks that collection rather than a tick.
            library.SelectedCollection = filterKeys.FirstOrDefault(k => k.StartsWith("collection:", StringComparison.Ordinal))?["collection:".Length..] ?? string.Empty;
            library.SelectedCategory = tab ?? LibraryConstants.AllCategory;
            library.Filter.ClearAll();
            var keys = filterKeys.ToHashSet(StringComparer.Ordinal);
            foreach (var option in library.Filter.Groups.SelectMany(g => g.Options))
            {
                if (keys.Contains(option.Key)) option.IsChecked = true;
                else if (keys.Contains(option.ExcludedKey)) option.IsExcluded = true;
            }
        }

        public void OpenHelp(string topicId) => Later(() => HelpDialog.ShowTopic(window, topicId));
    }
}

/// <summary>
/// Reads the settings the Settings and System pages show, as Ask's controls: each checkbox, choice and button on
/// a card, with the label it has on the page and the card it sits under. A checkbox is turned on or off through
/// its automation peer, as a click would (so its Click handlers and bindings run); a choice is set on the box
/// itself; a button is pressed the same way. System's tweaks come from their rows' view models, behind a confirm card.
/// </summary>
internal static class AskPageReader
{
    /// <summary>Labels of buttons Smart Search may press straight away, for a button with no command to go by.</summary>
    private static readonly string[] SafeButtons = ["Open ", "Check for", "Copy ", "Show ", "Test "];

    /// <summary>What a command that only opens, shows, checks or copies something is named after: OpenTaskManagerCommand.</summary>
    internal static readonly string[] SafeVerbs = ["Open", "Show", "Check", "Copy"];

    /// <summary>
    /// Whether Enter may press a button: what it does decides, not how its label is worded. Its command named Open…,
    /// Show…, Check… or Copy… only opens or reads something (Task Manager, Get Free Key, Check the API key), as does a
    /// label that says so; any other button changes, deletes or starts something, and is shown on its page instead.
    /// </summary>
    internal static bool OnlyOpens(string? commandPath, string label)
    {
        string verb = commandPath?.Split('.')[^1] ?? string.Empty;
        return SafeVerbs.Any(v => verb.Length > v.Length && verb.StartsWith(v, StringComparison.Ordinal) && char.IsUpper(verb[v.Length]))
            || SafeButtons.Any(p => label.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    }

    internal static List<AskControl> Read(MainWindow window)
    {
        var vm = (MainViewModel)window.DataContext;
        var list = new List<AskControl>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ReadPage(window.SettingsPage.CardsPanel, "Settings", () => vm.CurrentSection = NavSection.Settings, list, ids);
        ReadPage(window.SystemPage.CardsPanel, "System", () => vm.CurrentSection = NavSection.System, list, ids);
        // About's cards too: What's New, Check for Updates and Feedback's buttons.
        ReadPage(window.AboutPage.CardsPanel, "About", () => vm.CurrentSection = NavSection.About, list, ids);
        // The page bars with something to do or set: Add Game, Add Tool, and Activity & History's history and bell.
        ReadBar(window.LibraryPage.AddGameBar, "Library", "Add Game", () => vm.CurrentSection = NavSection.Library, list, ids);
        ReadBar(window.LibraryPage.LibrarySortBar, "Library", "Sort", () => vm.CurrentSection = NavSection.Library, list, ids);
        ReadBar(window.SystemPage.SpecsHeaderBar, "System", "Hardware Specs",
            () => { vm.CurrentSection = NavSection.System; vm.SystemVM.CurrentSubSection = SystemSubSection.HardwareSpecs; }, list, ids);
        ReadBar(window.SystemPage.TweaksHeaderBar, "System", "Performance Tweaks",
            () => { vm.CurrentSection = NavSection.System; vm.SystemVM.CurrentSubSection = SystemSubSection.PerformanceTweaks; }, list, ids);
        ReadBar(window.ActivityPage.HistoryBar, "Activity & History", "History and the bell", () => vm.CurrentSection = NavSection.Activity, list, ids);
        if (vm.IsToolsEnabled)
        {
            ReadBar(window.ToolsPage.AddToolBar, "Tools", "Add Tool", () => vm.CurrentSection = NavSection.Tools, list, ids);
            ReadBar(window.ToolsPage.ToolsSortBar, "Tools", "Sort", () => vm.CurrentSection = NavSection.Tools, list, ids);
            // The Tools page's view, a choice as the Library's view mode is (the page's own four buttons).
            var viewBar = window.ToolsPage.ToolsViewModeBar;
            list.Add(new AskControl
            {
                Id = "Tools|View|Tools view", Label = "Tools view", Card = "View", Page = "Tools", Kind = AskControlKind.Choice,
                Options = [ToolCatalog.ViewLargeIcons, ToolCatalog.ViewSmallIcons, ToolCatalog.ViewList, ToolCatalog.ViewShowcase],
                Current = () => vm.Tools.ViewMode, Choose = v => vm.Tools.ViewMode = v, Note = "How the Tools page shows your tools.",
                HelpTopic = "tools/overview", Enabled = () => true,
                Show = () => { vm.CurrentSection = NavSection.Tools; ShowLater(viewBar); },
            });
        }
        // A row's card as the page names it ("Display & Input"), so Smart Search and the page say the same.
        var rowCards = RowCards(window.SystemPage.CardsPanel);

        // The Performance Profiles' own switches (System › Performance Profiles): TrayTrigger's preset only, so one Enter.
        foreach (var (card, toggles) in new[] { ("Optimized Profile", vm.SystemVM.OptimizedProfileTweaks), ("Aggressive Profile", vm.SystemVM.AggressiveProfileTweaks) })
            foreach (var toggle in toggles)
            {
                string id = $"System|{card}|{toggle.Name}";
                if (!ids.Add(id)) continue;
                list.Add(new AskControl
                {
                    Id = id, Label = toggle.Name, Card = rowCards.GetValueOrDefault(toggle, card), Page = "System", Kind = AskControlKind.Toggle,
                    Inverted = AskCatalogue.NamedInReverse(toggle.Name),
                    IsOn = () => toggle.IsEnabled, SetOn = v => toggle.IsEnabled = v, Note = toggle.ShortDescription, HelpTopic = toggle.HelpTopicId,
                    // As a tweak's row: its tab, then the switch scrolled to and outlined, as Search everything shows it.
                    Show = () =>
                    {
                        vm.CurrentSection = NavSection.System;
                        vm.SystemVM.CurrentSubSection = SystemSubSection.GameProfiles;
                        window.Dispatcher.InvokeAsync(() => ShowRow(window.SystemPage.CardsPanel, toggle), DispatcherPriority.Loaded);
                    },
                });
            }

        foreach (var tweak in vm.SystemVM.Tweaks.Where(t => t.IsAvailable && !t.IsInformational))
        {
            string id = $"System|{tweak.Category}|{tweak.Name}";
            if (!ids.Add(id)) continue;
            // Its tab first: a tab's rows are only built once it is shown, so before that there is no row to find.
            Action show = () =>
            {
                vm.CurrentSection = NavSection.System;
                vm.SystemVM.CurrentSubSection = SystemSubSection.PerformanceTweaks;
                window.Dispatcher.InvokeAsync(() => ShowRow(window.SystemPage.CardsPanel, tweak), DispatcherPriority.Loaded);
            };
            // A row with a switch is changed here as its switch would (HAGS too: its extra button only opens Windows' page).
            if (!tweak.CanToggle)
            {
                list.Add(new AskControl
                {
                    Id = id, Label = tweak.Name, Card = rowCards.GetValueOrDefault(tweak, CategoryLabel(tweak.Category)), Page = "System", Kind = AskControlKind.Action,
                    Tier = AskTier.Open, Show = show, Note = tweak.ShortDescription, HelpTopic = tweak.HelpTopicId,
                });
                continue;
            }
            string note = tweak.ShortDescription
                + (tweak.RequiresAdmin ? " Windows asks for administrator permission." : string.Empty)
                + (tweak.RequiresReboot ? " Takes effect after a restart." : string.Empty);
            list.Add(new AskControl
            {
                Id = id, Label = tweak.Name, Card = rowCards.GetValueOrDefault(tweak, CategoryLabel(tweak.Category)), Page = "System", Kind = AskControlKind.Toggle,
                Inverted = AskCatalogue.NamedInReverse(tweak.Name),
                IsOn = () => tweak.SwitchOn, SetOn = v => tweak.SwitchOn = v, SetOnAsync = tweak.SetSwitchAsync, Tier = AskTier.Confirm, Note = note.Trim(),
                Show = show, Enabled = () => tweak.CanExecuteToggle, HelpTopic = tweak.HelpTopicId,
            });
        }
        return list;
    }

    /// <summary>Each row of a list on the page, and the card it is in: read from the lists, so a row its tab never built counts.</summary>
    private static Dictionary<object, string> RowCards(Panel panel)
    {
        var map = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        foreach (var (card, _, _, title) in CardSearch.Cards(panel))
            foreach (var list in LogicalDescendants(card).OfType<ItemsControl>())
                foreach (object item in list.Items)
                    map.TryAdd(item, title);
        return map;
    }

    /// <summary>
    /// A page bar's buttons and choices (not in a card): found as a card's are, and Show goes to the page and outlines the
    /// control itself. A button that changes or deletes something (Clear History) is shown there, not pressed.
    /// </summary>
    private static void ReadBar(FrameworkElement bar, string page, string card, Action goToPage, List<AskControl> list, HashSet<string> ids)
    {
        foreach (var element in Descendants(bar).Prepend(bar))
        {
            if (element is not FrameworkElement fe || fe.TemplatedParent != null || !ShownWithin(fe, bar)) continue;
            AskControl? control = fe switch
            {
                CheckBox box => Toggle(box, page, card),
                ComboBox combo => Choice(combo, page, card),
                Button button => Press(button, page, card),
                _ => null,
            };
            if (control == null || !ids.Add(control.Id)) continue;
            var target = fe;
            var shown = control;
            list.Add(new AskControl
            {
                Id = shown.Id, Label = shown.Label, Card = shown.Card, Page = shown.Page, Kind = shown.Kind, Inverted = shown.Inverted,
                IsOn = shown.IsOn, SetOn = shown.SetOn, SetOnAsync = shown.SetOnAsync, Options = shown.Options, Current = shown.Current, Choose = shown.Choose,
                Invoke = shown.Invoke, Tier = shown.Tier, Note = shown.Note.Length > 0 ? shown.Note : target.ToolTip as string ?? string.Empty, Aliases = shown.Aliases,
                Enabled = () => target.IsEnabled,
                Show = () => { goToPage(); ShowLater(target); },
            });
        }
    }

    /// <summary>Outlines a control once its page is on screen (the page has only just been switched to).</summary>
    private static void ShowLater(FrameworkElement target) => FieldHighlight.Show(target);

    private static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject root)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject d) continue;
            yield return d;
            foreach (var below in LogicalDescendants(d)) yield return below;
        }
    }

    private static string CategoryLabel(TweakCategory category) => category switch
    {
        TweakCategory.InputAndDisplay => "Input & Display",
        TweakCategory.CpuAndPower => "CPU & Power",
        TweakCategory.NetworkAndBackground => "Network & Background",
        TweakCategory.SecurityAndAdvanced => "Security & Advanced",
        _ => category.ToString(),
    };

    private static void ReadPage(Panel panel, string page, Action goToPage, List<AskControl> list, HashSet<string> ids)
    {
        foreach (var (card, tab, _, title) in CardSearch.Cards(panel))
        {
            // The card's Help link: the topic a Help answer about one of its settings can offer it from.
            string help = HelpTopicOf(card);
            foreach (var element in Descendants(card))
            {
                if (element is not FrameworkElement fe || fe.TemplatedParent != null || !ShownWithin(fe, card)) continue;
                // A list's rows (a tweak, a hotkey, a scan folder) exist only once their tab is built, so what Smart Search could
                // offer would depend on where you had been. The lists that are settings are read from their data instead (below).
                if (ItemsControl.ContainerFromElement(null, fe) != null) continue;
                // A part of a control of its own (a hotkey box's Clear button): the control is the setting, not its parts.
                if (InsideUserControl(fe, card)) continue;
                AskControl? control = fe switch
                {
                    CheckBox box => Toggle(box, page, title),
                    ComboBox combo => Choice(combo, page, title),
                    Slider slider => Scale(slider, page, title),
                    Button button => Press(button, page, title),
                    _ => null,
                };
                if (control == null || !ids.Add(control.Id)) continue;
                var target = fe;
                var shown = control;
                list.Add(new AskControl
                {
                    Id = shown.Id, Label = shown.Label, Card = shown.Card, Page = shown.Page, Kind = shown.Kind, Inverted = shown.Inverted,
                    IsOn = shown.IsOn, SetOn = shown.SetOn, SetOnAsync = shown.SetOnAsync, Options = shown.Options, Current = shown.Current, Choose = shown.Choose,
                    Invoke = shown.Invoke, Tier = shown.Tier, Note = shown.Note.Length > 0 ? shown.Note : DescriptionOf(target)?.Words ?? string.Empty, Aliases = shown.Aliases,
                    // A Help link in the setting's own description is about it; else the card's.
                    Enabled = () => target.IsEnabled, HelpTopic = DescriptionOf(target) is { } own && HelpTopicOf(own.Text) is { Length: > 0 } mine ? mine : help,
                    Show = () => { goToPage(); CardSearch.GoToElement(panel, tab, target); },
                });
            }
        }
    }

    private static bool InsideUserControl(DependencyObject element, UIElement card)
    {
        for (DependencyObject? up = VisualTreeHelper.GetParent(element); up != null && up != card; up = VisualTreeHelper.GetParent(up))
            if (up is UserControl) return true;
        return false;
    }

    private static AskControl? Toggle(CheckBox box, string page, string card)
    {
        string label = LabelOf(box);
        if (label.Length < 3) return null;
        return new AskControl
        {
            Id = $"{page}|{card}|{label}", Label = label, Card = card, Page = page, Kind = AskControlKind.Toggle,
            Inverted = AskCatalogue.NamedInReverse(label),
            IsOn = () => box.IsChecked == true,
            SetOn = on =>
            {
                if ((box.IsChecked == true) == on) return;
                if (new CheckBoxAutomationPeer(box) is IToggleProvider toggle) toggle.Toggle();
            },
        };
    }

    private static AskControl? Choice(ComboBox combo, string page, string card)
    {
        // A long list is fine when it is a list of names to pick by name (Font: every installed font).
        if (combo.IsEditable || combo.Items.Count < 2 || combo.Items.Count > 40 && combo.Items.Cast<object>().Any(i => i is not string)) return null;
        string label = LabelOf(combo);
        if (label.Length < 3) label = card;
        var options = combo.Items.Cast<object>().Where(i => !IsSeparator(i)).Select(i => ItemText(combo, i)).ToList();
        if (options.Count < 2 || options.Any(o => o.Length == 0)) return null;
        return new AskControl
        {
            Id = $"{page}|{card}|{label}", Label = label, Card = card, Page = page, Kind = AskControlKind.Choice, Options = options,
            // The Library's own order is the one "sort games" means, not the Tools page's "With Games First".
            Aliases = page == "Library" && card == "Sort" ? ["sort games"] : [],
            Current = () => combo.SelectedItem is { } item ? ItemText(combo, item) : null,
            Choose = text =>
            {
                var item = combo.Items.Cast<object>().FirstOrDefault(i => string.Equals(ItemText(combo, i), text, StringComparison.OrdinalIgnoreCase));
                if (item != null) combo.SelectedItem = item;
            },
        };
    }

    /// <summary>
    /// A slider of whole steps (Text size) as a choice of its values, "115%" when its name says percent, so "text size 115" sets it.
    /// </summary>
    private static AskControl? Scale(Slider slider, string page, string card)
    {
        string name = LabelOf(slider);
        bool percent = name.Contains("percent", StringComparison.OrdinalIgnoreCase);
        string label = name.Split(',')[0].Trim();
        double step = slider.SmallChange > 0 ? slider.SmallChange : 1;
        int count = (int)Math.Round((slider.Maximum - slider.Minimum) / step) + 1;
        if (label.Length < 3 || count is < 2 or > 400) return null;
        string Text(double v) => Math.Round(v).ToString(System.Globalization.CultureInfo.InvariantCulture) + (percent ? "%" : string.Empty);
        var options = Enumerable.Range(0, count).Select(i => Text(slider.Minimum + i * step)).ToList();
        return new AskControl
        {
            Id = $"{page}|{card}|{label}", Label = label, Card = card, Page = page, Kind = AskControlKind.Choice, Options = options,
            Current = () => Text(slider.Value),
            Choose = text =>
            {
                if (double.TryParse(text.TrimEnd('%'), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out double v))
                    slider.Value = Math.Clamp(v, slider.Minimum, slider.Maximum);
            },
        };
    }

    private static AskControl? Press(Button button, string page, string card)
    {
        if (button.Style == button.TryFindResource("HelpLinkButton")) return null; // Help links: Ask has Help itself
        string label = LabelOf(button);
        if (label.Length < 4 || label.Length > 48) return null;
        bool safe = OnlyOpens(BindingOperations.GetBinding(button, ButtonBase.CommandProperty)?.Path?.Path, label);
        return new AskControl
        {
            Id = $"{page}|{card}|{label}", Label = label.TrimEnd('.', '…'), Card = card, Page = page, Kind = AskControlKind.Action,
            Tier = safe ? AskTier.Do : AskTier.Open,
            Invoke = safe ? () => { if (new ButtonAutomationPeer(button) is IInvokeProvider invoke) invoke.Invoke(); } : null,
        };
    }

    /// <summary>The Help topic a card links to: its first Help link, an inline one in its text or a Help link button.</summary>
    private static string HelpTopicOf(DependencyObject card)
    {
        static IEnumerable<System.Windows.Documents.Inline> All(System.Windows.Documents.InlineCollection inlines) =>
            inlines.SelectMany(i => i is System.Windows.Documents.Span span ? new[] { i }.Concat(All(span.Inlines)) : [i]);
        foreach (var element in Descendants(card))
        {
            object? topic = element switch
            {
                TextBlock text => All(text.Inlines).OfType<System.Windows.Documents.Hyperlink>().Select(h => h.CommandParameter).FirstOrDefault(p => p is string t && t.Contains('/')),
                Button button when button.Style == button.TryFindResource("HelpLinkButton") => button.CommandParameter,
                _ => null,
            };
            if (topic is string id && id.Contains('/')) return id;
        }
        return string.Empty;
    }

    /// <summary>
    /// The grey text under a setting (a HintText or DescriptionText), read as the page shows it; null when it has none. Only
    /// what comes before the next control counts, so a setting never gets the one under the next setting.
    /// </summary>
    private static (TextBlock Text, string Words)? DescriptionOf(FrameworkElement element)
    {
        var styles = new[] { element.TryFindResource("HintText"), element.TryFindResource("DescriptionText") }.Where(s => s != null).ToList();
        if (styles.Count == 0) return null;
        for (DependencyObject? at = element; at != null && at is not Border; at = VisualTreeHelper.GetParent(at))
        {
            if (VisualTreeHelper.GetParent(at) is not Panel parent) continue;
            int index = parent.Children.IndexOf((UIElement)at);
            for (int i = index + 1; i < parent.Children.Count && i <= index + 2; i++)
            {
                var child = parent.Children[i];
                if (child is Control || Descendants(child).Any(d => d is Control)) return null;
                if (child is TextBlock { Visibility: Visibility.Visible } text && styles.Contains(text.Style)
                    && new System.Windows.Documents.TextRange(text.ContentStart, text.ContentEnd).Text.Trim() is { Length: > 0 } words)
                    return (text, words);
            }
            return null;
        }
        return null;
    }

    /// <summary>A control's words: its automation name, else its own text, else the text just before it (a choice's label).</summary>
    private static string LabelOf(FrameworkElement element)
    {
        string name = AutomationProperties.GetName(element);
        if (!string.IsNullOrWhiteSpace(name)) return Clean(name);
        if (element is ContentControl { Content: string s }) return Clean(s);
        if (element is ContentControl { Content: DependencyObject content })
        {
            var text = Descendants(content).OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(t => t.Trim().Length > 2);
            if (text != null) return Clean(text);
        }
        if (element is ComboBox && VisualTreeHelper.GetParent(element) is Panel parent)
        {
            int index = parent.Children.IndexOf(element);
            for (int i = index - 1; i >= 0; i--)
            {
                var before = parent.Children[i] is TextBlock tb ? tb.Text
                    : Descendants(parent.Children[i]).OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(t => t.Trim().Length > 2);
                if (before is { Length: > 2 }) return Clean(before);
            }
        }
        return string.Empty;
    }

    private static string Clean(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd(':');

    private static bool IsSeparator(object item) => item.GetType().GetProperty("IsSeparator")?.GetValue(item) is true;

    private static string ItemText(ComboBox combo, object item)
    {
        if (item is ComboBoxItem { Content: { } content }) return content.ToString() ?? string.Empty;
        if (!string.IsNullOrEmpty(combo.DisplayMemberPath))
            return item.GetType().GetProperty(combo.DisplayMemberPath)?.GetValue(item)?.ToString() ?? string.Empty;
        // A choice shown through a template: the name it is shown by.
        foreach (string name in new[] { "DisplayName", "Label", "Name", "Title" })
            if (item.GetType().GetProperty(name)?.GetValue(item) is string { Length: > 0 } shown) return shown;
        if (combo.ItemContainerGenerator.ContainerFromItem(item) is ComboBoxItem container)
        {
            var text = Descendants(container).OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(t => t.Length > 0);
            if (text != null) return text;
        }
        return item.ToString() ?? string.Empty;
    }

    /// <summary>Nothing between the control and its card is hidden (a setting that shows only when another is on).</summary>
    private static bool ShownWithin(FrameworkElement element, UIElement card)
    {
        for (DependencyObject? up = element; up != null && up != card; up = VisualTreeHelper.GetParent(up))
            if (up is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    /// <summary>
    /// Dev check (--test-search-inventory): every control a person can use under <paramref name="root"/> as it is on screen,
    /// with its label and kind. List rows (a game, a tool, an entry) and Help links are left out: they are found by name and
    /// by Help.
    /// </summary>
    internal static IEnumerable<(string Label, string Kind)> InventoryOf(DependencyObject root)
    {
        foreach (var d in Descendants(root))
        {
            if (d is not FrameworkElement { IsVisible: true } fe || fe.TemplatedParent != null) continue;
            if (ItemsControl.ContainerFromElement(null, fe) != null) continue;
            string kind = fe switch
            {
                Button b when b.Style == b.TryFindResource("HelpLinkButton") => string.Empty,
                CheckBox or RadioButton => "toggle",
                System.Windows.Controls.Primitives.ToggleButton => "togglebutton",
                ButtonBase => "button",
                ComboBox => "choice",
                Slider => "slider",
                TextBox => "text",
                _ => string.Empty,
            };
            if (kind.Length == 0) continue;
            string label = LabelOf(fe);
            if (label.Length < 3) continue;
            yield return (label, kind);
        }
    }

    /// <summary>The words a control shows: its text blocks and any text content, for dev checks.</summary>
    internal static IEnumerable<string> TextsOf(DependencyObject root)
    {
        if (root is ContentControl { Content: string content }) yield return content;
        foreach (var d in Descendants(root))
        {
            if (d is TextBlock { Text.Length: > 0 } block) yield return block.Text;
            else if (d is ContentControl { Content: string text }) yield return text;
        }
    }

    /// <summary>Every element under <paramref name="root"/> in the visual tree, depth first.</summary>
    internal static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }

    /// <summary>A System tweak's row on screen, outlined.</summary>
    private static void ShowRow(Panel panel, object tweak)
    {
        // The row's card and tab, read from the lists (its tab may never have been built), then the row once it is.
        object? tab = CardSearch.Cards(panel).FirstOrDefault(c => LogicalDescendants(c.Card).OfType<ItemsControl>().Any(l => l.Items.Contains(tweak))).Tab;
        CardSearch.GoToElement(panel, tab, () =>
            Descendants(panel).OfType<ContentPresenter>().FirstOrDefault(p => ReferenceEquals(p.Content, tweak) || ReferenceEquals(p.DataContext, tweak)));
    }

    /// <summary>The pages, their tabs, every card on Settings and System, the Help topics, and the two modes.</summary>
    internal static List<AskPlace> Places(MainWindow window)
    {
        var vm = (MainViewModel)window.DataContext;
        var places = new List<AskPlace>();
        void Page(NavSection section, string title, string words, string glyph) =>
            places.Add(new AskPlace("page." + section, title, words, "Page", () => vm.CurrentSection = section, glyph));
        Page(NavSection.Library, "Library", "games home", Glyphs.Game);
        Page(NavSection.Settings, "Settings", "options preferences", Glyphs.Setting);
        Page(NavSection.System, "System", "tweaks windows pc", Glyphs.DeviceLaptopNoPic);
        if (vm.IsToolsEnabled) Page(NavSection.Tools, "Tools", "apps programs companion", Glyphs.Repair);
        Page(NavSection.Activity, "Activity & History", "activity history bell log notifications", Glyphs.Ringer);
        Page(NavSection.PlayStats, "Play Stats", "stats statistics playtime", Glyphs.AreaChart);
        Page(NavSection.About, "About", "aboutpage version credits", Glyphs.Info);

        // Each tab as the page names it: its cards carry the tab strip's label ("Launching" for PerformanceTweaks).
        var tabLabels = new Dictionary<SettingsCategoryTab, string>();
        foreach (var (_, cardTab, label, _) in CardSearch.Cards(window.SettingsPage.CardsPanel))
            if (cardTab is SettingsCategoryTab t && label.Length > 0) tabLabels.TryAdd(t, label);
        foreach (SettingsCategoryTab tab in Enum.GetValues<SettingsCategoryTab>())
        {
            string name = tabLabels.GetValueOrDefault(tab) ?? Spaced(tab.ToString());
            places.Add(new AskPlace("tab.settings." + tab, "Settings › " + name, name.ToLowerInvariant(), "Settings tab",
                () => { vm.CurrentSection = NavSection.Settings; vm.SettingsVM.SelectedTab = tab; }, Glyphs.Setting));
        }
        foreach (var (sub, name) in new[] { (SystemSubSection.HardwareSpecs, "Hardware Specs"), (SystemSubSection.PerformanceTweaks, "Performance Tweaks"), (SystemSubSection.GameProfiles, "Performance Profiles"), (SystemSubSection.Checks, "PC Checks") })
            places.Add(new AskPlace("tab.system." + sub, "System › " + name, name.ToLowerInvariant(), "System tab",
                () => { vm.CurrentSection = NavSection.System; vm.SystemVM.CurrentSubSection = sub; }, Glyphs.DeviceLaptopNoPic));
        // The Activity tab is the whole log ("full activity log"), not only the page.
        foreach (var (tab, name, more) in new[] { (ActivityTab.Problems, "Problems", ""), (ActivityTab.Changes, "Changes", ""), (ActivityTab.Activity, "Activity", " full log tab") })
            places.Add(new AskPlace("tab.activity." + tab.ToString().ToLowerInvariant(), "Activity & History › " + name, name.ToLowerInvariant() + " activity history" + more, "Activity tab",
                () => { vm.ActivityVM.Tab = tab; vm.CurrentSection = NavSection.Activity; }, Glyphs.Ringer));
        foreach (var (sub, name, words) in new[] { (AboutSubSection.Overview, "Overview", "overview version this install"), (AboutSubSection.KeyFeatures, "Key Features", "key features"),
                     (AboutSubSection.Feedback, "Feedback", "feedback report problem suggest idea github") })
            places.Add(new AskPlace("tab.about." + sub.ToString().ToLowerInvariant(), "About › " + name, words, "About tab",
                () => { vm.CurrentSection = NavSection.About; vm.CurrentAboutSection = sub; }, Glyphs.Info));
        places.Add(new AskPlace("tab.about.help", "About › Help Topics", "help topics index", "About tab",
            () => { vm.CurrentSection = NavSection.About; vm.CurrentAboutSection = AboutSubSection.HelpTopics; }, Glyphs.Help));

        var seen = new HashSet<string>(places.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var (panel, page, section) in new[] { (window.SettingsPage.CardsPanel, "Settings", NavSection.Settings), (window.SystemPage.CardsPanel, "System", NavSection.System), (window.AboutPage.CardsPanel, "About", NavSection.About) })
        {
            foreach (var (_, _, tabLabel, title) in CardSearch.Cards(panel))
            {
                if (title.Length < 3 || !seen.Add("card." + title)) continue;
                string cardTitle = title;
                // A card named like a page (Settings' "Tools" card) says whose it is, so "open tools" is the page.
                string shownTitle = places.Any(p => p.Id.StartsWith("page.", StringComparison.Ordinal) && p.Title.Equals(title, StringComparison.OrdinalIgnoreCase))
                    ? $"{title} ({page})" : title;
                places.Add(new AskPlace("card." + title, shownTitle, string.Empty, tabLabel.Length > 0 ? $"{page} › {tabLabel}" : page,
                    () =>
                    {
                        vm.CurrentSection = section;
                        if (section == NavSection.Settings) window.ShowSettingsCard(cardTitle);
                        else if (section == NavSection.System) window.ShowSystemCard(cardTitle);
                        else window.ShowAboutCard(cardTitle);
                    },
                    section == NavSection.Settings ? Glyphs.Setting : section == NavSection.System ? Glyphs.DeviceLaptopNoPic : Glyphs.Info,
                    IsAbout: section == NavSection.About));
            }
        }

        foreach (var group in HelpContentService.GetIndex())
            foreach (var topic in group.Topics)
                if (seen.Add("help." + topic.Id))
                    places.Add(new AskPlace("help." + topic.Id, topic.Title, group.Label.ToLowerInvariant(), "Help · " + group.Label,
                        () => window.Dispatcher.BeginInvoke(() => HelpDialog.ShowTopic(window, topic.Id), DispatcherPriority.Background), Glyphs.Help, IsHelp: true));

        places.Add(new AskPlace("mode.fullscreen", "Fullscreen mode", "fullscreen couch tv controller", "Mode", () => vm.IsFullScreenLibrary = true, Glyphs.FullScreen));
        places.Add(new AskPlace("mode.desktop", "Desktop mode", "desktop window mouse", "Mode", () => vm.IsFullScreenLibrary = false, Glyphs.BackToWindow));
        return places;
    }

    private static string Spaced(string name) => System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
}
