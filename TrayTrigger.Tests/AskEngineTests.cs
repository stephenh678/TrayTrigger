using System.IO;
using System.Windows.Input;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Services.Ask;

namespace TrayTrigger.Tests;

/// <summary>A library, a few settings and records for Ask TrayTrigger to read, with every action recorded instead of done.</summary>
internal sealed class FakeAskHost : IAskHost
{
    public List<string> Done { get; } = [];
    public List<AskGame> GameList { get; } = [];
    public List<AskTool> ToolList { get; } = [];
    public List<AskControl> ControlList { get; } = [];
    public List<AskPlace> PlaceList { get; } = [];
    public List<PlaySession> SessionList { get; } = [];
    public List<ActivityEntry> ActivityList { get; } = [];
    public Dictionary<string, bool> Switches { get; } = [];
    public Dictionary<string, SteamAppDetails> Details { get; } = [];

    public IReadOnlyList<AskGame> Games => GameList;
    public IReadOnlyList<AskTool> Tools => ToolList;
    public IReadOnlyList<AskControl> Controls => ControlList;
    public IReadOnlyList<AskPlace> Places => PlaceList;
    public AppSettings Settings { get; } = new();
    public IReadOnlyList<PlaySession> Sessions => SessionList;
    public IReadOnlyList<ActivityEntry> Activity => ActivityList;
    public List<AttentionItem> AttentionList { get; } = [];
    public IReadOnlyList<AttentionItem> Attention => AttentionList;
    public AskDriver? Driver { get; set; }
    public IReadOnlyList<AskHelpSection> Help { get; set; } = AskHelp.Sections;
    public System.Threading.Tasks.Task LoadDriverAsync() => System.Threading.Tasks.Task.CompletedTask;
    public PcSummary? Pc { get; set; } = new() { Cpu = "AMD Ryzen 7 7800X3D", CpuCores = 8, Gpu = "NVIDIA GeForce RTX 4080", GpuMemoryGb = 16, InstalledRamGb = 32, Os = "Windows 11", Motherboard = "ASUS ROG STRIX B650-A GAMING WIFI", Bios = "3222 (Mar 4, 2026)" };
    public DateTime NowLocal { get; set; } = new(2026, 12, 13, 21, 0, 0);
    public string Version => "2.3.0-beta.1";

    public FakeAskHost(string? runningId = null)
    {
        if (runningId != null) Running.Add(runningId);
        foreach (var (id, name, store) in new[]
        {
            ("w3", "The Witcher 3: Wild Hunt", "steam"), ("rdr2", "Red Dead Redemption 2", "steam"), ("doom", "DOOM: The Dark Ages", "steam"),
            ("doom16", "DOOM", "steam"), ("botw", "Breath of the Wild", "local"), ("ds3", "Dark Souls III", "steam"), ("ow", "Outer Wilds", "steam"),
            ("tow", "The Outer Worlds", "epic"), ("hades", "Hades II", "steam"), ("cp", "Cyberpunk 2077", "gog"), ("ori", "Ori and the Blind Forest", "steam"),
        })
            AddGame(id, name, store == "steam");
        Game("rdr2").Entry.LastPlayed = new DateTime(2026, 12, 12, 20, 0, 0, DateTimeKind.Utc);
        Details["hades"] = new SteamAppDetails { PlayModes = ["Single-player", "Online Co-op"] };
        AddSwitch("Game Mode", "Windows Game Mode");
        string size = "100%";
        ControlList.Add(new AskControl
        {
            Id = "Settings|Appearance|Text size", Label = "Text size", Card = "Appearance", Kind = AskControlKind.Choice, Options = ["100%", "115%", "130%"],
            Current = () => size, Choose = v => size = v,
        });
        AddSwitch("Library View", "Playtime");
        ControlList.Add(new AskControl { Id = "Settings|Diagnostic Logging|Copy Diagnostic Info", Label = "Copy Diagnostic Info", Card = "Diagnostic Logging", Kind = AskControlKind.Action, Invoke = () => Done.Add("copied") });
        ToolList.Add(new AskTool { Named = new AskNamed("amazon", "Amazon Games"), Entry = new ToolEntry { Id = "amazon", Name = "Amazon Games", TargetPath = @"C:\Amazon\Amazon Games.exe" } });
        ToolList.Add(new AskTool { Named = new AskNamed("discord", "Discord"), Entry = new ToolEntry { Id = "discord", Name = "Discord", TargetPath = @"C:\Discord\Discord.exe" } });
        AddSwitch("Controller", "Use a game controller in the Library");
        AddSwitch("Diagnostic Logging", "Verbose logging", ["debug logging"]);
        AddSwitch("Updates", "Get pre-release (beta) updates");
        AddSwitch("Window & Tray Icon", "Start with Windows");
        ControlList.Add(new AskControl
        {
            Id = "System|Input|Disable Mouse Acceleration (Enhanced Pointer Precision)", Label = "Disable Mouse Acceleration (Enhanced Pointer Precision)", Card = "Input", Page = "System",
            Kind = AskControlKind.Toggle, Inverted = true, Tier = AskTier.Confirm, Note = "Turns off Windows' pointer acceleration.",
            IsOn = () => Switches.GetValueOrDefault("mouse"), SetOn = v => { Switches["mouse"] = v; Done.Add("mouse=" + v); },
        });
        ControlList.Add(new AskControl
        {
            Id = "System|GPU|Hardware-Accelerated GPU Scheduling (HAGS)", Label = "Hardware-Accelerated GPU Scheduling (HAGS)", Card = "GPU", Page = "System",
            Kind = AskControlKind.Toggle, Tier = AskTier.Confirm, IsOn = () => Switches.GetValueOrDefault("hags", true), SetOn = v => { Switches["hags"] = v; Done.Add("hags=" + v); },
        });
        ControlList.Add(new AskControl
        {
            Id = "System|Optimized Profile|Enable HDR", Label = "Enable HDR", Card = "Optimized Profile", Page = "System",
            Kind = AskControlKind.Toggle, IsOn = () => Switches.GetValueOrDefault("hdrprofile", true), SetOn = v => { Switches["hdrprofile"] = v; Done.Add("hdrprofile=" + v); },
        });
        string theme = "Midnight";
        ControlList.Add(new AskControl
        {
            Id = "Settings|Appearance|Theme", Label = "Theme", Card = "Appearance", Kind = AskControlKind.Choice, Options = ["Midnight", "Abyssal", "Daylight"],
            Current = () => theme, Choose = v => { theme = v; Done.Add("theme=" + v); },
        });
        ControlList.Add(new AskControl { Id = "Settings|Updates|Check for Updates", Label = "Check for Updates", Card = "Updates", Kind = AskControlKind.Action, Invoke = () => Done.Add("check") });
        ControlList.Add(new AskControl { Id = "Settings|NVIDIA DLSS|Put back the DLSS settings of every game", Label = "Put back the DLSS settings of every game", Card = "NVIDIA DLSS", Kind = AskControlKind.Action, Aliases = ["dlss override"], Invoke = () => Done.Add("dlss put back") });
        ControlList.Add(new AskControl { Id = "Settings|Reset Settings|Reset to Defaults", Label = "Reset to Defaults", Card = "Reset Settings", Kind = AskControlKind.Action, Tier = AskTier.Open, Show = () => Done.Add("show reset") });
        PlaceList.Add(new AskPlace("page.Settings", "Settings", "options preferences", "Page", () => Done.Add("go settings")));
        PlaceList.Add(new AskPlace("page.PlayStats", "Play Stats", "statistics", "Page", () => Done.Add("go stats")));
        PlaceList.Add(new AskPlace("mode.fullscreen", "Fullscreen mode", "couch tv", "Mode", () => Done.Add("go fullscreen")));
        PlaceList.Add(new AskPlace("mode.desktop", "Desktop mode", "desktop", "Mode", () => Done.Add("go desktop")));
        PlaceList.Add(new AskPlace("card.NVIDIA DLSS", "NVIDIA DLSS", "dlss nvidia", "Settings › Launching", () => Done.Add("go dlss")));
        PlaceList.Add(new AskPlace("help.profiles/hdr", "HDR per game", "hdr", "Help", () => Done.Add("help hdr"), IsHelp: true));
        PlaceList.Add(new AskPlace("help.library/notes", "Notes on a game", "library", "Help", () => Done.Add("help notes"), IsHelp: true));
        foreach (string card in new[] { "Graphics", "Processor", "Memory", "Drives" })
            PlaceList.Add(new AskPlace("card." + card, card, string.Empty, "System › Hardware Specs", () => Done.Add("go " + card)));
    }

    /// <summary>The games running and suspended now, by id.</summary>
    public HashSet<string> Running { get; } = [];
    public HashSet<string> Suspended { get; } = [];
    /// <summary>How suspending or closing a game comes out, when a test has it finish later; null: at once, and done.</summary>
    public AskOutcome? SettledAs { get; set; }
    /// <summary>Whether a game can be removed or force closed.</summary>
    public bool CanRemove { get; set; } = true;

