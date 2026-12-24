using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using TrayTrigger.Models;

using TrayTrigger.Views;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// What a line in Ask does when chosen. Find: what Search everything did (opens the game, card or page).
/// Go: moves to a page or opens something, changes nothing. Do: changes TrayTrigger only, runs on Enter, undoable.
/// Confirm: changes a game, Windows or needs admin - a preview card and a second Enter. Open: only opens the
/// place, outlined (secrets, pickers, irreversible, security). Answer: read-only, from TrayTrigger's records.
/// </summary>
internal enum AskTier { Find, Go, Do, Confirm, Open, Answer }

internal enum AskTone { Normal, Good, Warn, Muted }

/// <summary>
/// One line of a reply. With <paramref name="Items"/> it is a list: <paramref name="Text"/> is its heading and each item
/// is shown whole; <paramref name="Fill"/> makes them examples, links that type themselves into the box. With
/// <paramref name="Label"/> it is a row of a two-column table ("CPU", "Core i9"). With <paramref name="Help"/> it is a
/// block of a Help page (a heading, a paragraph, a bullet), drawn as the Help window draws it; <paramref name="Text"/> is
/// then its plain words. With <paramref name="Row"/> it is one of your games, drawn as Search draws a game: a row that
/// opens its Game Details.
/// </summary>
internal sealed record AskLine(string Text, AskTone Tone = AskTone.Normal, IReadOnlyList<string>? Items = null, bool Fill = false, string? Label = null,
    TrayTrigger.Services.HelpBlock? Help = null, AskRow? Row = null, bool Note = false)
{
    // Note: a line of the player's own note on a game, drawn as the Notes tab draws it, its web addresses and paths
    // links (Views/NoteText.cs): the one exception to "no links inside sentences" (docs/search-standard.md, rule 5).
    /// <summary>
    /// The items of a plain line written as "a · b · c": shown each kept whole rather than wrapped mid-item. Only
    /// three or more; nothing is read as a heading, as a game's name can hold a colon ("Call of Duty: ...").
    /// </summary>
    internal static string[]? ItemsIn(string text)
    {
        var items = text.Split(" · ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return items.Length >= 3 ? items : null;
    }
}

/// <summary>
/// An action in a reply, drawn as a button: every action is one (docs/search-standard.md, Actions). <paramref name="Link"/>:
/// it opens Help or a web page, so it is drawn as a link, as everywhere in TrayTrigger (docs/ui-card-standard.md).
/// <paramref name="Stay"/>: the panel stays open when it gives no reply.
/// </summary>
internal sealed record AskButton(string Label, Func<AskReply?> Run, bool Stay = false, bool Link = false);

/// <summary>
/// A setting's switch on its card, as its page has it: a click changes the setting straight away, no confirm and no Undo
/// (the switch flips it back), and the card is drawn again in its place, as <see cref="Flip"/> returns it for the state
/// clicked to. <see cref="Read"/> reads the setting again when Smart Search opens, so a card left in the thread follows a
/// change made on its page or anywhere else; <see cref="Heading"/>, when given, is the card's title for that state.
/// </summary>
internal sealed record AskSwitch(string Name, bool On, Func<bool, AskReply?> Flip, Func<bool>? Read = null, Func<bool, string>? Heading = null);

/// <summary>
/// One of your games in a reply that lists them ("4 games with co-op"), drawn as Search's game row: the game's icon, its
/// name, a grey line (the answer's own detail, such as its size, else its category), and <paramref name="Open"/> on a
/// click, which opens its Game Details. <paramref name="Card"/> is the game's card, for its right-click menu.
/// </summary>
internal sealed record AskRow(string Title, string Detail, Func<AskReply?> Open, object? Card);

/// <summary>
/// Where a reply's answer comes from, the grey line at its top. Each kind has one Enter action, which opens that place.
/// <see cref="Smart"/> is Smart Search speaking for itself (what it can do, which game you mean): no Enter action.
/// <see cref="Status"/> is short news ("Undone: HDR off"): one grey line, no card.
/// </summary>
internal enum AskSourceKind { Help, Records, Setting, Game, Page, Smart, Status }

/// <summary>Another answer the words might have meant, or a related one, on the reply's "Also:" line.</summary>
internal sealed record AskAlso(string Label, string Kind, Func<AskReply?> Run);

/// <summary>One row of a launch preview: a thing that changes, its value before, while playing, and after the game exits.</summary>
internal sealed record AskTimelineRow(string What, string Before, string During, string After, bool PutBack = true);

/// <summary>
/// What Smart Search says back: a card in the thread, always in the same order - where the answer comes from, the answer
/// as its title, a short body, one row of actions (the Enter action first, then buttons that do something, then links),
/// and an "Also:" line. docs/search-standard.md has the rules; AskReplyRulesTests holds every reply to them.
/// </summary>
internal sealed class AskReply
{
    /// <summary>Made only by its factories (FromHelp, Setting, Status...), so every reply says what kind of source it is.</summary>
    private AskReply() { }
    public AskSourceKind Kind { get; private init; }
    /// <summary>The place the grey line names, in the app's own words: "Play Stats", "System › Optimized Profile", a game's name, a Help topic.</summary>
    public string Where { get; private init; } = string.Empty;
    /// <summary>The grey line: "From Help · HDR per game", "Setting · System › Optimized Profile".</summary>
    public string Source => Kind switch
    {
        AskSourceKind.Help => "From Help · " + Where,
        AskSourceKind.Records => "From your records · " + Where,
        AskSourceKind.Setting => "Setting · " + Where,
        AskSourceKind.Game => "Game · " + Where,
        AskSourceKind.Page => "Page · " + Where,
        AskSourceKind.Smart => "Smart Search",
        _ => string.Empty,
    };
    /// <summary>The answer, in words: "HDR is on". A confirm card's is its question.</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>Good or Warn colours only the title's leading Yes or No; a warning goes in a line, in Warn.</summary>
    public AskTone TitleTone { get; set; } = AskTone.Normal;
    public List<AskLine> Lines { get; } = [];
    /// <summary>The actions after the Enter action: buttons that do something, then links.</summary>
    public List<AskButton> Buttons { get; } = [];
    /// <summary>Opens the place the grey line names; null when it has none (Smart Search's own replies, short news).</summary>
    public Func<AskReply?>? OpenRun { get; set; }
    /// <summary>The Enter action's words, fixed by the kind of source.</summary>
    public string OpenLabel => Kind switch
    {
        AskSourceKind.Help => "Read in Help",
        AskSourceKind.Setting => "Show Setting",
        AskSourceKind.Game => "Open Game Details",
        _ when ShowsInLibrary => "Show in Library",
        AskSourceKind.Records or AskSourceKind.Page => "Open " + Where.Split(" › ")[^1].Split(" · ")[0],
        _ => string.Empty,
    };
    /// <summary>Enter opens the Library filtered to the games listed (<see cref="ShowInLibrary"/>), not as it is.</summary>
    public bool ShowsInLibrary { get; private set; }
    /// <summary>What Enter in an empty box, or "yes", takes: the open action, except right after a change, so a double Enter does nothing.</summary>
    public AskButton? EnterAction => Undo != null || JustDid ? null
        : EnterInstead ?? (OpenRun != null ? new AskButton(OpenLabel, OpenRun) : null);
    /// <summary>
    /// What Enter takes in place of the open action: a Help answer's Show More, so Enter reads on here, in the chat, and
    /// the open action (Read in Help) follows the buttons (docs/search-standard.md, rule 6).
    /// </summary>
    public AskButton? EnterInstead { get; set; }
    /// <summary>This reply reports something just done (a game started, a check run) with nothing to undo: still no Enter action.</summary>
    public bool JustDid { get; set; }
    /// <summary>What was asked for didn't happen, and the reply says so: the steps after it in a chain don't run.</summary>
    public bool Failed { get; set; }
    /// <summary>The "Also:" line: other answers the words might have meant, or related ones, each saying what it is.</summary>
    public List<AskAlso> AlsoItems { get; } = [];
    /// <summary>A reply that comes later (an answer from NVIDIA's site): shown under this one when it arrives.</summary>
    public Func<System.Threading.Tasks.Task<AskReply?>>? Then { get; set; }
    /// <summary>The setting's switch, top right of its card (docs/search-standard.md, rule 8); null for anything else.</summary>
    public AskSwitch? Switch { get; set; }
    /// <summary>Reverses what this reply did; null when there is nothing to undo.</summary>
    public Action? Undo { get; set; }
    /// <summary>What the undo says it reverses ("HDR off for The Witcher 3").</summary>
    public string UndoText { get; set; } = string.Empty;
    public List<AskTimelineRow>? Timeline { get; set; }
    /// <summary>The panel closes after this reply (a game started, a page opened).</summary>
    public bool ClosePanel { get; set; }
    /// <summary>With <see cref="ClosePanel"/>: focus goes back where it was, as Esc does, since nothing was opened to take it.</summary>
    public bool RestoreFocus { get; set; }
    /// <summary>Takes the place of the reply whose link gave it (Show More), instead of following it in the thread.</summary>
    public bool Replaces { get; set; }
    /// <summary>On a confirm card: the label of the button that goes ahead ("Turn On").</summary>
    public string ConfirmLabel { get; set; } = "Confirm";
    /// <summary>The subject this reply was about, carried for "it" and "and doom?".</summary>
    public object? Subject { get; set; }

    internal AskReply Line(string text, AskTone tone = AskTone.Normal) { Lines.Add(new AskLine(text, tone)); return this; }
    /// <summary>A line of a game's note, its links working as on the Notes tab.</summary>
    internal AskReply NoteLine(string text) { Lines.Add(new AskLine(text, Note: true)); return this; }
    /// <summary>One of your games, as a row that opens its Game Details (docs/search-standard.md, rule 14).</summary>
    internal AskReply GameRow(AskGame game, Action open, string? detail = null)
    {
        string grey = string.IsNullOrEmpty(detail) ? game.Entry.Category ?? string.Empty : detail;
        Lines.Add(new AskLine(grey.Length > 0 ? $"{game.Name} · {grey}" : game.Name,
            Row: new AskRow(game.Name, grey, () => { open(); return null; }, game.Card)));
        return this;
    }
    /// <summary>"and 4 more", muted, when a list of <paramref name="count"/> showed only <paramref name="shown"/>.</summary>
    internal AskReply More(int count, int shown) => count > shown ? Line($"and {count - shown} more", AskTone.Muted) : this;
    /// <summary>A heading with its items under it, each kept whole; <paramref name="fill"/> makes them examples, drawn as links.</summary>
    internal AskReply List(string heading, IEnumerable<string> items, bool fill = false) { Lines.Add(new AskLine(heading, AskTone.Normal, items.ToList(), fill)); return this; }
    /// <summary>A row of a two-column table: the label muted, the value beside it, lined up with the reply's other rows.</summary>
    internal AskReply Fact(string label, string value, AskTone tone = AskTone.Normal) { Lines.Add(new AskLine(value, tone, Label: label)); return this; }
    /// <summary>An action after the Enter one, a button. <paramref name="link"/>: it opens Help or a web page, drawn as a link.</summary>
    internal AskReply Button(string label, Func<AskReply?> run, bool stay = false, bool link = false) { Buttons.Add(new AskButton(label, run, stay, link)); return this; }
    /// <summary>The Enter action: opens the place the grey line names.</summary>
    internal AskReply Open(Func<AskReply?> run) { OpenRun = run; return this; }
    internal AskReply Open(Action run) { OpenRun = () => { run(); return null; }; return this; }
    /// <summary>
    /// The Enter action for a list of your games whose every condition is a Library filter: the Library with just those
    /// ticks on, so it shows the same games (docs/search-standard.md, rule 14). A list with a condition no filter has
    /// keeps a plain Open Library.
    /// </summary>
    internal AskReply ShowInLibrary(IAskHost host, IReadOnlyList<string> filterKeys, string? tab = null)
    {
        ShowsInLibrary = true;
        return Open(() => host.ShowInLibrary(filterKeys, tab));
    }
    /// <summary>An item on the "Also:" line; <paramref name="kind"/> says what it is ("Help", "setting", "game").</summary>
    internal AskReply AlsoOffer(string label, string kind, Func<AskReply?> run) { AlsoItems.Add(new AskAlso(label, kind, run)); return this; }

    private static AskReply Make(AskSourceKind kind, string where, string title, AskTone tone) => new() { Kind = kind, Where = where, Title = title, TitleTone = tone };

    /// <summary>The same reply again, to open out in its place (Show More): its words, actions and subject, never its Undo.</summary>
    internal AskReply OpenedOut()
    {
        var r = Make(Kind, Where, Title, TitleTone);
        r.Lines.AddRange(Lines);
        r.Buttons.AddRange(Buttons);
        r.AlsoItems.AddRange(AlsoItems);
        r.OpenRun = OpenRun;
        r.Subject = Subject;
        r.ConfirmLabel = ConfirmLabel;
        r.Switch = Switch;
        r.JustDid = JustDid;
        r.ShowsInLibrary = ShowsInLibrary;
        r.Timeline = Timeline;
        r.Replaces = true;
        return r;
    }
    /// <summary>"From Help · <paramref name="topic"/>": Enter reads it in Help.</summary>
    internal static AskReply FromHelp(string topic, string title, AskTone tone = AskTone.Normal) => Make(AskSourceKind.Help, topic, title, tone);
    /// <summary>"From your records · <paramref name="page"/>" (Play Stats, Activity &amp; History, Library): Enter opens the page.</summary>
    internal static AskReply FromRecords(string page, string title, AskTone tone = AskTone.Normal) => Make(AskSourceKind.Records, page, title, tone);
    /// <summary>"Setting · <paramref name="where"/>" (Page › Card, or a game's name › Edit Game section): Enter shows the setting.</summary>
    internal static AskReply Setting(string where, string title, AskTone tone = AskTone.Normal) => Make(AskSourceKind.Setting, where, title, tone);
    /// <summary>"Game · <paramref name="name"/>": an answer about the game itself; Enter opens its Game Details.</summary>
    internal static AskReply Game(string name, string title, AskTone tone = AskTone.Normal) => Make(AskSourceKind.Game, name, title, tone);
    /// <summary>"Page · <paramref name="where"/>" (System › PC Checks › Stutter Check): a page or tool; Enter opens it.</summary>
    internal static AskReply Page(string where, string title, AskTone tone = AskTone.Normal) => Make(AskSourceKind.Page, where, title, tone);
    /// <summary>Smart Search about itself: what it can do, which game you mean, a routine. No Enter action.</summary>
    internal static AskReply Smart(string title, AskTone tone = AskTone.Normal) => Make(AskSourceKind.Smart, string.Empty, title, tone);
    /// <summary>Short news, one grey line: "Undone: HDR off", "Opened Play Stats".</summary>
    internal static AskReply Status(string text) => Make(AskSourceKind.Status, string.Empty, text, AskTone.Muted);
}

/// <summary>One line Ask offers for what was typed.</summary>
internal sealed class AskItem
{
    /// <summary>Stable across runs, for learning and use counts: "setting:Controller|Use a game controller|on", "game.play|{id}".</summary>
    public required string Key { get; init; }
    public required string Title { get; init; }
    public string Detail { get; init; } = string.Empty;
    public required AskTier Tier { get; init; }
    /// <summary>The heading it is listed under (Games, Commands, Answers, Settings, Problems, Pages, Help, Did you mean).</summary>
    public required string Group { get; init; }
    public double Score { get; set; }
    /// <summary>Offered under "Did you mean" from a line that would run straight away; it is learned as that line.</summary>
    public bool Offered { get; init; }
    /// <summary>How it could be typed in full, for the grey completion and for learning.</summary>
    public string Phrase { get; init; } = string.Empty;
    /// <summary>What choosing it does. For Confirm items, what the confirm card's button does.</summary>
    public Func<AskReply>? Run { get; init; }
    /// <summary>Confirm items: the card shown before anything changes.</summary>
    public Func<AskReply>? Preview { get; init; }
    /// <summary>The game or tool it is about.</summary>
    public object? Subject { get; init; }
    /// <summary>For Find items: the Search everything result the host opens.</summary>
    public object? Hit { get; init; }
    /// <summary>Segoe Fluent Icons glyph.</summary>
    public string Glyph { get; init; } = Glyphs.Search;
    /// <summary>The command and slots that made it, so "and doom?" can run it again for another game.</summary>
    public AskRepeat? Repeat { get; init; }
    /// <summary>The words typed that it doesn't explain: it may be only part of what was asked for.</summary>
    public IReadOnlyList<string> Unread { get; set; } = [];
    /// <summary>"and doom?": a command by its nature, so its "?" doesn't make it a question.</summary>
    public bool FollowUp { get; set; }
    /// <summary>It runs straight away but changes nothing (it opens, shows, checks or copies): a question may run it too.</summary>
    public bool ChangesNothing { get; set; }

    public override string ToString() => $"{Group}: {Title} [{Tier}] {Score:0.00}";
}

/// <summary>Enough to make the same command again for another subject.</summary>
internal sealed record AskRepeat(string CommandId, string? Value, bool? On);

internal enum AskControlKind { Toggle, Choice, Action }

/// <summary>
/// A setting or button Ask can drive, read from the page that shows it, so a setting's command has the
/// label the page has. Turning it on or choosing a value goes through the control itself (as a click does),
/// so everything the click does - saving, Activity, follow-on changes - happens the same way.
/// </summary>
internal sealed class AskControl
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    /// <summary>The card heading it sits under ("Controller").</summary>
    public string Card { get; init; } = string.Empty;
    /// <summary>"Settings" or "System".</summary>
    public string Page { get; init; } = "Settings";
    public required AskControlKind Kind { get; init; }
    /// <summary>The label says "Disable …": on means the thing named is off.</summary>
    public bool Inverted { get; init; }
    public Func<bool>? IsOn { get; init; }
    public Action<bool>? SetOn { get; init; }
    /// <summary>A switch whose change finishes later (a System tweak: an administrator prompt, a registry write): used
    /// instead of <see cref="SetOn"/>, and the reply waits for it before saying whether it took.</summary>
    public Func<bool, System.Threading.Tasks.Task>? SetOnAsync { get; init; }
    public IReadOnlyList<string> Options { get; init; } = [];
    public Func<string?>? Current { get; init; }
    public Action<string>? Choose { get; init; }
    public Action? Invoke { get; init; }
    public AskTier Tier { get; init; } = AskTier.Do;
    /// <summary>The trade-off, admin or restart note shown on its confirm card.</summary>
    public string Note { get; init; } = string.Empty;
    /// <summary>Puts the control on screen, scrolled to and outlined.</summary>
    public Action? Show { get; init; }
    /// <summary>More words it answers to ("debug" for Verbose logging).</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];
    /// <summary>Whether it can be used now (a greyed-out control can't).</summary>
    public Func<bool>? Enabled { get; init; }
    /// <summary>The Help topic about it ("tweaks/hags", or its card's), so a Help answer can offer the setting itself.</summary>
    public string HelpTopic { get; init; } = string.Empty;
}

