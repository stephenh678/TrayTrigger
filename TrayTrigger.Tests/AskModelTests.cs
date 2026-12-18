using System.IO;
using TrayTrigger.Services.Ask;

namespace TrayTrigger.Tests;

/// <summary>
/// Smart Search's models, run for real from the repo's .ask-model folder (gitignored; tools/Get-AskModels.ps1 fills
/// it). Without the files these tests pass without checking anything, so CI isn't held up.
/// </summary>
public class AskModelTests
{
    private static string? ModelFolder()
    {
        string dir = AppContext.BaseDirectory;
        while (dir.Length > 3 && !File.Exists(Path.Combine(dir, "TrayTrigger.csproj"))) dir = Path.GetDirectoryName(dir)!;
        string folder = Path.Combine(dir, ".ask-model");
        return File.Exists(Path.Combine(folder, AskModel.ModelFile)) && File.Exists(Path.Combine(folder, "mt", AskModel.ModelFile)) ? folder : null;
    }

    private static AskModelHook? Loaded(FakeAskHost host)
    {
        if (ModelFolder() is not { } source) return null;
        // Beside the test's exe, where the app's own build puts them (Models\ask and Models\ask-mt).
        foreach (var (kind, from) in new[] { (AskModel.Main, source), (AskModel.Commands, Path.Combine(source, "mt")) })
        {
            string folder = AskModel.Folder(kind);
            Directory.CreateDirectory(folder);
            foreach (var (file, _, _) in kind.Files)
            {
                string target = Path.Combine(folder, file);
                if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(Path.Combine(from, file)).Length)
                    File.Copy(Path.Combine(from, file), target, overwrite: true);
            }
        }
        string local = Path.Combine(Path.GetTempPath(), "tt-ask-model-test");
        Directory.CreateDirectory(local);
        var hook = new AskModelHook(host, local, _ => { });
        hook.Start();
        for (int i = 0; i < 300 && !hook.IsReady; i++) Thread.Sleep(100);
        Assert.True(hook.IsReady, "The models didn't load from .ask-model");
        return hook;
    }

    /// <summary>
    /// Smart Search reads Help and the library in the background, and lets the model go when the panel closes or a game
    /// starts. Disposed under a run, ONNX Runtime crashed the process (0xc0000005); now Dispose waits for the run in
    /// progress and later reads are refused.
    /// </summary>
    [Fact]
    public async Task Disposing_WhileOtherThreadsRead_RefusesInsteadOfCrashing()
    {
        string? folder = ModelFolder();
        if (folder == null) return;
        for (int round = 0; round < 10; round++)
        {
            var model = AskModel.Load(folder);
            int refused = 0;
            var readers = Enumerable.Range(0, 4).Select(r => Task.Run(() =>
            {
                for (int i = 0; i < 200; i++)
                {
                    try { model.Embed($"reader {r} sentence {i} about display settings and sound"); }
                    catch (ObjectDisposedException) { Interlocked.Increment(ref refused); return; }
                }
            })).ToArray();
            Thread.Sleep(15 + round * 3);
            model.Dispose();
            model.Dispose();
            await Task.WhenAll(readers);
            Assert.Throws<ObjectDisposedException>(() => model.Embed("after"));
        }
    }

    [Fact]
    public void TheFiles_MatchTheirPinnedChecksums()
    {
        if (ModelFolder() is not { } folder) return;
        foreach (var (file, sha, bytes) in AskModel.Files)
        {
            Assert.True(AskModel.Matches(Path.Combine(folder, file), sha), file);
            Assert.Equal(bytes, new FileInfo(Path.Combine(folder, file)).Length);
        }
    }

    [Fact]
    public void AGameNamed_IsTakenOutAndPutBack()
    {
        var host = new FakeAskHost();
        var hook = new AskModelHook(host, Path.GetTempPath(), _ => { });
        var (rest, game) = hook.TakeOutGame("fire up red dead redemption 2 please");
        Assert.Equal("fire up {game} please", rest);
        Assert.Equal("rdr2", game!.Id);
    }

    [Theory]
    [InlineData("fire up rdr2", "play Red Dead Redemption 2")]
    [InlineData("boot up the witcher 3", "play The Witcher 3: Wild Hunt")]
    [InlineData("how much did i game this week", "stats this week")]
    [InlineData("the sound is in the wrong place", "sound comes out of the wrong speakers")]
    [InlineData("get rid of hades 2", "remove Hades II")]
    [InlineData("show me the settings", "open settings")]
    [InlineData("which version am i on", "what version")]
    public void Wordings_AskDoesNotKnow_FindTheNearestItDoes(string typed, string expected)
    {
        using var hook = Loaded(new FakeAskHost());
        if (hook == null) return;
        var nearest = hook.Nearest(AskText.Clean(typed));
        Assert.NotEmpty(nearest);
        Assert.Contains(nearest, n => n.Phrase == expected);
    }

    [Fact]
    public void Nonsense_FindsNothingClose()
    {
        using var hook = Loaded(new FakeAskHost());
        if (hook == null) return;
        Assert.Empty(hook.Nearest(AskText.Clean("purple elephants dancing on the moon")));
    }

    [Fact]
    public void TheEngine_OffersTheModelsPhrasing_AsDidYouMean()
    {
        var host = new FakeAskHost();
        using var hook = Loaded(host);
        if (hook == null) return;
        var engine = new AskEngine(host) { Nearest = hook.Nearest };
        var lines = engine.Ask("let me get into rdr2 ", includeFind: false);
        Assert.Contains(lines, l => l.Key == "game.play|rdr2" && l.Group == "Did you mean");
    }

    /// <summary>A plain word that only starts a game's name ("control") doesn't hide the phrasings without a game.</summary>
    [Fact]
    public void AWordThatOnlyStartsAName_LeavesThePhrasingsWithoutAGame()
    {
        var host = new FakeAskHost();
        host.AddGame("ctrl", "Control Resonant", true);
        using var hook = Loaded(host);
        if (hook == null) return;
        var nearest = hook.Nearest("how do i control the mouse speed");
        Assert.Contains(nearest, n => !n.Phrase.Contains("Control Resonant", StringComparison.OrdinalIgnoreCase));
    }
}
