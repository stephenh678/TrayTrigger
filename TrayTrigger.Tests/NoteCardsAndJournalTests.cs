using System.IO;
using System.Linq;
using System.Text.Json;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// Game Details › Notes in two parts: the note in sections in one card (a "## " heading starts one, a link alone on a line
/// is its button, a line between sections), and the journal (dated entries stamped with the
/// hours played, newest first, one pinned, Delete with Undo), and where both are searched.
/// </summary>
public class NoteCardsAndJournalTests
{
    private static string Expand(string s) => s.Replace("%APPDATA%", @"C:\Users\Pat\AppData\Roaming", StringComparison.OrdinalIgnoreCase);

    // --- The note in sections ---

    [Fact]
    public void Headings_StartSections_TextBeforeTheFirstHasNoTitle_AndALineSitsAboveAllButTheFirst()
    {
        var cards = NoteCards.Parse("Bought on sale.\n## Mods\n- HD Reworked\n- Reshade\n## Saves\nCloud is off.", Expand);
        Assert.Equal([null, "Mods", "Saves"], cards.Select(c => c.Title));
        Assert.Equal([false, true, true], cards.Select(c => c.HasLineAbove));
        Assert.False(cards[0].HasTitle);
        Assert.Equal(NoteLineKind.Bullet, cards[1].Lines[0].Kind);
        Assert.Equal("HD Reworked", string.Concat(cards[1].Lines[0].Parts.Select(p => p.Text)));
    }

    [Fact]
    public void ANoteWithoutHeadings_IsOneSection_WithNoTitleOrLine()
    {
        const string note = "Got to chapter 3.\nThe bridge boss needs fire oil.";
        var card = Assert.Single(NoteCards.Parse(note));
        Assert.Null(card.Title);
        Assert.False(card.HasLineAbove);
        Assert.Equal(2, card.Lines.Count);
        Assert.Equal(note, NoteCards.Plain(note));
    }

    [Fact]
    public void ALinkAloneOnItsLine_IsTheCardsButton_NotALineToo_AndALinkInASentenceStaysInIt()
    {
        var card = Assert.Single(NoteCards.Parse("## Loadouts\nMeta builds at https://codmunity.gg/mw4 for Warzone\nhttps://www.nexusmods.com/witcher3\n%APPDATA%\\Witcher", Expand));
        Assert.Single(card.Lines);
        Assert.Contains(card.Lines[0].Parts, p => p.Kind == NotePartKind.Web);
        Assert.Equal(2, card.Links.Count);
        Assert.Equal("nexusmods.com", NoteCards.LinkLabel(card.Links[0]));
        Assert.Equal("Witcher", NoteCards.LinkLabel(card.Links[1]));
    }

    [Fact]
    public void AnAddressFromWww_IsALink_OpenedAsHttps_ShownAsWritten()
    {
        var link = Assert.Single(NoteLinks.Split("Guide at www.google.com/maps, then the boss."), p => p.Kind == NotePartKind.Web);
        Assert.Equal("www.google.com/maps", link.Text);
        Assert.Equal("https://www.google.com/maps", link.Target);
        Assert.Equal("google.com", NoteCards.LinkLabel(link));
    }

    [Fact]
    public void WwwInsideAPath_ToAnotherComputer_OrAFolder_IsNoWebLink()
    {
        // A share named like a site is still a place on another computer: plain words, never a website.
        Assert.DoesNotContain(NoteLinks.Split(@"Backups: \\nas\www.example.com\backup"), p => p.Kind != NotePartKind.Text);
        Assert.DoesNotContain(NoteLinks.Split(@"in mods\www.nexus.com\x"), p => p.Kind == NotePartKind.Web);
    }

    [Fact]
    public void WwwWithoutASite_OrInsideAnotherWord_IsNoLink()
    {
        Assert.DoesNotContain(NoteLinks.Split("the www. bit and awww.yes and mail me@www.example.com"), p => p.Kind == NotePartKind.Web);
        var card = Assert.Single(NoteCards.Parse("## Guide\nwww.ign.com/wiki"));
        Assert.Equal("ign.com", NoteCards.LinkLabel(Assert.Single(card.Links)));
    }

