using TrayTrigger.Models;
using TrayTrigger.Services;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>The Activity lines for adding, removing and changing tools (ToolChanges).</summary>
public class ToolChangesTests
{
    private static ToolEntry Tool(string name = "Discord") => new()
    {
        Name = name,
        TargetPath = @"C:\Apps\Discord\Discord.exe",
        Category = "Chat",
    };

    private static (string Text, string Detail)? Edit(ToolEntry tool, System.Action change, bool iconChanged = false)
    {
        var before = ToolChanges.Capture(tool);
        change();
        return ToolChanges.DescribeEdit(before, ToolChanges.Capture(tool), iconChanged);
    }

    [Fact]
    public void NothingChanged_RecordsNothing() => Assert.Null(Edit(Tool(), () => { }));

    [Fact]
    public void AFavorite_IsNotRecorded()
    {
        var tool = Tool();
        Assert.Null(Edit(tool, () => tool.IsFavorite = true));
    }

    [Fact]
    public void AnEdit_NamesWhatChanged_WithOldAndNewValues()
    {
        var tool = Tool();
        var edit = Edit(tool, () => { tool.RunAsAdmin = true; tool.Hotkey = "Ctrl+Alt+D"; });

        Assert.NotNull(edit);
        Assert.Equal("Discord (tool): run as administrator and hotkey changed", edit.Value.Text);
        Assert.Contains("Run as administrator: off -> on", edit.Value.Detail);
        Assert.Contains("Hotkey: — -> Ctrl+Alt+D", edit.Value.Detail);
    }

    [Fact]
    public void WithGames_ReadsAsTheChoice_AndItsCollections()
    {
        var tool = Tool();
        var edit = Edit(tool, () => { tool.CloseForGames = true; tool.ReopenAfterGames = true; tool.OnlyForCollections = ["Voice"]; });

        Assert.NotNull(edit);
        Assert.Contains("When I launch a game: do nothing -> close it", edit.Value.Detail);
        Assert.Contains("Open it again when the game exits: off -> on", edit.Value.Detail);
        Assert.Contains("Which games: every game -> only games in Voice", edit.Value.Detail);
    }

    [Fact]
    public void ARename_IsNamedByTheNewName()
    {
        var tool = Tool();
        var edit = Edit(tool, () => tool.Name = "Discord PTB");

        Assert.Equal("Discord PTB (tool): name changed", edit!.Value.Text);
        Assert.Contains("Name: Discord -> Discord PTB", edit.Value.Detail);
    }

    [Fact]
    public void ANewIcon_IsRecorded()
    {
        Assert.Equal("Discord (tool): icon changed", Edit(Tool(), () => { }, iconChanged: true)!.Value.Text);
    }

    [Fact]
    public void TheSameChangeToSeveralTools_IsOneEntry()
    {
        var a = Tool("Discord");
        var b = Tool("OBS Studio");
        var c = Tool("Vortex");
        c.Category = "Streaming";
        var edits = new[] { a, b, c }.Select(t => (Before: ToolChanges.Capture(t), Tool: t)).ToList();
        foreach (var t in new[] { a, b, c }) t.Category = "Streaming";

        var batch = ToolChanges.DescribeBatchEdit(edits.Select(e => (e.Before, ToolChanges.Capture(e.Tool))).ToList());

        // Vortex was already there, so only the two that moved are named.
        Assert.Equal("2 tools: category changed", batch!.Value.Text);
        Assert.Contains("Discord - Category: Chat -> Streaming", batch.Value.Detail);
        Assert.DoesNotContain("Vortex", batch.Value.Detail);
    }

    [Fact]
    public void Added_NamesTheTools_AndWhatEachOneStarts()
    {
        var (text, detail) = ToolChanges.DescribeAdded([Tool("Discord"), Tool("OBS Studio")]);
        Assert.Equal("Added Discord and OBS Studio to Tools", text);
        Assert.Contains(@"Discord - Program: C:\Apps\Discord\Discord.exe", detail);
    }

    [Fact]
    public void Removed_SaysTheProgramWasntTouched()
    {
        Assert.Equal("Discord was removed from Tools", ToolChanges.DescribeRemoved(["Discord"]).Text);
        var (text, detail) = ToolChanges.DescribeRemoved(["Discord", "OBS Studio"]);
        Assert.Equal("2 tools were removed from Tools", text);
        Assert.StartsWith("Discord, OBS Studio.", detail);
    }
}