    public AskGame AddGame(string id, string name, bool steam, DateTime? lastPlayed = null)
    {
        var entry = new GameEntry { Id = id, Name = name, IsSteamGame = steam, ExecutablePath = $@"C:\Games\{id}\game.exe", LastPlayed = lastPlayed };
        AskGame game = null!;
        game = new AskGame
        {
            Named = new AskNamed(id, name, lastPlayed), Entry = entry,
            RunningNow = () => Running.Contains(id), SuspendedNow = () => Suspended.Contains(id),
            Settled = () => SettledAs is { } outcome ? System.Threading.Tasks.Task.FromResult(outcome) : null,
            Command = cmd => new FakeCommand(p =>
            {
                Done.Add($"{cmd}:{id}" + (p != null ? ":" + p : string.Empty));
                switch (cmd)
                {
                    case "ToggleFavoriteCommand": entry.IsFavorite = !entry.IsFavorite; break;
                    case "ToggleHiddenCommand": entry.IsHidden = !entry.IsHidden; break;
                    case "SetProfileCommand": entry.PerformanceProfile = (PerformanceProfileMode)p!; break;
                    case "SetCpuAffinityCommand": entry.CpuAffinity = (CpuAffinityMode)p!; break;
                    case "ToggleRunAsAdminCommand": entry.RunAsAdmin = !entry.RunAsAdmin; break;
                    case "ToggleCloseLauncherCommand": entry.CloseLauncherOnExit = !entry.CloseLauncherOnExit; break;
                    case "ToggleSuspendCommand" when SettledAs is not { Done: false }: if (!Suspended.Remove(id)) Suspended.Add(id); break;
                }
            }),
        };
        GameList.Add(game);
        return game;
    }

    private void AddSwitch(string card, string label, string[]? aliases = null) => ControlList.Add(new AskControl
    {
        Id = $"Settings|{card}|{label}", Label = label, Card = card, Kind = AskControlKind.Toggle, Aliases = aliases ?? [],
        IsOn = () => Switches.GetValueOrDefault(label), SetOn = v => { Switches[label] = v; Done.Add(label + "=" + v); },
    });

    public AskGame Game(string id) => GameList.First(g => g.Named.Id == id);

    public SteamAppDetails? SteamDetails(AskGame game) => Details.GetValueOrDefault(game.Named.Id);
    /// <summary>What RAWG lists for a game, by its id; none unless a test sets it.</summary>
    public Dictionary<string, RawgGameDetails> Rawg { get; } = new();
    public RawgGameDetails? RawgDetails(AskGame game) => Rawg.GetValueOrDefault(game.Named.Id);
    /// <summary>What the window's search finds for the words; none unless a test sets it.</summary>
    public Func<string, IReadOnlyList<AskItem>> FindLines { get; set; } = _ => [];
    public IReadOnlyList<AskItem> Find(string text) => FindLines(text);
    public void Play(AskGame game, bool withoutChanges) => Done.Add((withoutChanges ? "playclean:" : "play:") + game.Named.Id);
    public void OpenDetails(AskGame game, string? tab = null) => Done.Add($"details:{game.Named.Id}:{tab}");
    public bool RemoveGame(AskGame game) { if (CanRemove) Done.Add("removed:" + game.Named.Id); return CanRemove; }
    public bool ForceClose(AskGame game) { if (CanRemove) Done.Add("forceclosed:" + game.Named.Id); return CanRemove; }
    public void EditGame(AskGame game, string? section = null) => Done.Add($"edit:{game.Named.Id}:{section}");
    public void EditTool(AskTool tool) => Done.Add("edittool:" + tool.Named.Id);
    public void LaunchTool(AskTool tool) => Done.Add("tool:" + tool.Named.Id);
    public void SaveGame(AskGame game) => Done.Add("save:" + game.Named.Id);
    public void SaveTool(AskTool tool) => Done.Add("savetool:" + tool.Named.Id);
    public void RunStutterCheck() => Done.Add("stuttercheck");
    public void RunGamingCheck() => Done.Add("gamingcheck");
    public TrayTrigger.Services.StutterCheckReport? LastStutterCheck { get; set; }
    public TrayTrigger.Services.StutterCheckReport? LastGamingCheck { get; set; }
    public void ShowLibraryFilter(string text) => Done.Add("filter:" + text);
    public void ShowInLibrary(IReadOnlyList<string> filterKeys, string? tab = null) => Done.Add($"library:{tab}:{string.Join(",", filterKeys)}");
    public void OpenHelp(string topicId) => Done.Add("help:" + topicId);

    private sealed class FakeCommand(Action<object?> run) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => run(parameter);
    }
}

public class AskEngineTests
{
    internal static (AskEngine Engine, FakeAskHost Host) New() { var host = new FakeAskHost(); return (new AskEngine(host), host); }

    private static AskItem Top(AskEngine engine, string text) => engine.Ask(text, includeFind: false).FirstOrDefault()
        ?? throw new Xunit.Sdk.XunitException($"Nothing for \"{text}\"");

    [Theory]
    [InlineData("rdr2", "rdr2")]
    [InlineData("red dead", "rdr2")]
    [InlineData("witcher3", "w3")]
    [InlineData("witcher", "w3")]
    [InlineData("the witcher 3", "w3")]
    [InlineData("botw", "botw")]
    [InlineData("dark souls 3", "ds3")]
    [InlineData("cyberpnk 2077", "cp")]
    [InlineData("hades 2", "hades")]
    public void Names_AreFoundTheWayPeopleTypeThem(string typed, string id)
    {
        var host = new FakeAskHost();
        var best = AskNames.Best(AskNames.Match(AskText.NameWords(typed), host.Games.Select(g => g.Named)));
        Assert.Single(best);
        Assert.Equal(id, best[0].Item.Id);
    }

    [Fact]
    public void Possessives_AreTheWordItself() => Assert.Equal("disable nagle algorithm", AskText.Clean("Disable Nagle's Algorithm"));

    [Fact]
    public void Choices_PickTheOptionTheWordsFitBest()
    {
        var host = new FakeAskHost();
        string theme = "Midnight";
        host.ControlList.Add(new AskControl
        {
            Id = "Settings|Appearance|Accent", Label = "Accent", Card = "Appearance", Kind = AskControlKind.Choice,
            Options = ["Abyssal", "My Abyssal (yours)", "My Abyssal 2 (yours)"], Current = () => theme, Choose = v => theme = v,
        });
        var engine = new AskEngine(host);
        var lines = engine.Ask("accent abyssal ", includeFind: false).Where(i => i.Key.StartsWith("control|Settings|Appearance|Accent", StringComparison.Ordinal)).ToList();
        Assert.Single(lines);
        Assert.EndsWith("|Abyssal", lines[0].Key);
    }

    [Fact]
    public void Settings_AreNotMatchedOnWordsEveryLabelShares()
    {
        var (engine, _) = New();
        Assert.DoesNotContain(engine.Ask("hdr on for this game ", includeFind: false), i => i.Key.StartsWith("control|Settings|Controller", StringComparison.Ordinal));
    }

    [Fact]
    public void ThisGame_WithNoGame_AsksWhichGame()
    {
        var (engine, _) = New();
        Assert.Equal("thisgame?", engine.Ask("hdr on for this game ", includeFind: false)[0].Key);
    }

    /// <summary>"it" and "that" about something else don't ask which game; with nothing else unread they still do.</summary>
    [Theory]
    [InlineData("hdr on for it", true)]
    [InlineData("my games keep stuttering and i hate it", false)]
    [InlineData("a launcher that shows my game stats", false)]
    public void ThisGame_ItOrThat_AsksOnlyWhenNothingElseIsUnread(string typed, bool asks)
    {
        var (engine, _) = New();
        Assert.Equal(asks, engine.Ask(typed, includeFind: false).FirstOrDefault()?.Key == "thisgame?");
    }

    [Theory]
    [InlineData("how can i tell if my driver is current")]
    [InlineData("do i need a newer gpu driver")]
    public void Driver_QuestionsInOwnWords_FindTheDriverAnswer(string typed)
    {
        var (engine, _) = New();
        Assert.Equal("driver", engine.Ask(typed, includeFind: false)[0].Key);
    }

    /// <summary>A chain is things to do: a half that is only an answer or a problem means the words are a question.</summary>
    [Fact]
    public void Chain_NeedsEveryHalfToBeAnAction()
    {
        var (engine, _) = New();
        Assert.DoesNotContain(engine.Ask("open discord and my game stutters", includeFind: false), i => i.Key.StartsWith("chain|", StringComparison.Ordinal));
    }

    /// <summary>A button found by its card's words but not its verb is the subject, not the button.</summary>
    [Fact]
    public void ActionButton_WithoutItsVerb_IsNotFoundByItsCardsWords()
    {
        var (engine, _) = New();
        Assert.DoesNotContain(engine.Ask("dlss override for every game", includeFind: false), i => i.Key.Contains("Put back the DLSS", StringComparison.Ordinal));
        Assert.Contains(engine.Ask("put back the dlss settings", includeFind: false), i => i.Key.Contains("Put back the DLSS", StringComparison.Ordinal));
    }

    /// <summary>Another way to say what a button does still finds it: a verb isn't a word about something else.</summary>
    [Theory]
    [InlineData("enable the performance preset", "Apply Performance Preset")]
    [InlineData("turn on the performance preset", "Apply Performance Preset")]
    [InlineData("update all game info", "Refresh All Game Info")]
    public void ActionButton_OtherWaysToSayIt_FindTheButton(string typed, string label)
    {
        var host = new FakeAskHost();
        foreach (string button in new[] { "Apply Performance Preset", "Refresh All Game Info" })
            host.ControlList.Add(new AskControl { Id = "System|Tools|" + button, Label = button, Card = "Tools", Kind = AskControlKind.Action, Invoke = () => { } });
        Assert.Contains(new AskEngine(host).Ask(typed, includeFind: false), i => i.Key == "control|System|Tools|" + label);
    }