/// <summary>A game as Ask sees it: its entry, and the commands its card offers (the same the right-click menu runs).</summary>
internal sealed class AskGame
{
    public required AskNamed Named { get; init; }
    public required GameEntry Entry { get; init; }
    /// <summary>The card's command by property name ("LaunchCommand"), or null.</summary>
    public Func<string, ICommand?> Command { get; init; } = _ => null;
    public object? Card { get; init; }
    /// <summary>Whether it is running, read from its card each time when it has one (<see cref="RunningNow"/>): it can start or exit while Smart Search is open.</summary>
    public bool IsRunning { get => RunningNow?.Invoke() ?? field; init; }
    public bool IsSuspended { get => SuspendedNow?.Invoke() ?? field; init; }
    public Func<bool>? RunningNow { get; init; }
    public Func<bool>? SuspendedNow { get; init; }
    /// <summary>
    /// Suspending, closing, force closing and putting settings back finish later: whether the last one asked for was done,
    /// and the Library's own words for it. Null when nothing is under way.
    /// </summary>
    public Func<System.Threading.Tasks.Task<AskOutcome>?> Settled { get; init; } = () => null;
    public bool IsInstalled { get; init; } = true;
    public string Name => Named.Name;
    public override string ToString() => Name;
}

/// <summary>How a command that finishes later came out, in the Library's words ("DOOM wasn't suspended: it uses …").</summary>
internal sealed record AskOutcome(bool Done, string Message);

