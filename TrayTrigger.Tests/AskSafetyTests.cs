using TrayTrigger.Models;
using TrayTrigger.Services.Ask;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// One Enter changes something only when the words clearly say to: a question never does, "don't" means don't, a game's name
/// is a name whatever words are in it, a half-understood line is offered, and a reply says what really happened.
/// </summary>
public class AskSafetyTests
{
    /// <summary>The usual library, and games whose names have command words in them.</summary>
    private static (AskEngine Engine, FakeAskHost Host) New(string? running = null)
    {
        var host = new FakeAskHost(running);
        host.AddGame("sw", "STAR WARS Jedi: Survivor", steam: true);
        host.AddGame("mad", "Mad Max", steam: true);
        host.AddGame("payne", "Max Payne 3", steam: true);
        host.AddGame("sun", "Close to the Sun", steam: true);
        host.AddGame("epoch", "Last Epoch", steam: true);
        host.AddGame("nms", "No Man's Sky", steam: true);
        var engine = new AskEngine(host);
        if (running != null) engine.Context.Running = engine.Context.ThisGame = host.Game(running);
        return (engine, host);
    }

    private static AskItem? Top(AskEngine engine, string typed) => engine.Ask(typed, includeFind: false).FirstOrDefault();

    /// <summary>Enter on the top line would change something at once: no card, no "Do you mean".</summary>
    private static bool Runs(AskItem? top, string typed) => top is { Tier: AskTier.Do, ChangesNothing: false } && !AskPanel.IsGuess(top, typed);

    // --- questions ---

