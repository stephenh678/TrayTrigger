using System.IO;
using System.Linq;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// A game's own notes: the links in one (web addresses, and paths that only ever open Explorer), saving from Game Details'
/// Notes tab, and where notes are searched (Search everything, Smart Search, the Library's filter box and Has notes).
/// </summary>
public class GameNotesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerNotesTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static string Expand(string s) => s.Replace("%APPDATA%", @"C:\Users\Pat\AppData\Roaming", StringComparison.OrdinalIgnoreCase)
        .Replace("%HOMESHARE%", @"\\server\pat", StringComparison.OrdinalIgnoreCase);

    private static List<NotePart> Links(string note) => NoteLinks.Split(note, Expand).Where(p => p.Kind != NotePartKind.Text).ToList();

    // --- The links in a note ---

    [Fact]
    public void AWebAddress_IsALink_WithoutTheFullStopAfterIt()
    {
        var link = Assert.Single(Links("Mod guide at https://www.nexusmods.com/witcher3/mods/1234. Read it first."));
        Assert.Equal(NotePartKind.Web, link.Kind);
        Assert.Equal("https://www.nexusmods.com/witcher3/mods/1234", link.Target);
    }

    [Fact]
    public void ABracketAroundAnAddress_IsLeftOff_ButOneInsideItIsKept()
    {
        Assert.Equal("https://example.com/a", Assert.Single(Links("(see https://example.com/a)")).Target);
        Assert.Equal("https://en.wikipedia.org/wiki/Doom_(1993)", Assert.Single(Links("https://en.wikipedia.org/wiki/Doom_(1993)")).Target);
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData(@"\\server\share\mods")]
    [InlineData(@"\\?\C:\Windows")]
    [InlineData("ftp://example.com/x")]
    [InlineData("%NOSUCHVARIABLE%\\mods")]
    [InlineData("%HOMESHARE%\\mods")]
    public void NothingOffThisPc_OrThatIsntAWebPage_IsALink(string note) => Assert.Empty(Links(note));

    [Fact]
    public void APath_RunsToTheEndOfItsLine_SinceFolderNamesHaveSpaces()
    {
        var link = Assert.Single(Links("Mods: C:\\Program Files (x86)\\Steam\\steamapps\\common\\The Witcher 3\\mods.\nNext line"));
        Assert.Equal(NotePartKind.Path, link.Kind);
        Assert.Equal(@"C:\Program Files (x86)\Steam\steamapps\common\The Witcher 3\mods", link.Target);
    }

    [Fact]
    public void Quotes_EndAPathSooner()
    {
        var parts = NoteLinks.Split("Saves in \"D:\\Saves\\Witcher\" and backed up weekly", Expand);
        var link = Assert.Single(parts, p => p.Kind == NotePartKind.Path);
        Assert.Equal(@"D:\Saves\Witcher", link.Target);
        Assert.Equal(" and backed up weekly", parts[^1].Text);
    }

    [Fact]
    public void AVariable_IsFilledIn()
    {
        var link = Assert.Single(Links(@"Config: %APPDATA%\CD Projekt Red\The Witcher 3"));
        Assert.Equal(@"C:\Users\Pat\AppData\Roaming\CD Projekt Red\The Witcher 3", link.Target);
    }

    [Fact]
    public void TheWordsAroundTheLinks_AreKeptAsWritten()
    {
        const string note = "Use https://a.example/x then C:\\Games\\Mods";
        Assert.Equal(note, string.Concat(NoteLinks.Split(note, Expand).Select(p => p.Text)));
    }

    [Fact]
    public void ADriveLetterInsideAWord_IsNotAPath() => Assert.Empty(Links(@"ratio 16:9\nah, and AB:\x"));

    // --- Where a path opens ---

    private static NoteLinks.Place? Resolve(string path, string[] folders, string[] files, bool network = false) =>
        NoteLinks.Resolve(path, f => folders.Contains(f, StringComparer.OrdinalIgnoreCase), f => files.Contains(f, StringComparer.OrdinalIgnoreCase), _ => network);

    [Fact]
    public void AFolder_OpensAsItself_AndAFile_IsShownInItsFolder()
    {
        Assert.Equal(new NoteLinks.Place(@"C:\Games\Mods", false), Resolve(@"C:\Games\Mods", [@"C:\Games\Mods"], []));
        Assert.Equal(new NoteLinks.Place(@"C:\Games\Doom\doom.exe", true), Resolve(@"C:\Games\Doom\doom.exe", [@"C:\Games\Doom"], [@"C:\Games\Doom\doom.exe"]));
    }

    [Fact]
    public void WordsAfterAnUnquotedPath_AreDropped_UntilWhatIsLeftIsThere() =>
        Assert.Equal(new NoteLinks.Place(@"C:\My Games\Saves", false), Resolve(@"C:\My Games\Saves and backups weekly", [@"C:\My Games\Saves", @"C:\My Games"], []));

    [Fact]
    public void APathThatIsntThere_OpensTheNearestFolderAboveIt_ButNotTheDriveAlone()
    {
        Assert.Equal(new NoteLinks.Place(@"C:\Games", false), Resolve(@"C:\Games\Gone\mods", [@"C:\Games"], []));
        Assert.Null(Resolve(@"C:\Gone\mods", [@"C:\"], []));
        Assert.Equal(new NoteLinks.Place(@"C:\", false), Resolve(@"C:\", [@"C:\"], []));
    }

    /// <summary>A folder with spaces above it that has gone: the nearest folder above it, not the first start cut at a space.</summary>
    [Fact]
    public void AGoneFolder_UnderFoldersWithSpaces_OpensTheNearestFolderAboveIt() =>
        Assert.Equal(new NoteLinks.Place(@"C:\Program Files (x86)\Steam\steamapps\common\Dawnwalker", false),
            Resolve(@"C:\Program Files (x86)\Steam\steamapps\common\Dawnwalker\mods",
                [@"C:\Program Files", @"C:\Program Files (x86)", @"C:\Program Files (x86)\Steam\steamapps\common\Dawnwalker"], []));

    [Fact]
    public void ANetworkDrive_IsNeverOpened() => Assert.Null(Resolve(@"Z:\Mods", [@"Z:\Mods"], [], network: true));

    // --- Game Details' Notes tab ---

    private IconExtractorService Icons() => new(new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local")));

    private (GameDetailsViewModel Vm, List<GameEntry> Saved) Open(GameEntry game, bool withEditor = true)
    {
        var saved = new List<GameEntry>();
        var host = withEditor
            ? new GameEditHost(g => new GameEditViewModel(g, ["Action"], Icons()), saved.Add, () => true, () => false)
            : null;
        return (new GameDetailsViewModel(game, new SteamMetadataService(), new CatalogueSteamSearchService(), editHost: host), saved);
    }

    private static GameEntry Game() => new() { Name = "Zq" + Guid.NewGuid().ToString("N")[..8], Category = "Action" };

    [Fact]
    public void ANoteTyped_IsSavedWithDone_TrimmedAndDated() => StaThread.Run(() =>
    {
        var game = Game();
        var (vm, saved) = Open(game);
        Assert.True(vm.ShowNotesEmpty);
        vm.EditNotesCommand.Execute(null);
        Assert.True(vm.IsNotesTab);
        Assert.True(vm.IsEditingNotes);
        vm.NotesDraft = "  Use the HD Reworked mod.  ";
        vm.DoneNotesCommand.Execute(null);
        Assert.Equal("Use the HD Reworked mod.", game.Notes);
        Assert.NotNull(game.NotesEditedUtc);
        Assert.Single(saved);
        Assert.True(vm.ShowNotesText);
        Assert.StartsWith("Edited today", vm.NotesEditedCaption);
    });

    [Fact]
    public void LeavingTheTab_KeepsWhatWasTyped_AndUnchangedTextIsntSavedAgain() => StaThread.Run(() =>
    {
        var game = Game();
        game.Notes = "Old";
        var (vm, saved) = Open(game);
        vm.StartEditingNotes();
        vm.SaveNotes();
        Assert.Empty(saved);
        vm.NotesDraft = "New";
        vm.SelectedTab = GameDetailsTab.Overview;
        Assert.Equal("New", game.Notes);
        Assert.Single(saved);
        Assert.False(vm.IsEditingNotes);
    });

    [Fact]
    public void AnEmptiedNote_IsNoNote() => StaThread.Run(() =>
    {
        var game = Game();
        game.Notes = "Something";
        game.NotesEditedUtc = DateTime.UtcNow;
        var (vm, _) = Open(game);
        vm.StartEditingNotes();
        vm.NotesDraft = "   \n ";
        vm.FinishEditingNotes();
        Assert.Null(game.Notes);
        Assert.Null(game.NotesEditedUtc);
        Assert.True(vm.ShowNotesEmpty);
    });

    [Fact]
    public void APageThatCannotEdit_HasNoNotesTab() => StaThread.Run(() =>
    {
        var (vm, _) = Open(Game(), withEditor: false);
        vm.SelectedTab = GameDetailsTab.Notes;
        Assert.True(vm.IsOverviewTab);
        Assert.False(vm.EditNotesCommand.CanExecute(null));
    });

    // --- Search ---

    [Fact]
    public void SearchEverything_ListsNotes_AfterGames_WithTheWordsFoundInTheGreyLine()
    {
        var games = new[] { new NamedItem("Reshade Tester", "Tools", "g1") };
        var notes = new[]
        {
            new NoteItem("The Witcher 3", "Note", "Installed the HD Reworked mod and Reshade preset from https://example.com", "w3"),
            new NoteItem("Doom", "Note", "Nightmare is too hard", "doom"),
        };
        var groups = GlobalSearch.Find("reshade", games, [], null, null, null, null, notes: notes);
        Assert.Equal(["Games", "Notes"], groups.Select(g => g.Name).Take(2));
        var hit = Assert.Single(groups[1].Hits);
        Assert.Equal(GlobalHitKind.Note, hit.Kind);
        Assert.Equal("The Witcher 3", hit.Title);
        Assert.StartsWith("Note: “", hit.Detail);
        Assert.Contains("Reshade", hit.Detail);
    }

    /// <summary>Notes are read as every search box reads words, and the grey line shows the words found.</summary>
    [Theory]
    [InlineData("pokemon", "Pokémon")]
    [InlineData("cafe", "café")]
    [InlineData("dont sell", "don't sell")]
    [InlineData("spiderman", "Spider-Man")]
    [InlineData("chapter 3", "chapter III")]
    [InlineData("pokemon mods", "Pokémon")]
    public void NotesSearch_IgnoresAccentsPunctuationAndNumerals(string typed, string shown)
    {
        string filler = string.Join(' ', Enumerable.Repeat("filler", 30));
        string text = $"{filler} Pokémon café mod, don't sell the Spider-Man suit, reached chapter III {filler}";
        var group = Assert.Single(GlobalSearch.Find(typed, [], [], null, null, null, null, notes: [new NoteItem("Doom", "Note", text, "doom")]));
        Assert.Contains(shown, Assert.Single(group.Hits).Detail);
        Assert.Empty(GlobalSearch.Find("zelda", [], [], null, null, null, null, notes: [new NoteItem("Doom", "Note", text, "doom")]));
    }

    [Fact]
    public void ALongNote_ShowsTheWordsAroundTheMatch()
    {
        string note = string.Join(' ', Enumerable.Repeat("filler", 30)) + " the save files live in the cloud " + string.Join(' ', Enumerable.Repeat("more", 30));
        string snippet = GlobalSearch.NoteSnippet(note, ["save"]);
        Assert.StartsWith("…", snippet);
        Assert.EndsWith("…", snippet);
        Assert.Contains("save files", snippet);
        Assert.True(snippet.Length <= 74);
    }
}