internal sealed class AskTool
{
    public required AskNamed Named { get; init; }
    public required ToolEntry Entry { get; init; }
    public Func<string, ICommand?> Command { get; init; } = _ => null;
    public object? Card { get; init; }
    public string Name => Named.Name;
}

/// <summary>
/// The graphics driver, as Hardware Specs shows it. <see cref="Check"/> asks NVIDIA (only NVIDIA can be asked);
/// <see cref="NewerFound"/> is what an earlier check found and is still newer than what is installed.
/// </summary>
internal sealed record AskDriver(string Gpu, string Vendor, string Version, DateTime? Date, string? NewerFound,
    Func<System.Threading.Tasks.Task<AskDriverCheck>>? Check, Action OpenDriverPage);

/// <summary>What a driver check found: <see cref="Newer"/> when a newer driver exists; the message Hardware Specs shows.</summary>
internal sealed record AskDriverCheck(bool Newer, bool Failed, string Message);

/// <summary>
/// A page, tab or Help topic Ask can go to. <see cref="IsAbout"/>: an About card, which says what a feature does rather
/// than where it is set, so a page, tab or setting with the same words comes first.
/// </summary>
internal sealed record AskPlace(string Id, string Title, string Words, string Detail, Action Go, string Glyph = Glyphs.OpenInNewWindow, bool IsHelp = false, bool IsAbout = false);