    [Fact]
    public void ASectionOfOnlyALink_IsItsButton_WithNoLines()
    {
        var cards = NoteCards.Parse("## Guide\nhttps://example.com/guide\n## Other\nWords", Expand);
        Assert.Single(cards[0].Links);
        Assert.Empty(cards[0].Lines);
    }

    [Fact]
    public void GapsBetweenParagraphs_AreOne_AndNeverAtTheEdges()
    {
        var card = Assert.Single(NoteCards.Parse("## A\n\nFirst\n\n\nSecond\n\n"));
        Assert.Equal([NoteLineKind.Text, NoteLineKind.Gap, NoteLineKind.Text], card.Lines.Select(l => l.Kind));
    }

    [Fact]
    public void NotAHeading_WithoutASpace_OrWithNothingAfterIt()
    {
        Assert.Null(NoteCards.HeadingOf("#hashtag"));
        Assert.Null(NoteCards.HeadingOf("## "));
        Assert.Null(NoteCards.HeadingOf("# of players: 4"));
        Assert.Equal("Saves", NoteCards.HeadingOf("### Saves "));
    }

    [Fact]
    public void Plain_DropsTheMarks_ForSearchAndSmartSearch() =>
        Assert.Equal("Mods\n• HD Reworked\nplain", NoteCards.Plain("## Mods\n- HD Reworked\nplain"));