    /// <summary>
    /// In a list of every installed font, a word many fonts share ("text", "ui") names none of them by itself, and every
    /// typed font word is read, not only the first.
    /// </summary>
    [Theory]
    [InlineData("text font", null)]
    [InlineData("change the text font to arial", "Arial")]
    [InlineData("font javanese", "Javanese Text")]
    [InlineData("font segoe ui light", "Segoe UI Light")]
    [InlineData("font arial black", "Arial Black")]
    public void FontList_ReadsTheFontNamed(string typed, string? font)
    {
        var host = new FakeAskHost();
        string[] fonts = ["Arial", "Arial Black", "Javanese Text", "Myanmar Text", "Nirmala Text", "Sitka Text", "Segoe UI", "Segoe UI Light", "Segoe UI Black"];
        host.ControlList.Add(new AskControl
        {
            Id = "Settings|Appearance|Font", Label = "Font", Card = "Appearance", Kind = AskControlKind.Choice,
            Options = [.. fonts, .. Enumerable.Range(1, 40).Select(i => "Filler Face " + i)], Current = () => "Segoe UI", Choose = _ => { },
        });
        var picks = new AskEngine(host).Ask(typed, includeFind: false).Where(i => i.Key.StartsWith("control|Settings|Appearance|Font|", StringComparison.Ordinal)).ToList();
        if (font == null) Assert.Empty(picks);
        else Assert.Equal("control|Settings|Appearance|Font|" + font, Assert.Single(picks).Key);
    }

    /// <summary>A long run of numbers is answered with its range, not its first dozen.</summary>
    [Fact]
    public void NumberChoices_AreAnsweredWithTheirRange()
    {
        var host = new FakeAskHost();
        host.ControlList.RemoveAll(c => c.Label == "Text size");
        host.ControlList.Add(new AskControl
        {
            Id = "Settings|Appearance|Text size", Label = "Text size", Card = "Appearance", Kind = AskControlKind.Choice,
            Options = [.. Enumerable.Range(90, 61).Select(i => i + "%")], Current = () => "100%", Choose = _ => { },
        });
        var answer = new AskEngine(host).Ask("text size", includeFind: false).First(i => i.Key == "control|Settings|Appearance|Text size?");
        Assert.Contains(answer.Run!().Lines, l => l.Text == "Choices" && l.Items is ["90% to 150%"]);
    }

    /// <summary>"app" alone names no tool either, though many tool names have it ("EA app").</summary>
    [Theory]
    [InlineData("open the app", false)]
    [InlineData("open ea app", true)]
    public void ToolNames_AreNotMatchedOnAppAlone(string typed, bool launches)
    {
        var host = new FakeAskHost();
        host.ToolList.Add(new AskTool { Named = new AskNamed("ea", "EA app"), Entry = new ToolEntry { Id = "ea", Name = "EA app", TargetPath = @"C:\EA\EADesktop.exe" } });
        Assert.Equal(launches, new AskEngine(host).Ask(typed, includeFind: false).Any(i => i.Key == "tool.launch|ea"));
    }

    /// <summary>
    /// A problem's words are compared with the words as folded ("fullscreen" is read as fullscreenmode, "monitor" as
    /// display): a word listed only in a form folding changes never matches.
    /// </summary>
    [Fact]
    public void ProblemWords_AreListedAsTheyAreRead()
    {
        var host = new FakeAskHost();
        foreach (var command in AskCatalogue.All(host, new AskEngine(host)).Where(c => c.Id.StartsWith("problem.", StringComparison.Ordinal)))
        {
            var listed = command.Words.Concat(command.Also).ToHashSet(StringComparer.Ordinal);
            foreach (string word in listed)
                Assert.True(AskText.Fold(word).All(listed.Contains), $"{command.Id}: \"{word}\" is read as \"{string.Join(' ', AskText.Fold(word))}\", which it doesn't list");
        }
        foreach (string word in AskCatalogue.DoingWords)
            Assert.Equal([word], AskText.Fold(word));
    }

    /// <summary>Windows' own other names for settings read as those settings.</summary>
    [Theory]
    [InlineData("game dvr", "gamebar captures")]
    [InlineData("focus assist", "do not disturb")]
    [InlineData("graphics preference", "gpu preference")]
    public void WindowsOtherNames_FoldToTheSetting(string typed, string folded) =>
        Assert.Equal(folded, string.Join(' ', AskText.Fold(AskText.Clean(typed))));

    [Theory]
    [InlineData("game audio comes out of my monitor instead of headphones")]
    [InlineData("sound goes through my speakers instead of my headset")]
    public void Sound_InOwnWords_IsTheSoundProblem(string typed)
    {
        var (engine, _) = New();
        Assert.StartsWith("problem.sound", engine.Ask(typed, includeFind: false)[0].Key);
    }

    [Theory]
    [InlineData("windows notifications keep popping up during my game")]
    [InlineData("toast banners show while gaming in borderless")]
    public void Notifications_InOwnWords_IsTheNotificationsProblem(string typed)
    {
        var (engine, _) = New();
        Assert.StartsWith("problem.notifications", engine.Ask(typed, includeFind: false)[0].Key);
    }

    /// <summary>"game" or "games" alone names no tool, however many tool names have it.</summary>
    [Theory]
    [InlineData("open a game", false)]
    [InlineData("some games still run on the wrong cores", false)]
    [InlineData("open amazon games", true)]
    public void ToolNames_AreNotMatchedOnGameAlone(string typed, bool launches) =>
        Assert.Equal(launches, New().Item1.Ask(typed, includeFind: false).Any(i => i.Key == "tool.launch|amazon"));

    /// <summary>An on inside a sentence is a word; at the end it is a command, which a problem isn't.</summary>
    [Theory]
    [InlineData("how to reduce fan noise on my gaming laptop", true)]
    [InlineData("controller on", false)]
    public void Problems_ReadAnOnInsideASentence(string typed, bool problem) =>
        Assert.Equal(problem, New().Item1.Ask(typed, includeFind: false).Any(i => i.Key.StartsWith("problem.", StringComparison.Ordinal)));

    [Fact]
    public void Names_NearTiesAreNeverPicked()
    {
        var host = new FakeAskHost();
        // "doom" is DOOM exactly; "outer" names both Outer Wilds and The Outer Worlds equally.
        Assert.Equal("doom16", AskNames.Best(AskNames.Match(["doom"], host.Games.Select(g => g.Named)))[0].Item.Id);
        var outer = AskNames.Best(AskNames.Match(["outer"], host.Games.Select(g => g.Named)));
        Assert.Equal(2, outer.Count);
    }

    [Theory]
    [InlineData("play rdr2", "game.play|rdr2")]
    [InlineData("launch the witcher 3", "game.play|w3")]
    [InlineData("start botw", "game.play|botw")]
    [InlineData("play ori and the blind forest", "game.play|ori")]
    [InlineData("play witcher?", "game.preview|w3")]
    [InlineData("what will doom the dark ages change", "game.preview|doom")]
    [InlineData("profile aggressive for rdr2", "game.profile|rdr2|aggressive")]
    [InlineData("set cyberpunk to optimized", "game.profile|cp|optimized")]
    [InlineData("hdr on for the witcher 3", "game.hdr|w3|On")]
    [InlineData("turn off auto hdr for hades 2", "game.autohdr|hades|Off")]
    [InlineData("cores vcache rdr2", "game.cores|rdr2|vcache")]
    [InlineData("favorite hades 2", "game.favorite|hades|True")]
    [InlineData("hide cyberpunk", "game.hide|cp|True")]
    [InlineData("controller on", "control|Settings|Controller|Use a game controller in the Library|True")]
    [InlineData("enable debug logging", "control|Settings|Diagnostic Logging|Verbose logging|True")]
    [InlineData("turn on betas", "control|Settings|Updates|Get pre-release (beta) updates|True")]
    [InlineData("mouse acceleration off", "control|System|Input|Disable Mouse Acceleration (Enhanced Pointer Precision)|True")]
    [InlineData("hags off", "control|System|GPU|Hardware-Accelerated GPU Scheduling (HAGS)|False")]
    [InlineData("theme abyssal", "control|Settings|Appearance|Theme|Abyssal")]
    [InlineData("check for updates", "control|Settings|Updates|Check for Updates")]
    [InlineData("my game stutters", "problem.stutter|")]
    [InlineData("doom the dark ages won't start", "problem.wontstart|doom")]
    [InlineData("sound comes out of my tv", "problem.sound|")]
    [InlineData("is my pc back to normal", "activity.normal")]
    [InlineData("what can i ask", "examples")]
    [InlineData("open settings", "place|page.Settings")]
    [InlineData("couch time", "routine.couch")]
    [InlineData("how many games", "library.count")]
    [InlineData("biggest games", "library.size")]
    [InlineData("my gpu", "hardware|gpu")]
    [InlineData("motherboard", "hardware|motherboard")]
    [InlineData("what motherboard do i have", "hardware|motherboard")]
    [InlineData("my mobo", "hardware|motherboard")]
    [InlineData("bios version", "hardware|bios")]
    [InlineData("what bios do i have", "hardware|bios")]
    [InlineData("motherboard bios", "hardware|bios")]
    [InlineData("who made doom the dark ages", "facts|developer|doom")]
    [InlineData("when did rdr2 come out", "facts|released|rdr2")]
    [InlineData("who developed hades 2", "facts|developer|hades")]
    [InlineData("games hitch the first time a level loads", "problem.stutter|")]
    [InlineData("fire up rdr2", "game.play|rdr2")]
    [InlineData("kick off cyberpunk", "game.play|cp")]
    [InlineData("boot up the witcher 3", "game.play|w3")]
    [InlineData("get rid of hades 2", "game.remove|hades")]
    [InlineData("what's eating my disk", "library.size")]
    [InlineData("which games take up the most space", "library.size")]
    [InlineData("did my pc go back to how it was", "activity.normal")]
    [InlineData("make doom the dark ages go as fast as possible", "game.profile|doom|aggressive")]
    [InlineData("turn off the thing that speeds up my mouse", "control|System|Input|Disable Mouse Acceleration (Enhanced Pointer Precision)|True")]
    public void Phrasings_FindTheRightLine(string typed, string keyStart)
    {
        var (engine, _) = New();
        var top = Top(engine, typed + " ");
        Assert.StartsWith(keyStart, top.Key);
    }