/// <summary>What Ask knows about the moment: what "this game" means, what was last talked about.</summary>
internal sealed class AskContext
{
    /// <summary>The game "this" means now: open in Game Details, picked in Showcase, selected, or running - first that applies.</summary>
    public AskGame? ThisGame { get; set; }
    /// <summary>Where <see cref="ThisGame"/> came from, for the label ("open in Game Details").</summary>
    public string ThisGameWhy { get; set; } = string.Empty;
    public AskGame? Running { get; set; }
    /// <summary>The subject of the last reply, for "it" and "and doom?"; forgotten after <see cref="CarryFor"/>.</summary>
    public object? Carried { get; set; }
    public AskRepeat? LastRepeat { get; set; }
    public DateTime CarriedAtUtc { get; set; }
    public string Page { get; set; } = string.Empty;
    public bool Controller { get; set; }
    public static readonly TimeSpan CarryFor = TimeSpan.FromMinutes(5);

    public bool CarriedIsFresh(DateTime utcNow) => Carried != null && utcNow - CarriedAtUtc <= CarryFor;

    /// <summary>
    /// The game "this" means; <paramref name="asked"/> as "it" or "that", the game of the last reply while it is fresh. As the
    /// Library has it now: null once it is removed.
    /// </summary>
    internal AskGame? GameNow(IAskHost host, bool asked)
    {
        var game = asked && CarriedIsFresh(DateTime.UtcNow) && Carried is AskGame carried ? carried : ThisGame;
        return game == null ? null : host.Games.FirstOrDefault(g => g.Named.Id == game.Named.Id);
    }
}

