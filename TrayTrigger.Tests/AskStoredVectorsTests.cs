using System.IO;
using System.Linq;
using TrayTrigger.Services.Ask;

namespace TrayTrigger.Tests;

/// <summary>
/// The stored numbers for Help, worked out by the larger model ahead of time (docs/ask-build-notes.md). A Help passage
/// they don't have is read by the small model on the user's PC instead, which matches less well.
/// </summary>
public class AskStoredVectorsTests
{
    [Fact]
    public void EveryHelpPassage_HasStoredNumbers()
    {
        var missing = AskHelpVectors.Texts(AskHelp.Sections).Select(t => t.Text).Where(t => AskStoredVectors.Find(t) == null).ToList();
        Assert.True(missing.Count == 0,
            $"{missing.Count} Help passages have no stored numbers. Help changed: run the Debug exe with "
            + "--screenshot-ask-vectors Services\\Ask\\AskStoredVectors.bin (docs/ask-build-notes.md). First: " + missing.FirstOrDefault());
    }

    /// <summary>The questions written ahead for commands and settings are compared on every load, so they come read too.</summary>
    [Fact]
    public void EveryWrittenAheadQuestion_HasStoredNumbers()
    {
        var missing = AskQuestions.ByPhrase.SelectMany(p => p.Value).Distinct().Where(q => AskStoredVectors.Find(q) == null).ToList();
        Assert.True(missing.Count == 0,
            $"{missing.Count} written-ahead questions have no stored numbers. Run the Debug exe with "
            + "--screenshot-ask-vectors Services\\Ask\\AskStoredVectors.bin (docs/ask-build-notes.md). First: " + missing.FirstOrDefault());
    }

    [Fact]
    public void TheFile_ReadsBackWhatWasWritten()
    {
        string path = Path.Combine(Path.GetTempPath(), "tt-stored-vectors.bin");
        var v = AskModel.Normalized(Enumerable.Range(1, AskModel.Dimensions).Select(i => (float)i).ToArray());
        AskStoredVectors.Write(path, [("hello", v), ("hello", v), ("world", v)]);
        var read = AskStoredVectors.Read(File.ReadAllBytes(path));
        File.Delete(path);
        Assert.Equal(2, read.Count);
        Assert.Equal(v[^1], read[AskStoredVectors.Key("hello")][^1], 3);
    }
}