    [Theory]
    [InlineData("how do i play doom")]
    [InlineData("how do i close doom")]
    [InlineData("should i close doom")]
    [InlineData("should i play doom")]
    [InlineData("can i close doom")]
    [InlineData("can i run doom")]
    [InlineData("can i play doom without changes")]
    [InlineData("could hdr be on for doom")]
    [InlineData("will hags be off")]
    [InlineData("would hdr off be better for doom")]
    [InlineData("do you keep game mode on")]
    [InlineData("did i play doom")]
    [InlineData("does doom run as admin")]
    [InlineData("is game mode on")]
    [InlineData("why is hdr on for doom")]
    [InlineData("what if i hide doom")]
    [InlineData("hide doom?")]
    [InlineData("play doom?")]
    [InlineData("theme abyssal?")]
    [InlineData("suspend doom?")]
    public void AQuestion_NeverChangesAnythingOnOneEnter(string typed)
    {
        var (engine, host) = New(running: "doom16");
        foreach (var line in engine.Ask(typed, includeFind: false))
            Assert.False(line is { Tier: AskTier.Do, ChangesNothing: false }, $"\"{typed}\" offers {line} as a line Enter runs");
        // The answer itself changes nothing either.
        if (Top(engine, typed) is { Tier: AskTier.Answer } top) top.Run!();
        Assert.DoesNotContain(host.Done, d => !d.StartsWith("details:", StringComparison.Ordinal) && !d.StartsWith("help:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("can i run doom", "facts|requirements|doom16")]
    [InlineData("did i play doom", "stats.last|doom16")]
    [InlineData("is doom running", "now.running|doom16")]
    public void AQuestionAboutAGame_IsAnswered(string typed, string key)
    {
        var (engine, _) = New();
        Assert.StartsWith(key, Top(engine, typed)!.Key);
        Assert.Equal(AskTier.Answer, Top(engine, typed)!.Tier);
    }

    // --- don't, never, not ---

    [Theory]
    [InlineData("don't play doom")]
    [InlineData("don\u2019t play doom")]
    [InlineData("do not play doom")]
    [InlineData("never play doom")]
    [InlineData("don't close doom")]
    [InlineData("don't hide doom")]
    [InlineData("don\u2019t hide doom")]
    [InlineData("don't favorite doom")]
    [InlineData("don't remove doom")]
    [InlineData("don't disable mouse acceleration")]
    [InlineData("please don't suspend doom")]
    public void ADont_NeverDoesIt(string typed)
    {
        var (engine, host) = New(running: "doom16");
        var top = Top(engine, typed);
        if (Runs(top, typed)) top!.Run!();
        Assert.DoesNotContain(host.Done, d => d.StartsWith("play:", StringComparison.Ordinal) || d.StartsWith("CloseGame", StringComparison.Ordinal)
            || d.StartsWith("ToggleHidden", StringComparison.Ordinal) || d.StartsWith("ToggleFavorite", StringComparison.Ordinal)
            || d.StartsWith("ToggleSuspend", StringComparison.Ordinal) || d.StartsWith("removed:", StringComparison.Ordinal) || d == "mouse=True");
    }

    [Fact]
    public void DontTurnOff_LeavesItOn_AndDontTurnOn_LeavesItOff()
    {
        var (engine, host) = New();
        var off = Top(engine, "don't turn off hags")!;
        Assert.False(Runs(off, "don't turn off hags"));
        off.Run!();
        Assert.DoesNotContain("hags=False", host.Done);

        host.Switches["hags"] = false;
        var on = Top(engine, "don't turn on hags")!;
        if (Runs(on, "don't turn on hags")) on.Run!();
        Assert.False(host.Switches["hags"]);
    }

    [Fact]
    public void DontWantHdr_IsOff_NotOn()
    {
        var (engine, host) = New();
        host.Game("doom16").Entry.Hdr = HdrMode.On;
        var top = Top(engine, "i do not want hdr on for doom")!;
        if (Runs(top, "i do not want hdr on for doom")) top.Run!();
        Assert.DoesNotContain("|on", top.Key);
    }

    // --- names that have command words in them ---

    [Theory]
    [InlineData("star wars")]
    [InlineData("star wars jedi")]
    [InlineData("mad max")]
    [InlineData("mad max profile")]
    [InlineData("last epoch")]
    [InlineData("max payne 3 profile")]
    [InlineData("close to the sun")]
    [InlineData("no mans sky")]
    [InlineData("ori and the blind forest")]
    public void AGamesName_ChangesNothing(string typed)
    {
        var (engine, _) = New();
        Assert.False(Runs(Top(engine, typed), typed));
    }

    [Theory]
    [InlineData("play mad max", "play:mad")]
    [InlineData("play last epoch", "play:epoch")]
    [InlineData("play close to the sun", "play:sun")]
    [InlineData("play star wars", "play:sw")]
    [InlineData("play no man's sky", "play:nms")]
    [InlineData("favorite star wars", "ToggleFavoriteCommand:sw")]
    public void ACommandWithSuchAName_RunsForThatGame(string typed, string done)
    {
        var (engine, host) = New();
        var top = Top(engine, typed);
        Assert.True(Runs(top, typed), $"{top}");
        top!.Run!();
        Assert.Contains(done, host.Done);
    }

    // --- favorite and hidden, off ---

    [Theory]
    [InlineData("remove doom from favorites")]
    [InlineData("take doom out of my favorites")]
    [InlineData("unfavorite doom")]
    [InlineData("doom is not a favorite")]
    public void OutOfFavorites_NeverAddsIt(string typed)
    {
        var (engine, host) = New();
        Assert.False(Runs(Top(engine, typed), typed)); // not one now, so there is nothing to do
        host.Game("doom16").Entry.IsFavorite = true;
        var top = Top(engine, typed)!;
        if (top.Tier is AskTier.Do or AskTier.Confirm) top.Run!();
        if (typed.StartsWith("remove", StringComparison.Ordinal) || typed.StartsWith("unfav", StringComparison.Ordinal)) Assert.False(host.Game("doom16").Entry.IsFavorite);
        Assert.DoesNotContain(host.Done, d => d.StartsWith("removed:", StringComparison.Ordinal));
    }

    // --- "and doom?" ---

    [Fact]
    public void And_RepeatsTheLastChange_OnlyWhenThatIsAllItSays()
    {
        var (engine, host) = New();
        var hide = Top(engine, "hide doom")!;
        engine.Remember(hide, hide.Run!()!);
        Assert.StartsWith("game.hide|hades", Top(engine, "and hades?")!.Key);
        Assert.StartsWith("game.hide|hades", Top(engine, "hades too")!.Key);

        host.Done.Clear();
        var pair = Top(engine, "favorite hades and play it")!;
        pair.Run!();
        Assert.DoesNotContain("ToggleHiddenCommand:hades", host.Done);
        Assert.DoesNotContain(engine.Ask("ori and the blind forest", includeFind: false), i => i.Tier == AskTier.Do);
    }

    // --- half understood ---

    [Theory]
    [InlineData("clear doom's playtime")]
    [InlineData("can't play doom")]
    [InlineData("doom won't play")]
    [InlineData("stop playing doom")]
    public void AHalfUnderstoodChange_IsOfferedNotDone(string typed)
    {
        var (engine, _) = New();
        Assert.False(Runs(Top(engine, typed), typed));
    }

    /// <summary>No line Enter would run is less sure than the bar, whatever it is typed for.</summary>
    [Fact]
    public void EveryLineThatRunsAtOnce_IsSure()
    {
        foreach (var c in AskRankingTests.Cases)
        {
            var (engine, _) = AskEngineTests.New();
            foreach (var line in engine.Ask(c.Typed, includeFind: false).Where(i => i is { Tier: AskTier.Do, FollowUp: false, ChangesNothing: false }))
                Assert.True(line.Score >= AskEngine.Confident, $"\"{c.Typed}\": {line} {line.Score:0.00}");
        }
    }

    /// <summary>The other side of holding back: what people plainly say still takes one Enter.</summary>
    [Theory]
    [InlineData("play doom")]
    [InlineData("play doom again")]
    [InlineData("please play doom")]
    [InlineData("launch hades")]
    [InlineData("mark doom as favorite")]
    [InlineData("put doom in favorites")]
    [InlineData("hide doom")]
    [InlineData("put doom on aggressive")]
    [InlineData("hdr on for doom")]
    [InlineData("turn on hdr for doom")]
    [InlineData("i'd like game mode on")]
    [InlineData("turn game mode on")]
    [InlineData("game mode on thanks")]
    [InlineData("change theme to abyssal")]
    [InlineData("run doom as admin")]
    [InlineData("don't start with windows")]
    [InlineData("open discord")]
    public void APlainCommand_StillTakesOneEnter(string typed)
    {
        var (engine, host) = New();
        host.Switches["Start with Windows"] = true;
        var top = Top(engine, typed);
        Assert.True(Runs(top, typed), $"{top}");
    }

    // --- two commands ---

    [Theory]
    [InlineData("hdr on for doom and play it", "play:doom16")]
    [InlineData("profile aggressive for doom and hdr on", "SetProfileCommand:doom16:Aggressive")]
    [InlineData("game mode on and debug logging on", "Verbose logging=True")]
    public void TwoCommands_BothRun(string typed, string second)
    {
        var (engine, host) = New();
        // The game of an earlier reply isn't what "it" means in the second half.
        engine.Context.Carried = host.Game("hades");
        engine.Context.CarriedAtUtc = DateTime.UtcNow;
        var top = Top(engine, typed)!;
        Assert.StartsWith("chain|", top.Key);
        top.Run!();
        Assert.Contains(second, host.Done);
        Assert.DoesNotContain(host.Done, d => d.Contains("hades", StringComparison.Ordinal));
    }

    // --- "it" ---

    [Theory]
    [InlineData("close it", "game.close|doom16")]
    [InlineData("suspend it", "game.suspend|doom16")]
    public void It_IsTheGameAsItIsNow(string typed, string key)
    {
        var (engine, host) = New();
        var play = Top(engine, "play doom")!;
        engine.Remember(play, play.Run!()!);
        host.Running.Add("doom16");
        var top = Top(engine, typed)!;
        Assert.StartsWith(key, top.Key);
        Assert.True(Runs(top, typed), $"{top}");
    }

    // --- what really happened ---

    [Fact]
    public void AnOldTurnOn_DoesNotTurnItOff()
    {
        var (engine, host) = New();
        var card = Top(engine, "is doom run as admin")!.Run!()!;
        var turnOn = card.Buttons.First(b => b.Label == "Turn On");
        host.Game("doom16").Entry.RunAsAdmin = true; // turned on in Edit Game meanwhile
        turnOn.Run();
        Assert.True(host.Game("doom16").Entry.RunAsAdmin);
    }

    [Fact]
    public async Task ARefusedSuspend_IsSaid_WithNoUndo()
    {
        var (engine, host) = New(running: "doom16");
        host.SettledAs = new AskOutcome(false, "DOOM uses Easy Anti-Cheat, so it can't be suspended");
        var reply = Top(engine, "suspend doom")!.Run!()!;
        while (reply.Then is { } then) reply = (await then())!;
        Assert.DoesNotContain("is suspended", reply.Title);
        Assert.Null(reply.Undo);
        Assert.Contains("Easy Anti-Cheat", reply.Title + string.Join(" ", reply.Lines.Select(l => l.Text)));
    }

    [Fact]
    public void ARemoveThatDidntHappen_IsNotSaidToHave()
    {
        var (engine, host) = New();
        host.CanRemove = false;
        var line = Top(engine, "remove doom")!;
        Assert.Equal(AskTier.Confirm, line.Tier);
        Assert.DoesNotContain("is removed", line.Run!()!.Title);
        host.CanRemove = true;
        Assert.Contains("is removed", line.Run!()!.Title);
        Assert.Contains("removed:doom16", host.Done);
    }

    [Theory]
    [InlineData("suspend doom", "isn't running")]
    [InlineData("close doom", "isn't running")]
    public void AGameThatIsntRunning_IsSaid(string typed, string said)
    {
        var (engine, host) = New();
        var top = Top(engine, typed)!;
        Assert.False(Runs(top, typed));
        Assert.Contains(said, top.Run!()!.Title);
        Assert.Empty(host.Done);
    }

    // --- which games ---

    [Fact]
    public void Not_LeavesThoseGamesOut()
    {
        var (engine, host) = New();
        string List(string typed) => string.Join("|", Top(engine, typed)!.Run!()!.Lines.Where(l => l.Row != null).Select(l => l.Row!.Title).Order());
        Assert.Equal("Breath of the Wild|Cyberpunk 2077|The Outer Worlds", List("games not on steam"));
        host.Game("tow").Entry.IsEpicGame = host.Game("cp").Entry.IsGogGame = true;
        Assert.Equal("The Outer Worlds", List("epic games"));
        Assert.Equal("Cyberpunk 2077|The Outer Worlds", List("gog or epic games"));
        host.Game("doom16").Entry.IsFavorite = host.Game("cp").Entry.IsFavorite = true;
        Assert.Equal("Cyberpunk 2077|DOOM", List("my favorite games"));
        var others = Top(engine, "games not in my favorites")!.Run!()!;
        Assert.DoesNotContain(others.Lines, l => l.Row?.Title is "Cyberpunk 2077" or "DOOM");
        Assert.Contains((host.GameList.Count - 2).ToString(), others.Title);
    }

    // --- periods ---

    /// <summary>The fake day is Sunday 13 December 2026.</summary>
    [Theory]
    [InlineData("what did i play in 2025", 2025, 1, 1, 2026, 1, 1)]
    [InlineData("what did i play last december", 2025, 12, 1, 2026, 1, 1)]
    [InlineData("what did i play in march 2025", 2025, 3, 1, 2025, 4, 1)]
    [InlineData("what did i play last weekend", 2026, 12, 5, 2026, 12, 7)]
    [InlineData("what did i play this weekend", 2026, 12, 12, 2026, 12, 14)]
    [InlineData("what did i play yesterday", 2026, 12, 12, 2026, 12, 13)]
    public void Periods_AreReadAsSaid(string typed, int y1, int m1, int d1, int y2, int m2, int d2)
    {
        var (engine, host) = New();
        DateTime from = new(y1, m1, d1), until = new(y2, m2, d2);
        void Played(string id, DateTime local) => host.SessionList.Add(new PlaySession
        {
            GameId = id, GameName = host.Game(id).Name, StartUtc = local.ToUniversalTime(), EndUtc = local.AddMinutes(60).ToUniversalTime(), Minutes = 60,
        });
        Played("w3", from.AddHours(10));
        if (until.AddHours(-3) < host.NowLocal) Played("cp", until.AddHours(-3));
        Played("ori", from.AddHours(-4));
        if (until.AddHours(4) < host.NowLocal) Played("ow", until.AddHours(4));
        var reply = Top(engine, typed)!.Run!()!;
        string said = reply.Title + "\n" + string.Join("\n", reply.Lines.Select(l => $"{l.Label} {l.Text} {l.Row?.Title} {string.Join(", ", l.Items ?? [])}"));
        Assert.Contains("Witcher", said);
        Assert.DoesNotContain("Ori and", said);
        Assert.DoesNotContain("Outer Wilds", said);
    }

    [Theory]
    [InlineData("games not played in 2 years", "2 years")]
    [InlineData("games i haven't played in 6 months", "6 months")]
    [InlineData("games not played in 3 weeks", "3 weeks")]
    public void NotPlayedIn_KeepsItsUnit(string typed, string said)
    {
        var (engine, _) = New();
        Assert.Contains(said, Top(engine, typed)!.Run!()!.Title);
    }

    /// <summary>"change" is the settings' own word when it is a command; "when did ... change" is Activity &amp; History's to answer.</summary>
    [Fact]
    public void WhenDidItChange_IsAnsweredFromActivity_NotTheSettingAsItIsNow()
    {
        var (engine, host) = New();
        host.ControlList.Add(new AskControl
        {
            Id = "System|Zork|Unmute Speakers While Playing", Label = "Unmute Speakers While Playing", Card = "Zork", Page = "System", Kind = AskControlKind.Toggle,
            Aliases = ["sound"], IsOn = () => true, SetOn = _ => { },
        });
        engine.Reload();
        host.ActivityList.Add(new ActivityEntry { Id = "a", Text = "Sound device changed to Headphones", TimeUtc = host.NowLocal.AddDays(-1).ToUniversalTime() });
        engine.NearestActivity = _ => [("a", 0.7)];
        var lines = engine.Ask("when did my sound settings change", includeFind: false);
        int activity = lines.FindIndex(l => l.Key.StartsWith("activity.fit|", StringComparison.Ordinal)), setting = lines.FindIndex(l => l.Key.StartsWith("control|", StringComparison.Ordinal));
        Assert.True(activity >= 0 && activity < setting, string.Join("\n", lines));
        Assert.Contains(engine.Ask("change sound settings", includeFind: false), l => l.Key.StartsWith("control|System|Zork", StringComparison.Ordinal));
    }

    // --- a name that fits two games ---

    [Fact]
    public void ANameThatFitsTwoGames_AnswersForEach()
    {
        var (engine, host) = New();
        host.AddGame("rdr1", "Red Dead Redemption", steam: true);
        foreach (var (id, minutes) in new[] { ("rdr1", 90), ("rdr2", 200), ("w3", 600) })
            host.SessionList.Add(new PlaySession { GameId = id, GameName = host.Game(id).Name, StartUtc = host.NowLocal.AddDays(-1).ToUniversalTime(), EndUtc = host.NowLocal.AddDays(-1).AddMinutes(minutes).ToUniversalTime(), Minutes = minutes });
        var lines = engine.Ask("how long have i played red dead this week", includeFind: false).Take(2).ToList();
        Assert.Equal(["rdr1", "rdr2"], lines.Select(l => l.Key.Split('|')[1]).Order());
        Assert.All(lines, l => Assert.Equal("Did you mean", l.Group));
        Assert.DoesNotContain(lines, l => l.Run!()!.Title.Contains("Witcher", StringComparison.Ordinal));
    }

    // --- offered wordings lead back ---

    /// <summary>A line's own wording is what "Did you mean" and learning use, so asking it again must find that line.</summary>
    [Fact]
    public void EveryOfferedWording_LeadsBackToItsLine()
    {
        var host = new FakeAskHost();
        host.Details["doom"] = new SteamAppDetails { PlayModes = ["Single-player", "Steam Cloud", "Steam Achievements"], Developers = "id Software" };
        var engine = new AskEngine(host);
        var seen = new HashSet<string>();
        var lost = new List<string>();
        foreach (string text in AskRankingTests.Cases.Select(c => c.Typed).Append("low fps in doom").Append("doom won't start").Append("where did doom go"))
            foreach (var line in engine.Ask(text, includeFind: false).Where(l => l.Phrase.Length > 0 && seen.Add(l.Key)))
                if (engine.Match(line.Phrase, AskText.Clean(line.Phrase)).All(b => b.Key != line.Key)) lost.Add($"{line.Key}: \"{line.Phrase}\"");
        Assert.True(lost.Count == 0, string.Join("\n", lost));
    }

    // --- a game the Library doesn't have ---

    [Theory]
    [InlineData("hide stardew valley", "stardew valley")]
    [InlineData("play fortnite", "fortnite")]
    [InlineData("suspend fortnite", "fortnite")]
    [InlineData("favorite terraria", "terraria")]
    [InlineData("play without changes terraria", "terraria")]
    [InlineData("profile aggressive for terraria", "terraria")]
    [InlineData("dlss off for terraria", "terraria")]
    [InlineData("terraria won't start", "terraria")]
    [InlineData("which store is terraria from", "terraria")]
    [InlineData("how long have i played terraria", "terraria")]
    [InlineData("and terraria?", "terraria")]
    public void AGameNotInTheLibrary_IsSaid_AndNoOtherIsTouched(string typed, string name)
    {
        var (engine, host) = New();
        // The matching model always has a nearest game; it isn't an answer to a name.
        engine.NearestGames = _ => [("rdr2", 0.9)];
        var top = Top(engine, typed);
        Assert.Equal("game.unknown", top?.Key);
        Assert.Contains($"“{name}”", top!.Title);
        top.Run!();
        Assert.Empty(host.Done);
        Assert.DoesNotContain(engine.Ask(typed, includeFind: false), i => i.Key.StartsWith("games.fit", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("the mouse is jumping")]
    [InlineData("crop my artwork")]
    [InlineData("how long does shader caching take")]
    [InlineData("how long until christmas")]
    [InlineData("windows updated while i was playing")]
    [InlineData("sound coming from monitor but not headphones")]
    [InlineData("sci fi game set in space")]
    [InlineData("dark fantasy")]
    [InlineData("play something scary")]
    [InlineData("hide doom")]
    [InlineData("play witcher")]
    [InlineData("launch discord")]
    [InlineData("stats this week")]
    public void OtherWords_AreNotTakenForAMissingGame(string typed)
    {
        var (engine, _) = New();
        Assert.DoesNotContain(engine.Ask(typed, includeFind: false), i => i.Key == "game.unknown");
    }

    /// <summary>One letter off is a typo, but not the first: "portal" is another game, not Mortal Shell.</summary>
    [Fact]
    public void AnotherGamesName_OneLetterOff_IsNotThisGame()
    {
        var (engine, host) = New();
        host.AddGame("mortal", "Mortal Shell II", steam: true);
        engine.Reload();
        Assert.Equal("game.unknown", Top(engine, "hide portal")?.Key);
        Assert.StartsWith("game.hide|mortal", Top(engine, "hide mortel")!.Key);
    }

    // --- settings named the other way round, and choices ---

    [Theory]
    [InlineData("power throttling off", true)]
    [InlineData("turn off power throttling", true)]
    [InlineData("power throttling on", false)]
    [InlineData("exempt from power throttling off", false)]
    [InlineData("exempt from power throttling on", true)]
    public void PowerThrottlingOff_TurnsTheExemptionOn(string typed, bool exempt)
    {
        const string label = "Exempt the Game From Power Throttling";
        var (engine, host) = New();
        bool on = !exempt;
        host.ControlList.Add(new AskControl
        {
            Id = "System|Optimized Profile|" + label, Label = label, Card = "Optimized Profile", Page = "System", Kind = AskControlKind.Toggle,
            Inverted = AskCatalogue.NamedInReverse(label), IsOn = () => on, SetOn = v => on = v, Show = () => { },
        });
        engine.Reload();
        Top(engine, typed)!.Run!();
        Assert.Equal(exempt, on);
    }

    [Fact]
    public void SortGames_PicksNoOrder_AndMeansTheLibrary()
    {
        var (engine, host) = New();
        AskControl Order(string page, string label, string[] options, string[] aliases) => new()
        {
            Id = $"{page}|Sort|{label}", Label = label, Card = "Sort", Page = page, Kind = AskControlKind.Choice, Options = options, Aliases = aliases,
            Current = () => options[0], Choose = v => host.Done.Add("sort=" + v),
        };
        host.ControlList.Add(Order("Tools", "Tools sort order", ["Favorites First", "With Games First"], []));
        host.ControlList.Add(Order("Library", "Library sort order", ["Name", "Size on Disk"], ["sort games"]));
        engine.Reload();
        var top = Top(engine, "sort games");
        Assert.Equal("control|Library|Sort|Library sort order?", top?.Key);
        top!.Run!();
        Assert.Empty(host.Done);
        Assert.Equal("control|Library|Sort|Library sort order|Size on Disk", Top(engine, "sort by size")?.Key);
    }

    [Fact]
    public void PlayIt_WithNoGameMeant_AsksWhich()
    {
        var (engine, _) = New();
        Assert.Equal("thisgame?", Top(engine, "play it")?.Key);
    }

    [Theory]
    [InlineData("restore a backup", "Restore...")]
    [InlineData("export settings", "Back Up...")]
    [InlineData("back up", "Back Up...")]
    public void BackupButtons_TheOneNamedFirst(string typed, string label)
    {
        var (engine, host) = New();
        foreach (string button in new[] { "Back Up...", "Restore..." })
            host.ControlList.Add(new AskControl
            {
                Id = "Settings|Backup & Restore|" + button, Label = button, Card = "Backup & Restore", Page = "Settings", Kind = AskControlKind.Action, Tier = AskTier.Open,
            });
        engine.Reload();
        Assert.Equal("control|Settings|Backup & Restore|" + label, Top(engine, typed)?.Key);
    }
}