/// <summary>
/// What Ask reads and drives. The window provides it from its view models and pages; tests provide a fake.
/// Everything that changes something goes through the same commands and setters the buttons use.
/// </summary>
internal interface IAskHost
{
    IReadOnlyList<AskGame> Games { get; }
    IReadOnlyList<AskTool> Tools { get; }
    IReadOnlyList<AskControl> Controls { get; }
    IReadOnlyList<AskPlace> Places { get; }
    AppSettings Settings { get; }
    IReadOnlyList<PlaySession> Sessions { get; }
    IReadOnlyList<ActivityEntry> Activity { get; }
    /// <summary>What Activity &amp; History shows under NEEDS ATTENTION now.</summary>
    IReadOnlyList<AttentionItem> Attention => [];
    PcSummary? Pc { get; }
    /// <summary>Help's sections, for answering a question in Help's own words.</summary>
    IReadOnlyList<AskHelpSection> Help { get; }
    /// <summary>The main graphics card's driver, once System › Hardware Specs has read it; null until then.</summary>
    AskDriver? Driver { get; }
    /// <summary>Reads the hardware System › Hardware Specs shows, when it hasn't yet, so <see cref="Driver"/> is known.</summary>
    System.Threading.Tasks.Task LoadDriverAsync();
    DateTime NowLocal { get; }
    string Version { get; }