    [Theory]
    [InlineData("stats this week", "stats||this week")]
    [InlineData("how long rdr2 this month", "stats|rdr2|this month")]
    [InlineData("what did i play yesterday", "stats||yesterday")]
    [InlineData("most played", "stats||all time|True")]
    [InlineData("total hours played", "stats||all time")]
    [InlineData("how many hours have i played overall", "stats||all time")]
    [InlineData("what changed last night", "activity.change||last night")]
    [InlineData("any problems this week", "activity.problem||this week")]
    [InlineData("any problems today", "activity.problem||today")]
    [InlineData("is my pc back to normal", "activity.normal")]
    public void Questions_ReadTheirPeriod(string typed, string keyStart)
    {
        var (engine, _) = New();
        Assert.StartsWith(keyStart, Top(engine, typed + " ").Key);
    }

    [Theory]
    [InlineData("how long devil may cry 5", "stats|dmc|all time")]
    [InlineData("how long sun haven", "stats|sun|all time")]
    [InlineData("how long devil may cry 5 last month", "stats|dmc|last month")]
    [InlineData("what changed for devil may cry 5", "activity.change|dmc|the last 24 hours")]
    public void DateWords_InAGamesName_AreTheName(string typed, string keyStart)
    {
        var (engine, host) = New();
        host.AddGame("dmc", "Devil May Cry 5", true);
        host.AddGame("sun", "Sun Haven", true);
        engine.Reload();
        Assert.StartsWith(keyStart, Top(engine, typed + " ").Key);
    }

    /// <summary>
    /// Every card about a switch offers the same three things, however it was asked: Show Setting, its switch as its page
    /// has it, and Show More when Help has its page, which opens Help's words here with Read in Help in its place. "power
    /// throttling", "enable hdr" while on, and a Windows tweak alike.
    /// </summary>
    [Theory]
    [InlineData("power throttling", true)]
    [InlineData("is power throttling on?", true)]
    [InlineData("disable power throttling", true)]
    [InlineData("power throttling off", true)]
    [InlineData("power throttling on", false)]
    [InlineData("hags", true)]
    [InlineData("hags on", true)]
    public void SettingCards_OfferShowSwitchAndHelp_AlikeEveryWay(string typed, bool card)
    {
        var (engine, host) = New();
        bool on = true;
        host.ControlList.Add(new AskControl
        {
            Id = "System|Optimized Profile|Exempt the Game From Power Throttling", Label = "Exempt the Game From Power Throttling", Card = "Optimized Profile", Page = "System",
            Kind = AskControlKind.Toggle, Inverted = AskCatalogue.NamedInReverse("Exempt the Game From Power Throttling"), IsOn = () => on, SetOn = v => on = v, HelpTopic = "profiles/power_throttling", Show = () => { },
        });
        engine.Reload();
        var top = Top(engine, typed + " ");
        if (!card)
        {
            // Asked the other way: the change itself, which Enter makes; its reply is the same card, changed.
            Assert.Equal(AskTier.Do, top.Tier);
            var changed = top.Run!();
            Assert.False(on);
            Assert.Equal("Exempt the Game From Power Throttling is now off", changed.Title);
            Assert.False(changed.Switch!.On);
            return;
        }
        var reply = top.Run!();
        Assert.Equal("Show Setting", reply.OpenLabel);
        Assert.NotNull(reply.Switch);
        Assert.DoesNotContain(reply.Buttons, b => b.Label.StartsWith("Turn ", StringComparison.Ordinal));
        if (!typed.Contains("throttling")) return;
        Assert.DoesNotContain(reply.Buttons, b => b.Label == "Read in Help");
        var opened = reply.Buttons.Single(b => b.Label == "Show More").Run()!;
        Assert.True(opened.Replaces);
        Assert.Equal(reply.Title, opened.Title);
        Assert.Equal("Show Setting", opened.OpenLabel);
        Assert.Equal(reply.Buttons.Select(b => b.Label == "Show More" ? "Read in Help" : b.Label), opened.Buttons.Select(b => b.Label));
        Assert.NotNull(opened.Switch);
        Assert.True(opened.Lines.Count > reply.Lines.Count, "Show More opens Help's words out under the card.");
        opened.Buttons.Single(b => b.Label == "Read in Help").Run();
        Assert.Contains(host.Done, d => d.StartsWith("help:profiles/power_throttling", StringComparison.Ordinal));
    }

    /// <summary>
    /// Every problem's reply offers the Help that covers it, as Show More, or on its "Also:" line when the row is full
    /// (docs/search-standard.md, rule 13).
    /// </summary>
    [Theory]
    [InlineData("my game stutters")]
    [InlineData("rdr2 won't start")]
    [InlineData("my game won't start")]
    [InlineData("sound comes out of my tv")]
    [InlineData("rdr2 sound comes out of my tv")]
    [InlineData("my colours look grey")]
    [InlineData("rdr2 opens on the wrong monitor")]
    [InlineData("my mouse leaves the game")]
    [InlineData("launcher pops up")]
    [InlineData("discord runs while i play")]
    [InlineData("rdr2 low fps")]
    [InlineData("fan is loud")]
    [InlineData("notifications pop up while i play")]
    [InlineData("my controller doesn't work")]
    [InlineData("where did my game go")]
    public void EveryProblem_OffersItsHelp(string typed)
    {
        var (engine, _) = New();
        var item = engine.Ask(typed + " ", includeFind: false).First(i => i.Key.StartsWith("problem.", StringComparison.Ordinal));
        var reply = item.Run!();
        Assert.True(reply.Buttons.Any(b => b.Label == "Show More") || reply.AlsoItems.Any(a => a.Kind == "Help"), typed);
        Assert.DoesNotContain("Your game mouse", item.Title, StringComparison.Ordinal);
    }

    /// <summary>
    /// A game's settings answer as a setting's card does (docs/search-standard.md, rule 8): Show Setting, its other choices as
    /// buttons (the one other as Turn On, two or more behind Change), and Help as Show More; the same when already as asked.
    /// </summary>
    [Theory]
    [InlineData("profile rdr2", "Change")]
    [InlineData("profile off rdr2", "Change")]
    [InlineData("hdr rdr2", "Change")]
    [InlineData("auto hdr rdr2", "Change")]
    [InlineData("dlss rdr2", "Turn On")]
    [InlineData("admin rdr2", "Turn On")]
    public void GameSettings_OfferTheirChoicesAndHelp(string typed, string change)
    {
        var (engine, host) = New();
        var reply = Top(engine, typed + " ").Run!();
        Assert.Equal("Show Setting", reply.OpenLabel);
        Assert.Equal([change, "Show More"], reply.Buttons.Select(b => b.Label));
        if (change != "Change") return;
        var choices = reply.Buttons[0].Run()!;
        Assert.True(choices.Replaces);
        Assert.InRange(choices.Buttons.Count, 2, 2);
        // A choice is made at once, as on the game's settings page: no confirm, no Undo, its other choices still there.
        var done = choices.Buttons[0].Run()!;
        Assert.Null(done.Undo);
        Assert.Null(done.EnterAction);
        Assert.True(done.Replaces);
        Assert.Contains(done.Buttons, b => b.Label is "Change" or "Show More" || b.Label.StartsWith("Switch to ", StringComparison.Ordinal) || b.Label.StartsWith("Turn ", StringComparison.Ordinal));
    }

