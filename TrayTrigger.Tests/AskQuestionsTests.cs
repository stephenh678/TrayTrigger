using TrayTrigger.Services.Ask;

namespace TrayTrigger.Tests;

/// <summary>
/// The questions written ahead of time (AskQuestions.txt): each names a real Help section, and each finds its own
/// section first. One that lands on another section is ambiguous: reword it, move it, or drop it.
/// </summary>
public class AskQuestionsTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public void EverySectionNamed_IsInHelp()
    {
        var links = AskHelp.Sections.Select(s => s.Link).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.NotEmpty(AskQuestions.ByLink);
        var unknown = AskQuestions.ByLink.Keys.Where(k => !links.Contains(k)).ToList();
        Assert.True(unknown.Count == 0, "Not in Help: " + string.Join(", ", unknown));
    }

    [Fact]
    public void EveryQuestion_FindsItsOwnSectionFirst()
    {
        var wrong = new List<string>();
        foreach (var (link, questions) in AskQuestions.ByLink)
            foreach (string q in questions)
            {
                var top = AskHelp.Search(q, 1);
                string got = top.Count > 0 ? top[0].Section.Link : "(nothing)";
                if (!got.Equals(link, StringComparison.OrdinalIgnoreCase)) wrong.Add($"{q}  [{link}] -> {got}");
            }
        foreach (string w in wrong) output.WriteLine(w);
        Assert.Empty(wrong);
    }
}

public class AskQuestionsFileTests
{
    /// <summary>Each block is named once in a file, so none is mistaken for another's (they add up, but read as a slip).</summary>
    [Theory]
    [InlineData("AskQuestions.txt")]
    [InlineData("AskQuestions.Settings.txt")]
    public void EveryBlock_IsNamedOnce(string resource)
    {
        using var stream = typeof(AskQuestions).Assembly.GetManifestResourceStream(resource)!;
        var keys = new System.IO.StreamReader(stream).ReadToEnd().Split('\n').Select(l => l.Trim())
            .Where(l => l.StartsWith('[') && l.EndsWith(']')).ToList();
        var twice = keys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.True(twice.Count == 0, "Named twice: " + string.Join(", ", twice));
    }
}

public class AskPhraseQuestionsTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>Every wording a block is keyed by is one Ask understands: asked as it is, it gives a line.</summary>
    [Fact]
    public void EveryWording_IsUnderstood()
    {
        var (engine, host) = AskEngineTests.New();
        string game = host.GameList[0].Named.Name;
        var dead = AskQuestions.ByPhrase.Keys.Where(p => !AskQuestions.SettingWordings.Contains(p)).Where(p => engine.Ask(p.Replace(AskQuestions.GameSlot, game), includeFind: false).Count == 0).ToList();
        Assert.True(dead.Count == 0, "Not understood: " + string.Join(", ", dead));
    }

    /// <summary>Each question fits its own wording best, so it can't be taken for another.</summary>
    [Fact]
    public void EveryQuestion_FitsItsOwnWordingFirst()
    {
        var wrong = new List<string>();
        foreach (var (phrase, questions) in AskQuestions.ByPhrase)
            foreach (string q in questions.Where(q => AskQuestions.WordsOf(q).Count > 0)) // all filler: for the model only
            {
                var got = AskQuestions.Closest(q, q.Contains(AskQuestions.GameSlot));
                if (got?.Phrase != phrase) wrong.Add($"{q}  [{phrase}] -> {got?.Phrase} {got?.Fit:0.00}");
            }
        foreach (string w in wrong) output.WriteLine(w);
        Assert.Empty(wrong);
    }
}

/// <summary>
/// The wordings for the real app's settings (AskQuestions.Settings.txt) name a label that is still in the app: a renamed
/// setting would leave its questions asking for something Ask can no longer find.
/// </summary>
public class AskSettingWordingsGuardTests
{
    [Fact]
    public void EverySettingWording_NamesALabelStillInTheApp()
    {
        string app = string.Join('\n', SourceTree.Sources("*.xaml").Concat(SourceTree.Sources("*.cs").Where(f => !f.StartsWith("TrayTrigger.Tests/")))
            .Select(SourceTree.Read)).Replace("&amp;", "&").Replace("&apos;", "'").Replace("&quot;", "\"").Replace("\\\"", "\"").ToLowerInvariant();
        // A setting is named whole ("show category tabs off"); a place is opened by the names on its way ("open system › stutter check").
        var gone = AskQuestions.SettingWordings
            .Where(w => System.Text.RegularExpressions.Regex.Replace(w, @"\s+(on|off)$", string.Empty).ToLowerInvariant() is var subject
                && !app.Contains(subject)
                && !(subject.StartsWith("open ") && subject[5..].Split(" › ").All(app.Contains)))
            .ToList();
        Assert.True(gone.Count == 0, "No longer a label in the app: " + string.Join(", ", gone));
    }
}