    /// <summary>The game's Steam store details TrayTrigger has cached, or null.</summary>
    SteamAppDetails? SteamDetails(AskGame game);
    /// <summary>What RAWG lists for a game, as stored on this PC: read when it has no Steam listing. Null when none is stored.</summary>
    RawgGameDetails? RawgDetails(AskGame game) =>
        game.Entry.RawgId > 0 && RawgService.TryGetCached(game.Entry.RawgId, out var details) ? details : null;

    /// <summary>What Search everything finds for the text, as Find lines (games first, as today).</summary>
    IReadOnlyList<AskItem> Find(string text);

    /// <summary>Starts a game the way Play does. <paramref name="withoutChanges"/>: Play Without Changes.</summary>
    void Play(AskGame game, bool withoutChanges);
    void OpenDetails(AskGame game, string? tab = null);
    /// <summary>Removes a game from the Library, its Undo offered there as always. Smart Search's card has asked, so nothing asks again. False when it couldn't.</summary>
    bool RemoveGame(AskGame game);
    /// <summary>Force closes a running game; the card has asked. False when it couldn't be asked to.</summary>
    bool ForceClose(AskGame game);
    /// <summary>Edit Game on the section with this heading, the field outlined.</summary>
    void EditGame(AskGame game, string? section = null);
    void EditTool(AskTool tool);
    void LaunchTool(AskTool tool);
    /// <summary>Saves the library after a game's fields were changed here, and refreshes its card.</summary>
    void SaveGame(AskGame game);
    void SaveTool(AskTool tool);
    void RunStutterCheck();
    void RunGamingCheck();
    /// <summary>The last Stutter Check and Gaming Check as the PC Checks tab shows them, or null before they have run.</summary>
    TrayTrigger.Services.StutterCheckReport? LastStutterCheck { get; }
    TrayTrigger.Services.StutterCheckReport? LastGamingCheck { get; }
    void ShowLibraryFilter(string text);
    /// <summary>
    /// The Library showing just the games an answer listed: All Games (or <paramref name="tab"/>), All Collections, an empty
    /// filter box, and only these Filters ticks on (a key such as feature:coop, or "!" and a key for its opposite). Saved
    /// like ticks the player made, with the Filters badge and Clear to undo them.
    /// </summary>
    void ShowInLibrary(IReadOnlyList<string> filterKeys, string? tab = null);
    void OpenHelp(string topicId);
}
