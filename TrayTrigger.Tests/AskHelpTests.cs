using System.IO;
using TrayTrigger.Services;
using TrayTrigger.Services.Ask;

namespace TrayTrigger.Tests;

/// <summary>
/// Questions answered from Help: the set the cut-offs were measured on. Each must find its topic first, with Ask's own
/// words (no model), and a question that Help doesn't cover must find nothing over the floor.
/// </summary>
public class AskHelpTests
{
    public static TheoryData<string, string> Questions() => new()
    {
        { "what is hags", "tweaks/hags" },
        { "what does hardware accelerated gpu scheduling do", "tweaks/hags" },
        { "what is core isolation", "tweaks/core_isolation" },
        { "what is memory integrity", "tweaks/core_isolation" },
        { "what does nagle do", "tweaks/nagle_disable" },
        { "what is mpo", "tweaks/mpo_disable" },
        { "what is multiplane overlay", "tweaks/mpo_disable" },
        { "explain the ultimate power plan", "tweaks/power_plan|profiles/power_plan" },
        { "what is game mode", "tweaks/game_mode" },
        { "what is a restore point", "tweaks/restore_point" },
        { "what is xmp", "tweaks/stutter_xmp" },
        { "what is the dlss override", "dlss/override" },
        { "how do performance profiles work", "profiles/overview" },
        { "what does the aggressive profile do", "profiles/overview" },
        { "what is cpu affinity", "profiles/cpu_affinity" },
        { "how does the game scanner work", "scanner/overview" },
        { "how do i write a script", "scripts/writing" },
        { "how do launch scripts work", "scripts/overview" },
        { "how do tools work", "tools/overview" },
        { "how do i start a tool with a game", "tools/start_with_games" },
        { "how do collections work", "library/collections" },
        { "where does artwork come from", "library/artwork" },
        { "how do i get a steamgriddb key", "library/api_keys" },
        { "how do i back up traytrigger", "troubleshooting/backup" },
        { "how do i report a problem", "troubleshooting/logs" },
        { "what is the beta channel", "updates/prerelease" },
        { "how do themes work", "general/themes" },
        { "what is stutter check", "tweaks/stutter_check" },
        { "how does suspend work", "library/suspend" },
        { "how do i add a game", "library/adding_games" },
        { "how do i add games from a folder", "library/adding_games|scanner/overview" },
        { "can i drop a game on the window", "library/adding_games" },
        { "what is the timer resolution", "tweaks/timer_resolution|profiles/timer_resolution" },
        { "use the nvidia card instead of the integrated one", "profiles/gpu_preference" },
        { "how do i rename a game", "library/context_menu" },
        { "does it work with game pass", "scanner/overview" },
        { "how much time have i spent gaming", "general/play-stats" },
    };

    [Theory]
    [MemberData(nameof(Questions))]
    public void Questions_FindTheirTopic(string question, string topic)
    {
        var found = AskCatalogue.HelpMatches(new FakeAskHost(), question, null);
        Assert.True(found.Count > 0, $"Nothing in Help for \"{question}\"");
        Assert.True(topic.Split('|').Contains(found[0].Section.TopicId),
            $"\"{question}\" found {found[0].Section.TopicId} › {found[0].Section.Title} ({found[0].Score:0.00}), not {topic}. Next: "
            + string.Join(", ", found.Skip(1).Take(3).Select(f => $"{f.Section.TopicId} ({f.Score:0.00})")));
        Assert.True(found[0].Score >= AskCatalogue.HelpFloor, $"\"{question}\" scored {found[0].Score:0.00}");
    }

    [Theory]
    [InlineData("what is the capital of france")]
    [InlineData("how do i bake bread")]
    [InlineData("why is the sky blue")]
    public void Questions_HelpDoesNotCover_FindNothing(string question)
    {
        var found = AskCatalogue.HelpMatches(new FakeAskHost(), question, null);
        if (found.Count > 0)
            Assert.True(found[0].Score < AskCatalogue.HelpFloor, $"\"{question}\" found {found[0].Section.TopicId} ({found[0].Score:0.00})");
    }

    [Fact]
    public void Passages_CoverEverySection_InWholeSentences()
    {
        foreach (var section in AskHelp.Sections)
        {
            var sentences = AskHelp.SentencesOf(section);
            var passages = AskHelp.Passages(section);
            Assert.Equal(string.Join(' ', sentences), string.Join(' ', passages.Select(p => p.Text)));
            Assert.All(passages, p => Assert.True(p.Text.Split(' ').Length <= AskHelp.PassageWords || sentences[p.Start] == p.Text,
                $"{section.Link} has a passage of {p.Text.Split(' ').Length} words"));
        }
    }

    [Fact]
    public void AQuestionAboutLaterInASection_QuotesFromThere()
    {
        var section = AskHelp.Sections.First(s => AskHelp.Passages(s).Count >= 3);
        var (start, text) = AskHelp.Passages(section)[2];
        string quote = AskHelp.ExcerptFrom(section, start);
        Assert.StartsWith(AskHelp.SentencesOf(section)[start], quote);
        Assert.True(quote.Split(' ').Length <= AskHelp.ExcerptWords + 1, quote);
        Assert.Equal(section.Excerpt, AskHelp.ExcerptFrom(section, 0));
    }