    /// <summary>
    /// Never words to type for what a button can do (docs/search-standard.md, rule 12): "say “...”" only asks for what only
    /// you can give, a game's name.
    /// </summary>
    [Fact]
    public void NoReply_AsksYouToTypeWhatAButtonDoes()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(SourceTree.Root, "Services", "Ask"), "*.cs"))
            foreach (string line in File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)))
                if (System.Text.RegularExpressions.Regex.IsMatch(line, "[Ss]ay “|[Tt]o change it"))
                    Assert.True(line.Contains("name", StringComparison.Ordinal), $"{Path.GetFileName(file)}: {line.Trim()}");
    }

    /// <summary>
    /// Help in the chat first, everywhere (docs/search-standard.md, rule 10): a problem's advice offers Show More, never the
    /// Help window straight away; only the one helper builds Show More's Read in Help, and only it and a Help answer open Help.
    /// </summary>
    [Fact]
    public void HelpLinks_AreShowMoreFirst_Everywhere()
    {
        var (engine, host) = New();
        foreach (string typed in new[] { "my colours look grey", "notifications pop up while I play" })
        {
            var reply = Top(engine, typed + " ").Run!();
            Assert.DoesNotContain(reply.Buttons, b => b.Label == "Read in Help");
            Assert.NotEqual("Read in Help", reply.EnterAction?.Label);
            var opened = reply.Buttons.Single(b => b.Label == "Show More").Run()!;
            Assert.Contains(opened.Buttons, b => b.Label == "Read in Help");
        }
        Assert.DoesNotContain(host.Done, d => d.StartsWith("help:", StringComparison.Ordinal));

        foreach (string file in Directory.GetFiles(Path.Combine(SourceTree.Root, "Services", "Ask"), "AskCatalogue*.cs"))
        {
            string code = string.Join('\n', File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
            int reads = System.Text.RegularExpressions.Regex.Matches(code, "\"Read in Help\"").Count;
            int opens = System.Text.RegularExpressions.Regex.Matches(code, @"\.OpenHelp\(").Count;
            bool help = file.EndsWith("AskCatalogue.Help.cs", StringComparison.Ordinal);
            Assert.True(reads == (help ? 1 : 0), $"{Path.GetFileName(file)}: a Read in Help button is built only by AskCatalogue.ShowMore; offer Help with ShowMore(r, host, topic).");
            Assert.True(opens == (help ? 2 : 0), $"{Path.GetFileName(file)}: the Help window opens only from Read in Help (ShowMore, or a Help answer's Enter); offer Help with ShowMore(r, host, topic).");
        }
    }

    [Fact]
    public void Play_RunsOnEnter_WithoutAConfirmCard()
    {
        var (engine, host) = New();
        var top = Top(engine, "play rdr2 ");
        Assert.Equal(AskTier.Do, top.Tier);
        top.Run!();
        Assert.Contains("play:rdr2", host.Done);
    }

    [Fact]
    public void GameSettings_ChangeAtOnce_AsTheirPageDoes()
    {
        var (engine, host) = New();
        var top = Top(engine, "profile aggressive rdr2 ");
        Assert.Equal(AskTier.Do, top.Tier);
        var done = top.Run!();
        Assert.Equal(PerformanceProfileMode.Aggressive, host.Game("rdr2").Entry.PerformanceProfile);
        Assert.Contains("is now Aggressive", done.Title);
        Assert.Null(done.Undo);
        Assert.Null(done.EnterAction);
    }

    [Fact]
    public void SystemTweaks_ChangeAtOnce_NamedAsOnTheirPage()
    {
        var (engine, host) = New();
        var top = Top(engine, "mouse acceleration off ");
        Assert.Equal(AskTier.Do, top.Tier);
        var done = top.Run!();
        Assert.True(host.Switches["mouse"]);
        // The page's own name and state: "Disable Mouse Acceleration ... is now on", never a "Disable" turned round.
        Assert.StartsWith("Disable Mouse Acceleration", done.Title);
        Assert.EndsWith("is now on", done.Title);
        Assert.Contains("pointer acceleration", string.Join(" ", done.Lines.Select(l => l.Text)));
        Assert.True(done.Switch!.On);
    }

    [Fact]
    public async Task SystemTweaks_ThatApplyLater_SayHowItWent_OnceItHas()
    {
        // A System tweak's switch applies off the UI thread: the reply waits for it instead of reading the old value.
        var (engine, host) = New();
        host.ControlList.RemoveAll(c => c.Label.StartsWith("Hardware-Accelerated", StringComparison.Ordinal));
        var applied = new TaskCompletionSource();
        host.ControlList.Add(new AskControl
        {
            Id = "System|GPU|Hardware-Accelerated GPU Scheduling (HAGS)", Label = "Hardware-Accelerated GPU Scheduling (HAGS)", Card = "GPU", Page = "System",
            Kind = AskControlKind.Toggle, Tier = AskTier.Confirm, IsOn = () => host.Switches.GetValueOrDefault("hags", true),
            SetOn = v => host.Switches["hags"] = v,
            SetOnAsync = async v => { await applied.Task; host.Switches["hags"] = v; },
        });
        engine.Reload();
        var waiting = Top(engine, "hags off ").Run!();
        Assert.Null(waiting.Undo);
        Assert.NotNull(waiting.Then);
        applied.SetResult();
        var done = (await waiting.Then!())!;
        Assert.EndsWith("is now off", done.Title);
        Assert.Null(done.Undo);
        Assert.True(done.Replaces);
        Assert.False(done.Switch!.On);
        Assert.False(host.Switches["hags"]);
    }

    [Fact]
    public void AppSettings_ChangeAtOnce_AndTheSwitchFlipsThemBack()
    {
        var (engine, host) = New();
        var reply = Top(engine, "controller on ").Run!();
        Assert.True(host.Switches["Use a game controller in the Library"]);
        Assert.Null(reply.Undo);
        var back = reply.Switch!.Flip(false)!;
        Assert.False(host.Switches["Use a game controller in the Library"]);
        Assert.EndsWith("is now off", back.Title);
        // Changed on its page later: the card left in the thread reads it again and says so, as the page would.
        host.Switches["Use a game controller in the Library"] = true;
        Assert.True(back.Switch!.Read!());
        Assert.EndsWith("is on", back.Switch.Heading!(true));
    }

    [Fact]
    public void Irreversible_OnlyOpens()
    {
        var (engine, host) = New();
        var top = Top(engine, "reset to defaults ");
        Assert.Equal(AskTier.Open, top.Tier);
        top.Run!();
        Assert.Equal(["show reset"], host.Done);
    }

    [Fact]
    public void ThisGame_IsTheContextGame_AndShownByName()
    {
        var (engine, host) = New();
        engine.Context.ThisGame = host.Game("w3");
        var top = Top(engine, "hdr on for this game ");
        Assert.Equal("game.hdr|w3|On", top.Key);
        Assert.Contains("Witcher", top.Title);
    }

    [Fact]
    public void ContextGame_IsNotUsed_WhenOtherWordsWerentUnderstood()
    {
        var (engine, host) = New();
        engine.Context.ThisGame = host.Game("w3");
        Assert.DoesNotContain(engine.Ask("play xyzzyq ", includeFind: false), i => i.Key.StartsWith("game.play|", StringComparison.Ordinal));
    }

    [Fact]
    public void AndDoom_RepeatsTheLastCommandForAnotherGame()
    {
        var (engine, host) = New();
        var first = Top(engine, "profile optimized rdr2 ");
        engine.Remember(first, first.Run!());
        var again = Top(engine, "and cyberpunk 2077? ");
        Assert.Equal("game.profile|cp|optimized", again.Key);
    }

    [Fact]
    public void CarriedSubject_ExpiresAfterFiveMinutes()
    {
        var context = new AskContext { Carried = new object(), CarriedAtUtc = DateTime.UtcNow.AddMinutes(-6) };
        Assert.False(context.CarriedIsFresh(DateTime.UtcNow));
        context.CarriedAtUtc = DateTime.UtcNow.AddMinutes(-4);
        Assert.True(context.CarriedIsFresh(DateTime.UtcNow));
    }

    [Fact]
    public void Tie_ListsBothGames_AsDidYouMean()
    {
        var (engine, _) = New();
        var lines = engine.Ask("play outer ", includeFind: false).Where(i => i.Key.StartsWith("game.play|", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, lines.Count);
        Assert.All(lines, l => Assert.Equal("Did you mean", l.Group));
    }

    [Fact]
    public void Learned_WordingGoesStraightToItsLine()
    {
        var (engine, host) = New();
        var line = Top(engine, "my game stutters ");
        engine.Learn("frames all over the place", line);
        Assert.Single(host.Settings.AskLearnedPhrases);
        Assert.Equal(line.Key, Top(engine, "frames all over the place").Key);
        engine.Unlearn("frames all over the place");
        Assert.Empty(host.Settings.AskLearnedPhrases);
    }

    [Fact]
    public void Learned_LineThatRuns_IsOfferedAfterOnePick_AndRunsAfterTwo()
    {
        var (engine, host) = New();
        var play = Top(engine, "play hades ");
        Assert.Equal(AskTier.Do, play.Tier);
        engine.Learn("my usual", play);
        var once = Top(engine, "my usual");
        Assert.Equal(play.Key, once.Key);
        Assert.Equal("Did you mean", once.Group);
        Assert.NotEqual(AskTier.Do, once.Tier);

        engine.Learn("my usual", once);
        var twice = Top(engine, "my usual");
        Assert.Equal(AskTier.Do, twice.Tier);
        Assert.Equal(2, host.Settings.AskLearnedPhrases.Single().Picks);

        // Another line for the same words starts over.
        engine.Learn("my usual", Top(engine, "play rdr2 "));
        Assert.Equal(1, host.Settings.AskLearnedPhrases.Single().Picks);
    }

    [Theory]
    [InlineData("don't start with windows", "start with windows off")]
    [InlineData("stop using the controller", "the controller off")]
    [InlineData("do not disturb", "do not disturb")]
    [InlineData("don't starve", "don't starve")]
    [InlineData("can you turn hags off please", "turn hags off")]
    [InlineData("tell me if hags is on", "hags is on?")]
    public void Plain_TakesOffPolitenessAndReadsNot_ButLeavesNames(string typed, string plain) => Assert.Equal(plain, AskText.Plain(typed));

    [Fact]
    public void HelpTopicsThatFitAsWell_EachGetALine_MostAboutItFirst()
    {
        var (engine, _) = New();
        var help = engine.Ask("what is dlss", includeFind: false).Where(i => i.Key.StartsWith("helpanswer|", StringComparison.Ordinal)).ToList();
        Assert.StartsWith("helpanswer|dlss/override", help[0].Key);
        Assert.Contains(help, i => i.Key.StartsWith("helpanswer|dlss/indicator", StringComparison.Ordinal));
    }

    [Fact]
    public void AndAnother_RepeatsTheCommand_NotAQuestionAboutIt()
    {
        var (engine, _) = New();
        var play = Top(engine, "play rdr2");
        engine.Remember(play, play.Run!());
        Assert.Equal("game.play|doom16", Top(engine, "and doom?").Key);
    }

    [Fact]
    public void Learning_NeverKeepsAConfirmLine()
    {
        var (engine, host) = New();
        var confirm = Top(engine, "remove witcher ");
        Assert.Equal(AskTier.Confirm, confirm.Tier);
        engine.Learn("get rid of witcher", confirm);
        Assert.Empty(host.Settings.AskLearnedPhrases);
    }

    [Fact]
    public void Chain_RunsBothHalves()
    {
        var (engine, host) = New();
        var top = Top(engine, "controller on and debug on");
        Assert.StartsWith("chain|", top.Key);
        top.Run!();
        Assert.True(host.Switches["Use a game controller in the Library"]);
        Assert.True(host.Switches["Verbose logging"]);
    }

    /// <summary>A question says how a thing is: a value named in it ("abyssal", "aggressive") is not a change to make.</summary>
    [Theory]
    [InlineData("is the theme abyssal?")]
    [InlineData("is the theme abyssal")]
    [InlineData("theme abyssal?")]
    [InlineData("is red dead profile aggressive?")]
    [InlineData("is red dead on cores auto?")]
    [InlineData("is discord a favorite?")]
    [InlineData("is discord closed for games?")]
    public void AQuestionNamingAValue_ChangesNothing(string typed)
    {
        var (engine, host) = New();
        var lines = engine.Ask(typed, includeFind: false);
        Assert.Equal(AskTier.Answer, lines[0].Tier);
        lines[0].Run!();
        Assert.DoesNotContain(host.Done, d => d.StartsWith("theme=", StringComparison.Ordinal) || d.StartsWith("Set", StringComparison.Ordinal)
            || d.StartsWith("save", StringComparison.Ordinal) || d.StartsWith("Toggle", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Tier == AskTier.Do && (l.Key.Contains("Theme") || l.Key.StartsWith("game.") || l.Key.StartsWith("tool.")));
    }

    /// <summary>A "Disable ..." switch by its own name, then a state: the switch gets that state, not its subject.</summary>
    [Theory]
    [InlineData("disable mouse acceleration on", false, true)]
    [InlineData("turn on disable mouse acceleration", false, true)]
    [InlineData("disable mouse acceleration off", true, false)]
    [InlineData("disable mouse acceleration", false, true)]
    [InlineData("enable mouse acceleration", true, false)]
    [InlineData("mouse acceleration off", false, true)]
    [InlineData("mouse acceleration on", true, false)]
    public void ADisableSwitch_GetsTheStateSaid(string typed, bool was, bool then)
    {
        var (engine, host) = New();
        host.Switches["mouse"] = was;
        Top(engine, typed + " ").Run!();
        Assert.Equal(then, host.Switches["mouse"]);
    }

    /// <summary>A step that applies later is waited for: the next one starts after it, and "Done" is said at the end.</summary>
    [Fact]
    public async Task AChain_WaitsForAStepThatAppliesLater()
    {
        var host = new FakeAskHost();
        var applying = new TaskCompletionSource();
        AddLater(host, () => applying.Task, works: true);
        var engine = new AskEngine(host);
        var first = Top(engine, "sleepy tweak on and debug on").Run!();
        Assert.Equal(AskSourceKind.Status, first.Kind);
        Assert.False(host.Switches.GetValueOrDefault("Verbose logging"));
        var end = first.Then!();
        Assert.False(end.IsCompleted);
        applying.SetResult();
        var done = (await end)!;
        Assert.StartsWith("Done: ", done.Title);
        Assert.True(host.Switches["Verbose logging"]);
    }

    [Fact]
    public async Task AChain_StopsAtAStepThatDidntChange()
    {
        var host = new FakeAskHost();
        AddLater(host, () => Task.CompletedTask, works: false);
        var engine = new AskEngine(host);
        var done = (await Top(engine, "sleepy tweak on and debug on").Run!().Then!())!;
        Assert.StartsWith("Stopped at: ", done.Title);
        Assert.False(host.Switches.GetValueOrDefault("Verbose logging"));
    }

    private static void AddLater(FakeAskHost host, Func<Task> apply, bool works) => host.ControlList.Add(new AskControl
    {
        Id = "System|Later|Sleepy tweak", Label = "Sleepy tweak", Card = "Later", Page = "System", Kind = AskControlKind.Toggle,
        IsOn = () => host.Switches.GetValueOrDefault("sleepy"), SetOn = _ => { },
        SetOnAsync = async v => { await apply(); if (works) host.Switches["sleepy"] = v; },
    });

    /// <summary>December 15, 2026 is a Tuesday: "last tuesday" said then is the 8th, and "on tuesday" is today.</summary>
    [Fact]
    public void LastWeekday_SaidOnThatDay_IsAWeekAgo()
    {
        var tuesday = new DateTime(2026, 12, 15, 21, 0, 0);
        Assert.Equal(new DateTime(2026, 12, 8), AskDates.Find(["last", "tuesday"], tuesday)!.Value.Period.StartLocal);
        Assert.Equal(new DateTime(2026, 12, 15), AskDates.Find(["on", "tuesday"], tuesday)!.Value.Period.StartLocal);
        Assert.Equal(new DateTime(2026, 12, 14), AskDates.Find(["last", "monday"], tuesday)!.Value.Period.StartLocal);
    }

    [Fact]
    public void Stats_AddUpSessionsInThePeriod()
    {
        var (engine, host) = New();
        host.SessionList.Add(new PlaySession { GameId = "rdr2", GameName = "Red Dead Redemption 2", StartUtc = new DateTime(2026, 12, 12, 20, 0, 0).ToUniversalTime(), EndUtc = new DateTime(2026, 12, 12, 22, 0, 0).ToUniversalTime(), Minutes = 120 });
        host.SessionList.Add(new PlaySession { GameId = "w3", GameName = "The Witcher 3: Wild Hunt", StartUtc = new DateTime(2026, 11, 2, 20, 0, 0).ToUniversalTime(), EndUtc = new DateTime(2026, 11, 2, 21, 0, 0).ToUniversalTime(), Minutes = 60 });
        Assert.StartsWith("2h", Top(engine, "how long rdr2 this month ").Title.Replace(" ", string.Empty));
        Assert.Contains("Red Dead", Top(engine, "stats yesterday ").Run!().Lines[0].Text);
    }

    [Fact]
    public void Preview_IsATimeline_WithPutBackInTheAfterColumn()
    {
        var (_, host) = New();
        var g = host.Game("rdr2");
        g.Entry.PerformanceProfile = PerformanceProfileMode.Optimized;
        g.Entry.Hdr = HdrMode.On;
        var reply = AskPreview.For(host, g);
        Assert.NotNull(reply.Timeline);
        Assert.Contains(reply.Timeline!, r => r.What == "HDR" && r.During == "On" && r.After == "As before");
    }

    [Fact]
    public void Preview_ShowsTheDefaultScripts_AndNvidiaStepsOnlyWithItsDriver()
    {
        var (_, host) = New();
        var g = host.Game("rdr2");
        g.Entry.PerformanceProfile = PerformanceProfileMode.Aggressive;
        host.Settings.EnableGameScripts = true;
        host.Settings.ScriptDefaults = new ScriptDefaults { Enabled = true, PreLaunchScriptPath = @"C:\Scripts\before.ps1", PostExitScriptPath = @"C:\Scripts\after.ps1" };

        var with = AskPreview.For(host, g, nvidia: true).Timeline!;
        Assert.Contains(with, r => r.What == "Script before launch" && r.During == "before.ps1");
        Assert.Contains(with, r => r.What == "Script after exit" && r.After == "after.ps1");
        Assert.Contains(with, r => r.What == "NVIDIA power");
        // As Activity & History names the plan; and only the game's program is excluded, not its folder.
        Assert.Contains(with, r => r.What == "Power plan" && r.During == "Ultimate Performance");
        Assert.DoesNotContain(with, r => r.What.Contains("folder", StringComparison.Ordinal));
        Assert.DoesNotContain(AskPreview.For(host, g, nvidia: false).Timeline!, r => r.What.Contains("NVIDIA", StringComparison.Ordinal));

        g.Entry.SkipDefaultScripts = true;
        Assert.DoesNotContain(AskPreview.For(host, g).Timeline!, r => r.What.StartsWith("Script", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("tomorrow")]
    [InlineData("asdfgh")]
    public void Nonsense_GivesNoConfidentLine(string typed)
    {
        var (engine, _) = New();
        Assert.All(engine.Ask(typed + " ", includeFind: false), i => Assert.True(i.Score < AskEngine.Confident, i.ToString()));
    }

    public static TheoryData<string> ExampleLines()
    {
        var data = new TheoryData<string>();
        foreach (var (_, lines) in AskExamples.Areas)
            foreach (string line in lines) data.Add(System.Text.RegularExpressions.Regex.Replace(line, @"\s*\(.*\)$", string.Empty));
        return data;
    }

    /// <summary>Every line "what can I ask" shows gets an answer, with a game picked and one running as when it is shown.</summary>
    [Theory]
    [MemberData(nameof(ExampleLines))]
    public void EveryExample_IsUnderstood(string example)
    {
        var host = new FakeAskHost(runningId: "w3");
        var engine = new AskEngine(host);
        engine.Context.ThisGame = host.Game("w3");
        engine.Context.Running = host.Game("w3");
        var first = Top(engine, "profile optimized rdr2 ");
        engine.Remember(first, first.Run!());
        var lines = engine.Ask(example + " ", includeFind: false);
        Assert.True(lines.Count > 0 && lines[0].Score >= AskEngine.Floor, $"Nothing for the example \"{example}\"");
    }

    [Theory]
    [InlineData("close it", "game.close|w3")]
    [InlineData("close game", "game.close|w3")]
    [InlineData("put back now", "game.putback|w3")]
    public void WhilePlaying_MeansTheRunningGame(string typed, string key)
    {
        var host = new FakeAskHost(runningId: "w3");
        var engine = new AskEngine(host);
        engine.Context.Running = host.Game("w3");
        engine.Context.ThisGame = host.Game("w3");
        Assert.Equal(key, Top(engine, typed + " ").Key);
    }

    /// <summary>Folding is many to one ("stop" is "close"), so a game's name is read from the words as typed.</summary>
    [Theory]
    [InlineData("play stop dead", "game.play|sd")]
    [InlineData("play kill it with fire", "game.play|kiwf")]
    [InlineData("play something strange", "game.play|ss")]
    [InlineData("play close to the sun", "game.play|cts")]
    [InlineData("hdr on for kill it with fire", "game.hdr|kiwf")]
    public void GameNames_AreReadAsTyped_NotFolded(string typed, string keyStart)
    {
        var host = new FakeAskHost();
        host.AddGame("kiwf", "Kill It With Fire", true);
        host.AddGame("cts", "Close to the Sun", true);
        host.AddGame("sd", "Stop Dead", true);
        host.AddGame("eg", "The End Game", true);
        host.AddGame("ss", "Something Strange", true);
        var top = Top(new AskEngine(host), typed + " ");
        Assert.StartsWith(keyStart, top.Key);
        Assert.True(top.Score >= AskEngine.Confident, $"{top.Title} scored {top.Score:0.00}");
    }

    [Fact]
    public void Fold_KeepsWhatEachWordWasTypedAs()
    {
        var tokens = AskText.FoldWithSource("turn off mouse acceleration and kill it");
        Assert.Equal(["off", "mouseacceleration", "and", "close", "it"], tokens.Select(t => t.Word));
        Assert.Equal(["turn off", "mouse acceleration", "and", "kill", "it"], tokens.Select(t => t.Source));
    }

    /// <summary>"close" or "exit" on its own closes the panel; the running game, not named, only asks.</summary>
    [Theory]
    [InlineData("close")]
    [InlineData("exit")]
    [InlineData("quit")]
    [InlineData("stop")]
    [InlineData("close ask")]
    public void CloseOnItsOwn_ClosesThePanel_NotTheGame(string typed)
    {
        var host = new FakeAskHost(runningId: "w3");
        var engine = new AskEngine(host);
        engine.Context.Running = host.Game("w3");
        engine.Context.ThisGame = host.Game("w3");
        var lines = engine.Ask(typed + " ", includeFind: false);
        Assert.Equal("panel.close", lines[0].Key);
        var reply = lines[0].Run!();
        // As Esc does: the panel closes and focus goes back where it was.
        Assert.True(reply.ClosePanel && reply.RestoreFocus);
        Assert.All(lines.Where(i => i.Key.StartsWith("game.close|", StringComparison.Ordinal)), i => Assert.Equal(AskTier.Confirm, i.Tier));
        Assert.Empty(host.Done);
    }

    /// <summary>A close word with other words is something else: unknown, it says so, rather than closing the panel.</summary>
    [Theory]
    [InlineData("stop the music")]
    [InlineData("end task")]
    [InlineData("exit fullscreen")]
    [InlineData("close to the sun")]
    [InlineData("stop dead")]
    public void CloseWithOtherWords_DoesNotCloseThePanel(string typed)
    {
        var host = new FakeAskHost();
        host.AddGame("cts", "Close to the Sun", true);
        host.AddGame("sd", "Stop Dead", true);
        var lines = new AskEngine(host).Ask(typed + " ", includeFind: false);
        Assert.DoesNotContain(lines, i => i.Key == "panel.close");
    }

    [Fact]
    public void CloseWithTheGameNamed_RunsOnEnter()
    {
        var host = new FakeAskHost(runningId: "w3");
        var engine = new AskEngine(host);
        engine.Context.Running = host.Game("w3");
        var top = Top(engine, "close witcher ");
        Assert.Equal("game.close|w3", top.Key);
        Assert.Equal(AskTier.Do, top.Tier);
    }

    [Fact]
    public void ModelGuesses_NeverChangeAnythingOnOneEnter()
    {
        var (engine, host) = New();
        engine.Nearest = _ => [("controller on", 0.7)];
        var guess = engine.Ask("make the pad thing work ", includeFind: false).First(i => i.Group == "Did you mean");
        Assert.Equal(AskTier.Confirm, guess.Tier);
        Assert.Contains("suggested by the matching model", guess.Detail, StringComparison.OrdinalIgnoreCase);
        guess.Preview!();
        Assert.False(host.Switches.GetValueOrDefault("Use a game controller in the Library"));
        guess.Run!();
        Assert.True(host.Switches["Use a game controller in the Library"]);
    }

    [Theory]
    [InlineData("are there new drivers for my videocard")]
    [InlineData("new nvidia drivers")]
    [InlineData("is my graphics driver up to date")]
    [InlineData("check for newer driver")]
    [InlineData("update my video card driver")]
    public void Drivers_AreAnswered(string typed)
    {
        var (engine, _) = New();
        Assert.Equal("driver", Top(engine, typed + " ").Key);
    }

    [Fact]
    public async System.Threading.Tasks.Task Driver_OffersNvidiasCheck_AndSaysWhatItFound()
    {
        var (engine, host) = New();
        bool asked = false;
        host.Driver = new AskDriver("NVIDIA GeForce RTX 4080", "NVIDIA", "621.47", new DateTime(2026, 11, 28), null,
            () => { asked = true; return System.Threading.Tasks.Task.FromResult(new AskDriverCheck(true, false, "A newer Game Ready driver is out: 625.10.")); }, () => { });
        var reply = Top(engine, "is my graphics driver up to date ").Run!();
        Assert.Contains("621.47", reply.Title);
        Assert.Equal("Open Hardware Specs", reply.EnterAction!.Label);
        var check = reply.Buttons.Single(b => !b.Link);
        Assert.Equal("Check for a New Driver", check.Label);
        var asking = check.Run()!;
        var answer = (await asking.Then!())!;
        Assert.True(asked);
        Assert.Equal("Yes, a newer driver is out", answer.Title);
        Assert.Contains(answer.Buttons, b => b.Label == "Open Driver Page");
    }

    [Fact]
    public void Driver_FromAmd_OpensItsPage()
    {
        var (engine, host) = New();
        bool opened = false;
        host.Driver = new AskDriver("AMD Radeon RX 9070 XT", "AMD", "25.11.1", null, null, null, () => opened = true);
        var reply = Top(engine, "new drivers ").Run!();
        reply.Buttons.Single(b => b.Label == "Open Driver Page").Run();
        Assert.True(opened);
    }

    [Theory]
    [InlineData("nvidia", 0.87, true)]
    [InlineData("help hdr", 0.86, false)]
    [InlineData("open nvidia", 0.87, false)]
    [InlineData("settings", 0.98, false)]
    public void APage_IsOpenedWhenAskedFor_OtherwiseOffered(string typed, double score, bool guess)
    {
        var top = new AskItem { Key = "place|x", Title = "NVIDIA DLSS", Tier = AskTier.Go, Group = "Pages", Score = score };
        Assert.Equal(guess, TrayTrigger.Views.AskPanel.IsGuess(top, typed));
    }

    [Theory]
    [InlineData("Show the NVIDIA DLSS overlays in games (asks for administrator permission): off", "Show the NVIDIA DLSS overlays in games")]
    [InlineData("NVIDIA: Prefer Maximum Performance: on", "NVIDIA: Prefer Maximum Performance")]
    [InlineData("Play Red Dead Redemption 2", "Play Red Dead Redemption 2")]
    public void Alternatives_ReadAsNames(string title, string shown) => Assert.Equal(shown, TrayTrigger.Views.AskPanel.ShortTitle(title));

    /// <summary>Enter in an empty box, or "yes", takes a reply's Enter action: it only opens a place, never a change, so a double Enter changes nothing.</summary>
    [Theory]
    [InlineData("controller battery", false)]
    [InlineData("controller games", true)]
    [InlineData("something with controller support", true)]
    public void Controller_IsAGamesFeature_OnlyWhenGamesAreMeant(string typed, bool filter) =>
        Assert.Equal(filter, AskCatalogue.LibraryFilters(new FakeAskHost(), typed).Any(f => f.FilterKeys?.Contains("feature:controller") == true));

    /// <summary>A button is pressed by Enter only when what it acts on is typed too, not its verb alone. Labels as the app has them.</summary>
    [Theory]
    [InlineData("Copy Diagnostic Info", "copy", false)]
    [InlineData("Copy Diagnostic Info", "copy my page", false)]
    [InlineData("Copy Diagnostic Info", "copy diag", true)]
    [InlineData("Copy Diagnostic Info", "copy diagnostic info", true)]
    [InlineData("Copy Diagnostic Info", "diagnostic info", true)]
    [InlineData("Report a problem", "report", false)]
    [InlineData("Report a problem", "report a problem", true)]
    [InlineData("Report a problem", "report a bug", true)]
    [InlineData("Check for Updates", "check", false)]
    [InlineData("Check for Updates", "check for updates", true)]
    [InlineData("Check for Updates", "check updates", true)]
    [InlineData("Star TrayTrigger on GitHub", "star", false)]
    [InlineData("Star TrayTrigger on GitHub", "star on github", true)]
    [InlineData("Open Scripts Folder", "scripts folder", true)]
    [InlineData("Scan for Games", "scan", true)]
    [InlineData("Task Manager", "task manager", true)]
    [InlineData("Task Manager", "task", true)]
    [InlineData("Startup Apps", "startup apps", true)]
    public void Enter_PressesAButton_OnlyWhenItIsNamed(string label, string typed, bool runs)
    {
        var host = new FakeAskHost();
        host.ControlList.RemoveAll(c => c.Kind == AskControlKind.Action);
        host.ControlList.Add(new AskControl { Id = "About|Card|" + label, Label = label, Card = "Card", Page = "About", Kind = AskControlKind.Action, Invoke = () => host.Done.Add("pressed") });
        var item = new AskEngine(host).Ask(typed, includeFind: false).FirstOrDefault(i => i.Key == "control|About|Card|" + label);
        if (runs) Assert.True(item is { Tier: AskTier.Do }, $"{typed}: {item}");
        else Assert.True(item is null or { Tier: AskTier.Confirm, Group: "Did you mean" }, $"{typed}: {item}");
        Assert.Empty(host.Done);
    }

    [Theory]
    [InlineData("for")]
    [InlineData("res")]
    public void AWordStillBeingTyped_DoesNotSayNoGameIsRunning(string typed) =>
        Assert.NotEqual("now.running", New().Engine.Ask(typed, includeFind: false).FirstOrDefault(i => i.Score >= AskEngine.Confident)?.Key);

    [Fact]
    public void BackToNormal_SaysWhatActivityShows()
    {
        var (engine, host) = New();
        string Title() => Top(engine, "is my pc back to normal ").Run!().Title;
        DateTime Utc(int daysAgo) => host.NowLocal.AddDays(-daysAgo).ToUniversalTime();

        // Reported by an earlier run, then put back: settled, though that older entry was never marked.
        host.ActivityList.Add(new ActivityEntry { Id = "a", Level = ActivityLevel.Critical, GroupKey = "profile.unrestored", Text = "Couldn't put back the power plan", TimeUtc = Utc(3) });
        Assert.StartsWith("No, something", Title());
        host.ActivityList.Add(new ActivityEntry { Id = "b", Level = ActivityLevel.Critical, GroupKey = "profile.unrestored", Text = "The power plan is still changed", TimeUtc = Utc(2), FixedUtc = Utc(1) });
        Assert.StartsWith("Yes", Title());

        // Still waiting on the Activity page, reported longer ago than a week.
        host.AttentionList.Add(new AttentionItem("profile.unrestored", "The power plan wasn't put back", "", "Put Back", null, IsCritical: true));
        Assert.StartsWith("No, something", Title());
    }

    [Fact]
    public void AnActivityRow_FromMoreThanAWeekAgo_HasItsDate()
    {
        var now = new DateTime(2026, 12, 13, 21, 0, 0);
        ActivityEntry At(DateTime local) => new() { TimeUtc = local.ToUniversalTime() };
        Assert.Contains(new DateTime(2026, 11, 24).ToString("MMM d"), AskCatalogue.RowTime(At(new DateTime(2026, 11, 24, 20, 15, 0)), now));
        Assert.DoesNotContain(new DateTime(2026, 12, 8).ToString("MMM d"), AskCatalogue.RowTime(At(new DateTime(2026, 12, 8, 20, 15, 0)), now));
    }

    [Fact]
    public void EnterActions_AreNeverChanges()
    {
        var host = new FakeAskHost(runningId: "w3");
        var engine = new AskEngine(host);
        engine.Context.Running = host.Game("w3");
        engine.Context.ThisGame = host.Game("w3");

        var normal = Top(engine, "is my pc back to normal ").Run!();
        Assert.Equal("Open Game Details", normal.EnterAction!.Label);
        Assert.Contains(normal.Buttons, b => b.Label == "Put Back Now" && !b.Link);

        var wontStart = Top(engine, "doom the dark ages won't start ").Run!();
        Assert.Contains(wontStart.Buttons, b => b.Label == "Play Without Changes" && !b.Link);
        Assert.Equal("Open Game Details", wontStart.EnterAction!.Label);

        var logging = Top(engine, "verbose logging ").Run!();
        Assert.NotNull(logging.Switch);
        Assert.Equal("Show Setting", logging.EnterAction!.Label);
        logging.EnterAction.Run();
        Assert.False(host.Switches.GetValueOrDefault("Verbose logging"));

        var stutter = Top(engine, "my game stutters ").Run!();
        Assert.Equal("Open Stutter Check", stutter.EnterAction!.Label);
        Assert.Contains(stutter.Buttons, b => b.Label == "Run Stutter Check" && !b.Link);
    }

    [Theory]
    [InlineData("yes", true)]
    [InlineData("Yes please!", true)]
    [InlineData("ok", true)]
    [InlineData("yesterday", false)]
    [InlineData("play doom", false)]
    public void Yes_TakesTheOffer(string typed, bool yes) => Assert.Equal(yes, TrayTrigger.Views.AskPanel.IsYes(typed));

    [Fact]
    public void Dates_ReadMonthsDaysAndWeeks()
    {
        var now = new DateTime(2026, 12, 13, 21, 0, 0);
        Assert.Equal(new DateTime(2026, 11, 1), AskDates.Find(["in", "november"], now)!.Value.Period.StartLocal);
        Assert.Equal(new DateTime(2026, 12, 9), AskDates.Find(["dec", "9"], now)!.Value.Period.StartLocal);
        Assert.Equal(new DateTime(2025, 12, 31), AskDates.Find(["dec", "31"], now)!.Value.Period.StartLocal);
        Assert.Equal(new DateTime(2026, 12, 12), AskDates.Find(["yesterday"], now)!.Value.Period.StartLocal);
        Assert.Equal(DayOfWeek.Friday, AskDates.Find(["on", "friday"], now)!.Value.Period.StartLocal.DayOfWeek);
    }

    /// <summary>How well the words were understood is the best line's score, not the first command's: lines come in command order.</summary>
    [Fact]
    public void WellUnderstoodWords_DontAskTheModel_WhenAWeakerCommandComesFirst()
    {
        int asked = 0;
        AskCommand Command(string id, string[] words) => new()
        {
            Id = id, Words = words, Build = _ => [AskCatalogue.Answer(id, id, string.Empty, () => AskReply.Smart(id), id)],
        };
        var engine = new AskEngine(new FakeAskHost(), [Command("weak", ["zebra"]), Command("strong", ["zebra", "walrus"])],
            nearest: _ => { asked++; return []; });
        var lines = engine.Ask("zebra walrus ", includeFind: false);
        Assert.Equal("strong", lines[0].Key);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void APublisherQuestion_GivesThePublisher_NotTheDeveloper()
    {
        var (engine, host) = New();
        host.Details["hades"] = new SteamAppDetails { Developers = "Supergiant Games", Publishers = "Example Publishing" };
        var top = Top(engine, "hades publisher?");
        Assert.Equal("Hades II is published by Example Publishing", top.Title);
    }

    // --- what is said, not commanded, never changes anything on Enter ---

    [Theory]
    [InlineData("no controller ")]
    [InlineData("no sound ")]
    [InlineData("rdr2 has no sound ")]
    public void ASaidProblem_NeverOffersToSwitchASettingOff(string text)
    {
        var (engine, _) = New();
        Assert.DoesNotContain(engine.Ask(text, includeFind: false), l => l.Tier == AskTier.Do && l.Key.EndsWith("|False", StringComparison.Ordinal));
    }

    [Fact]
    public void GamesWithNoProfile_IsAnswered()
    {
        var (engine, _) = New();
        Assert.Contains(engine.Ask("games with no profile ", includeFind: false), l => l.Key == "library.noprofile");
    }

    [Theory]
    [InlineData("what did i play last", "game.last?")]
    [InlineData("what game did i play last?", "game.last?")]
    [InlineData("is there something to play?", "game.random?")]
    [InlineData("random game?", "game.random?")]
    public void AQuestion_AboutWhatToPlay_AnswersAndNeverStartsAGame(string text, string answer)
    {
        var (engine, _) = New();
        var lines = engine.Ask(text, includeFind: false);
        Assert.Contains(lines, l => l.Key == answer && l.Tier == AskTier.Answer);
        Assert.DoesNotContain(lines, l => l.Tier == AskTier.Do);
    }

    [Theory]
    [InlineData("rdr2 won't run ")]
    [InlineData("rdr2 doesn't run ")]
    [InlineData("rdr2 wont boot ")]
    public void AGameThatWontRun_IsTheProblem_NotPlay(string text)
    {
        var (engine, _) = New();
        var lines = engine.Ask(text, includeFind: false);
        Assert.Contains(lines, l => l.Key == "problem.wontstart|rdr2");
        Assert.DoesNotContain(lines, l => l.Tier == AskTier.Do);
    }

    [Fact]
    public void ATie_WaitsForAYes_BeforeStartingAGame()
    {
        var (engine, _) = New();
        var lines = engine.Ask("play outer ", includeFind: false).Where(i => i.Key.StartsWith("game.play|", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, lines.Count);
        Assert.All(lines, l => Assert.Equal(AskTier.Confirm, l.Tier));
    }

    [Fact]
    public void AProblem_WithATiedName_IsOfferedForEachGame_NotTheGameOnScreen()
    {
        var (engine, host) = New();
        engine.Context.ThisGame = host.Game("rdr2");
        var lines = engine.Ask("outer stutters ", includeFind: false).Where(l => l.Key.StartsWith("problem.stutter|", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, lines.Count);
        Assert.DoesNotContain(lines, l => l.Key == "problem.stutter|rdr2");
    }

    [Fact]
    public void ThePreviewsPlay_IsNotWhatEnterOrAYesTakes()
    {
        var (_, host) = New();
        var preview = AskPreview.For(host, host.Game("w3"));
        Assert.False(preview.Buttons.First(b => b.Label == "Play").Link);
        Assert.Equal("Open Game Details", preview.EnterAction!.Label);
    }

    [Fact]
    public void MayI_IsNotTheMonth()
    {
        var (engine, _) = New();
        Assert.DoesNotContain(engine.Ask("may i see my play stats ", includeFind: false), l => l.Title.Contains("May", StringComparison.Ordinal));
        Assert.Contains(engine.Ask("stats for may ", includeFind: false), l => l.Title.Contains("May", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("no", true)]
    [InlineData("Nope.", true)]
    [InlineData("cancel", true)]
    [InlineData("north", false)]
    [InlineData("no sound", false)]
    public void ANo_LetsACardOrOfferGo(string typed, bool no) => Assert.Equal(no, TrayTrigger.Views.AskPanel.IsNo(typed));

    /// <summary>"copy settings from x to y" opens the box for y on x, copies nothing itself, and says so when x has nothing for y.</summary>
    [Fact]
    public void CopySettings_OpensTheBoxOnTheGameNamed_OrSaysThereIsNothingToCopy()
    {
        var host = new FakeAskHost();
        var engine = new AskEngine(host);
        Assert.Equal(AskTier.Answer, Top(engine, "copy settings from rdr2 to hades").Tier);

        host.Game("rdr2").Entry.Hdr = HdrMode.On;
        var item = Top(engine, "copy settings from rdr2 to hades");
        Assert.Equal(AskTier.Go, item.Tier);
        item.Run!();
        Assert.Contains("CopySettingsCommand:hades:rdr2", host.Done);
        Assert.NotEqual(HdrMode.On, host.Game("hades").Entry.Hdr);
    }
}