    // --- The journal ---

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "TrayTriggerJournalTests");

    private static (GameDetailsViewModel Vm, List<GameEntry> Saved) Open(GameEntry game)
    {
        var saved = new List<GameEntry>();
        var host = new GameEditHost(g => new GameEditViewModel(g, ["Action"], new IconExtractorService(new StorageService(Path.Combine(Root, "roaming"), Path.Combine(Root, "local")))), saved.Add, () => true, () => false);
        var vm = new GameDetailsViewModel(game, new SteamMetadataService(), new CatalogueSteamSearchService(), editHost: host);
        vm.SelectedTab = GameDetailsTab.Notes;
        return (vm, saved);
    }

    private static GameEntry Game() => new() { Name = "Zq" + Guid.NewGuid().ToString("N")[..8], Category = "Action" };

    [Fact]
    public void Add_StampsNowAndTheHoursPlayed_AndTheNewestIsFirst() => StaThread.Run(() =>
    {
        var game = Game();
        game.CumulativePlaytimeMinutes = 3786;
        var (vm, saved) = Open(game);
        Assert.True(vm.ShowJournalEmpty);
        vm.NewJournalText = "  Got to chapter 3.  ";
        vm.AddJournalEntry();
        game.CumulativePlaytimeMinutes = 3900;
        vm.NewJournalText = "Beat the bridge boss.";
        vm.AddJournalEntryCommand.Execute(null);

        Assert.Equal(2, game.Journal!.Count);
        Assert.Equal("Got to chapter 3.", game.Journal[0].Text);
        Assert.Equal(3786, game.Journal[0].PlayedMinutes);
        Assert.Equal(["Beat the bridge boss.", "Got to chapter 3."], vm.JournalEntries.Select(e => e.Entry.Text));
        Assert.Equal("63.1h", vm.JournalEntries[1].Hours);
        Assert.StartsWith("Today, ", vm.JournalEntries[0].When);
        Assert.Equal(string.Empty, vm.NewJournalText);
        Assert.Equal("2 entries", vm.JournalCountCaption);
        Assert.Equal(2, saved.Count);
        Assert.True(game.HasNotes);
        Assert.False(game.HasNoteText);
    });

    [Fact]
    public void AnEmptyBox_AddsNothing_AndNoTimeRecorded_HasNoHours() => StaThread.Run(() =>
    {
        var game = Game();
        var (vm, saved) = Open(game);
        vm.NewJournalText = "   ";
        vm.AddJournalEntry();
        Assert.Null(game.Journal);
        Assert.Empty(saved);
        vm.NewJournalText = "First";
        vm.AddJournalEntry();
        Assert.Null(game.Journal![0].PlayedMinutes);
        Assert.Equal(string.Empty, vm.JournalEntries[0].Hours);
    });

    [Fact]
    public void AddEntry_OpensTheBox_AndAddingClosesIt_AndEscKeepsWhatWasTyped() => StaThread.Run(() =>
    {
        var game = Game();
        var (vm, _) = Open(game);
        Assert.False(vm.IsAddingJournalEntry);
        Assert.True(vm.ShowAddEntryButton);
        vm.StartAddingEntryCommand.Execute(null);
        Assert.True(vm.IsAddingJournalEntry);
        Assert.False(vm.ShowAddEntryButton);

        vm.NewJournalText = "Half typed";
        vm.CloseAddingEntryIfEmpty();
        Assert.True(vm.IsAddingJournalEntry);
        vm.CloseAddingEntry();
        Assert.False(vm.IsAddingJournalEntry);
        Assert.Equal("Half typed", vm.NewJournalText);

        vm.StartAddingEntryCommand.Execute(null);
        vm.AddJournalEntry();
        Assert.False(vm.IsAddingJournalEntry);
        Assert.Single(game.Journal!);

        vm.StartAddingEntryCommand.Execute(null);
        vm.CloseAddingEntryIfEmpty();
        Assert.False(vm.IsAddingJournalEntry);
    });

    [Fact]
    public void WordsLeftInTheBox_AreKeptAsAnEntry_WhenThePageCloses() => StaThread.Run(() =>
    {
        var game = Game();
        var (vm, _) = Open(game);
        vm.StartAddingEntryCommand.Execute(null);
        vm.NewJournalText = "Never pressed Enter";
        vm.SaveNotes();
        Assert.Equal("Never pressed Enter", Assert.Single(game.Journal!).Text);
        Assert.False(vm.IsAddingJournalEntry);
    });

    [Fact]
    public void TheNotesBoxSaving_LeavesTheJournalsWordsInItsBox() => StaThread.Run(() =>
    {
        // Esc kept the words for when the box opens again; writing the note (focus leaving its box, or Done) mustn't add them.
        var game = Game();
        var (vm, _) = Open(game);
        vm.StartAddingEntryCommand.Execute(null);
        vm.NewJournalText = "Half typed";
        vm.CloseAddingEntry();
        vm.StartEditingNotes();
        vm.NotesDraft = "Mods";
        vm.SaveNoteBox();
        vm.DoneNotesCommand.Execute(null);
        Assert.Equal("Mods", game.Notes);
        Assert.Null(game.Journal);
        Assert.Equal("Half typed", vm.NewJournalText);

        // Leaving the tab keeps them, as an entry.
        vm.SelectedTab = GameDetailsTab.Overview;
        Assert.Equal("Half typed", Assert.Single(game.Journal!).Text);
    });

    [Fact]
    public void Pinning_Adding_AndSavingTheNote_KeepTheRowsThatStay() => StaThread.Run(() =>
    {
        // The same rows, so a button on one keeps focus and a click on one isn't lost as the rows change.
        var game = Game();
        var (vm, _) = Open(game);
        vm.NewJournalText = "A"; vm.AddJournalEntry();
        var a = Assert.Single(vm.JournalEntries);
        vm.NewJournalText = "B"; vm.AddJournalEntry();
        var b = vm.JournalEntries[0];
        Assert.Equal(new[] { b, a }, vm.JournalEntries);

        bool pinRedrawn = false;
        a.PropertyChanged += (_, e) => pinRedrawn |= e.PropertyName == nameof(JournalEntryViewModel.IsPinned);
        vm.TogglePin(a);
        Assert.True(pinRedrawn);
        vm.StartEditingNotes();
        vm.NotesDraft = "Note";
        vm.SaveNoteBox();
        Assert.Equal(new[] { b, a }, vm.JournalEntries);

        vm.DeleteEntry(b);
        Assert.Equal(new[] { a }, vm.JournalEntries);
        vm.UndoDeleteEntry();
        Assert.Same(a, vm.JournalEntries[1]);
        Assert.Equal("B", vm.JournalEntries[0].Entry.Text);
    });

    [Fact]
    public void OneEntryIsPinned_AtATime() => StaThread.Run(() =>
    {
        var game = Game();
        var (vm, _) = Open(game);
        vm.NewJournalText = "A"; vm.AddJournalEntry();
        vm.NewJournalText = "B"; vm.AddJournalEntry();
        vm.TogglePin(vm.JournalEntries.Single(e => e.Entry.Text == "A"));
        Assert.Equal("A", vm.PinnedEntry!.FirstLine);
        vm.TogglePin(vm.JournalEntries.Single(e => e.Entry.Text == "B"));
        Assert.Equal("B", vm.PinnedEntry!.FirstLine);
        Assert.Single(game.Journal!, e => e.IsPinned);
        vm.TogglePin(vm.PinnedEntry!);
        Assert.False(vm.HasPinnedEntry);
    });

    [Fact]
    public void Delete_IsAtOnce_AndUndoPutsItBackWhereItWas_PinnedStill() => StaThread.Run(() =>
    {
        var game = Game();
        var (vm, saved) = Open(game);
        vm.NewJournalText = "A"; vm.AddJournalEntry();
        vm.NewJournalText = "B"; vm.AddJournalEntry();
        var a = vm.JournalEntries.Single(e => e.Entry.Text == "A");
        vm.TogglePin(a);
        vm.DeleteEntry(vm.JournalEntries.Single(e => e.Entry.Text == "A"));
        Assert.Equal(["B"], game.Journal!.Select(e => e.Text));
        Assert.True(vm.IsJournalUndoVisible);
        Assert.False(vm.HasPinnedEntry);
        int savesBefore = saved.Count;
        vm.UndoDeleteEntry();
        Assert.Equal(["A", "B"], game.Journal!.Select(e => e.Text));
        Assert.True(vm.HasPinnedEntry);
        Assert.False(vm.IsJournalUndoVisible);
        Assert.Equal(savesBefore + 1, saved.Count);
    });

    [Fact]
    public void DeletingTheLastEntry_LeavesNoJournal() => StaThread.Run(() =>
    {
        var game = Game();
        var (vm, _) = Open(game);
        vm.NewJournalText = "Only"; vm.AddJournalEntry();
        vm.DeleteEntry(vm.JournalEntries[0]);
        Assert.Null(game.Journal);
        Assert.False(game.HasNotes);
        Assert.True(vm.ShowJournalEmpty);
    });

    [Fact]
    public void EditingAnEntry_SavesItsWords_KeepsItsDate_AndAnEmptiedBoxChangesNothing() => StaThread.Run(() =>
    {
        var game = Game();
        var (vm, _) = Open(game);
        vm.NewJournalText = "Frist try"; vm.AddJournalEntry();
        var created = game.Journal![0].CreatedUtc;
        var row = vm.JournalEntries[0];
        vm.StartEditingEntry(row);
        Assert.True(row.IsEditing);
        row.Draft = "First try";
        vm.FinishEditingEntry(row);
        Assert.Equal("First try", game.Journal[0].Text);
        Assert.Equal(created, game.Journal[0].CreatedUtc);
        Assert.NotNull(game.Journal[0].EditedUtc);
        Assert.False(row.IsEditing);

        vm.StartEditingEntry(vm.JournalEntries[0]);
        vm.JournalEntries[0].Draft = "  ";
        vm.FinishEditingEntry(vm.JournalEntries[0]);
        Assert.Equal("First try", game.Journal[0].Text);
    });

    [Fact]
    public void ClosingThePage_KeepsAnEntryBeingEdited() => StaThread.Run(() =>
    {
        var game = Game();
        var (vm, _) = Open(game);
        vm.NewJournalText = "Old"; vm.AddJournalEntry();
        vm.StartEditingEntry(vm.JournalEntries[0]);
        vm.JournalEntries[0].Draft = "New";
        vm.SaveNotes();
        Assert.Equal("New", game.Journal![0].Text);
    });

    [Fact]
    public void EntryDates_ReadTodayYesterdayThisYearAndOlder()
    {
        var now = new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Local);
        Assert.StartsWith("Today, ", GameDetailsViewModel.EntryWhen(now.AddHours(-1).ToUniversalTime(), now));
        Assert.StartsWith("Yesterday, ", GameDetailsViewModel.EntryWhen(now.AddDays(-1).ToUniversalTime(), now));
        Assert.StartsWith("Dec 3, ", GameDetailsViewModel.EntryWhen(new DateTime(2026, 12, 3, 19, 15, 0, DateTimeKind.Local).ToUniversalTime(), now));
        Assert.Equal("Mar 2, 2025", GameDetailsViewModel.EntryWhen(new DateTime(2025, 3, 2, 10, 0, 0, DateTimeKind.Local).ToUniversalTime(), now));
    }

    [Fact]
    public void AGameWithoutAJournal_WritesNoneToGamesJson_AndOneWithItKeepsIt()
    {
        var plain = new GameEntry { Name = "Plain" };
        string json = JsonSerializer.Serialize(new List<GameEntry> { plain }, AppJsonContext.Default.ListGameEntry);
        Assert.DoesNotContain("Journal", json);

        var kept = new GameEntry { Name = "Kept", Journal = [new() { Text = "Chapter 3", CreatedUtc = DateTime.UtcNow, PlayedMinutes = 90, IsPinned = true }] };
        json = JsonSerializer.Serialize(new List<GameEntry> { kept }, AppJsonContext.Default.ListGameEntry);
        var back = JsonSerializer.Deserialize(json, AppJsonContext.Default.ListGameEntry)!.Single();
        var entry = Assert.Single(back.Journal!);
        Assert.Equal("Chapter 3", entry.Text);
        Assert.Equal(90, entry.PlayedMinutes);
        Assert.True(entry.IsPinned);
    }

    // --- Where they are searched ---

    [Fact]
    public void SearchEverything_FindsAJournalEntry_SayingSo_AndListsAGameOnce()
    {
        var notes = new[]
        {
            new NoteItem("Dawnwalker", "Note", "Mods: Reshade preset", "d"),
            new NoteItem("Dawnwalker", "Journal, Dec 15", "Reshade broke after the patch", "d"),
            new NoteItem("Doom", "Journal, Dec 3", "Turned Reshade off", "doom"),
        };
        var groups = GlobalSearch.Find("reshade", [], [], null, null, null, null, notes: notes);
        var hits = groups.Single(g => g.Name == "Notes").Hits;
        Assert.Equal(["Dawnwalker", "Doom"], hits.Select(h => h.Title));
        Assert.StartsWith("Note: “", hits[0].Detail);
        Assert.StartsWith("Journal, Dec 3: “", hits[1].Detail);
    }

    [Fact]
    public void AllNotesText_HoldsTheNoteAndEveryEntry_ForTheFilterBox()
    {
        var game = new GameEntry { Notes = "Mods", Journal = [new() { Text = "fire oil" }] };
        Assert.Contains("Mods", game.AllNotesText);
        Assert.Contains("fire oil", game.AllNotesText);
        long before = game.NotesStamp;
        game.Journal.Add(new JournalEntry { Text = "more" });
        Assert.NotEqual(before, game.NotesStamp);
    }

    [Fact]
    public void NotesStamp_Changes_WhenTheNoteIsEmptied_UnderANewerEntry()
    {
        // The newest date is the entry's either way, and the count is the same: the emptied note must still show.
        var game = new GameEntry
        {
            Notes = "Mods",
            NotesEditedUtc = DateTime.UtcNow.AddDays(-6),
            Journal = [new() { Text = "fire oil", CreatedUtc = DateTime.UtcNow.AddDays(-2) }],
        };
        long before = game.NotesStamp;
        game.Notes = null;
        game.NotesEditedUtc = null;
        Assert.NotEqual(before, game.NotesStamp);
    }
}