    [Fact]
    public void WordsFromLaterInASection_PickThatPassage()
    {
        // "Uninstaller" is said only in the middle of Backups' automatic-backup section.
        var (section, _, start) = AskCatalogue.HelpMatches(new FakeAskHost(), "will the uninstaller delete my backups", null)[0];
        Assert.Equal("troubleshooting/backup", section.TopicId);
        Assert.Contains("uninstall", AskHelp.ExcerptFrom(section, start), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("what is hags", true)]
    [InlineData("how do tools work", true)]
    [InlineData("what does nagle do", true)]
    [InlineData("hags off", false)]
    [InlineData("play rdr2", false)]
    [InlineData("is hags on", false)]
    public void Questions_AreToldFromCommands(string typed, bool question) => Assert.Equal(question, AskCatalogue.IsHelpQuestion(typed));

    [Fact]
    public void Answer_QuotesHelp_AndLinksToIt()
    {
        var engine = new AskEngine(new FakeAskHost());
        var top = engine.Ask("what is hags ", includeFind: false)[0];
        Assert.Equal("Help", top.Group);
        var reply = top.Run!();
        Assert.StartsWith("From Help · ", reply.Source);
        Assert.True((reply.Title + " " + (reply.Lines.FirstOrDefault()?.Text ?? "")).Split(' ').Length <= AskHelp.ExcerptWords + 2, reply.Title);
        // Enter reads on here (Show more) when the quote leaves some out, else it reads it in Help.
        Assert.Contains(reply.EnterAction!.Label, new[] { "Show more", "Read in Help" });
        Assert.Equal("Read in Help", reply.OpenLabel);
    }

    [Fact]
    public void SubHeading_IsFoundByItsParentsWordsToo()
    {
        // "Where the models are, and removing them" sits under "The matching models": the delete question belongs to it, not the parent.
        var top = AskHelp.Search("how do i delete the matching model").First();
        Assert.Equal("general/smart-search", top.Section.TopicId);
        Assert.Equal("Where the models are, and removing them", top.Section.Heading);
        Assert.Equal("The matching models", AskHelp.Search("what is the matching model").First().Section.Heading);
    }

    [Fact]
    public void ShowMore_GivesTheWholeSection_InPlace()
    {
        var host = new FakeAskHost();
        // A tweak's page: short enough to open out whole, each section under its heading.
        var section = AskHelp.Sections.First(s => s.TopicId == "tweaks/hags");
        var reply = AskCatalogue.HelpReply(host, section, []);
        // Show more is Enter's action, not one of the buttons; Read in Help follows them.
        var more = reply.EnterAction!;
        Assert.Equal("Show more", more.Label);
        Assert.DoesNotContain(reply.Buttons, b => b.Label == "Show more");
        Assert.False(more.Link);
        Assert.DoesNotContain(reply.Lines, l => l.Text.Contains('['));

        var whole = more.Run()!;
        Assert.True(whole.Replaces);
        string shown = whole.Title + " " + string.Join(" ", whole.Lines.Select(l => l.Text));
        foreach (var part in AskHelp.Sections.Where(s => s.TopicId == "tweaks/hags"))
        {
            if (part.Heading.Length > 0) Assert.Contains(whole.Lines, l => l.Text == part.Heading && l.Help?.Kind == HelpBlockKind.Heading);
            foreach (var (_, text) in AskHelp.Blocks(part))
                Assert.Contains(text, shown);
        }
        Assert.DoesNotContain(whole.Buttons, b => b.Label == "Show more");
        Assert.Equal("Read in Help", whole.EnterAction!.Label);
    }

    [Fact]
    public void Answer_DoesNotTakeOverRecords()
    {
        var engine = new AskEngine(new FakeAskHost());
        Assert.NotEqual("Help", engine.Ask("what did i play this week ", includeFind: false)[0].Group);
        Assert.NotEqual("Help", engine.Ask("how many games ", includeFind: false)[0].Group);
    }

    [Fact]
    public void EverySection_HasAnExcerpt_WithinTheLimit()
    {
        foreach (var s in AskHelp.Sections)
        {
            int words = s.Excerpt.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            Assert.True(words <= AskHelp.ExcerptWords, $"{s.Link}: {words} words");
        }
        Assert.True(AskHelp.Sections.Count > 300, $"{AskHelp.Sections.Count} sections");
    }
}

/// <summary>
/// The matching model on the same questions, when its files are in the repo's .ask-model folder (they aren't on the build
/// server, where this does nothing): most find their topic, and questions Help doesn't cover stay under the cut-off.
/// </summary>
public class AskHelpModelTests
{
    private static string? ModelFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string folder = Path.Combine(dir.FullName, ".ask-model");
            if (File.Exists(Path.Combine(folder, "model.onnx"))) return folder;
        }
        return null;
    }

    [Fact]
    public void Model_FindsHelpsTopics_AndNotOthers()
    {
        if (ModelFolder() is not { } folder) return;
        using var model = AskModel.Load(folder);
        var byLink = AskHelp.Sections.GroupBy(s => s.Link).ToDictionary(g => g.Key, g => g.First());
        var passages = AskHelpVectors.Texts(AskHelp.Sections).Select(t => (Section: byLink[t.Link], Vector: model.EmbedStored(t.Text))).ToList();
        (AskHelpSection Section, double Similarity) Best(string q)
        {
            var v = model.EmbedQuery(q);
            return passages.Select(x => (x.Section, AskModel.Similarity(v, x.Vector))).MaxBy(x => x.Item2);
        }

        var questions = AskHelpTests.Questions().Select(r => ((string)r[0], (string)r[1])).ToList();
        var missed = questions.Where(q => !q.Item2.Split('|').Contains(Best(q.Item1).Section.TopicId)).Select(q => q.Item1).ToList();
        Assert.True(missed.Count <= questions.Count / 10, "Missed: " + string.Join(", ", missed));

        foreach (string q in new[] { "what is the capital of france", "how do i bake bread", "why is the sky blue", "who won the world cup", "tell me a joke" })
            Assert.True(Best(q).Similarity < AskModelHook.MinHelpSimilarity, $"\"{q}\" {Best(q).Similarity:0.00} to {Best(q).Section.Link}");
    }
}
