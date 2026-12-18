using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TrayTrigger.Services.Ask;
using TrayTrigger.ViewModels;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>
/// Smart Search's Show setting for a game's setting opens Edit Game on the tab that holds it, with that setting outlined.
/// DLSS Override, Run as administrator and Close the launcher once opened Edit Game with no setting named, so they landed
/// on Identity &amp; Library; HDR named Display though it is on Performance; "edit ... artwork" landed on Identity.
/// </summary>
public class AskGameSettingLandingTests
{
    [Theory]
    [InlineData("dlss witcher", GameEditViewModel.EditField.DlssCard)]
    [InlineData("dlss on witcher", GameEditViewModel.EditField.DlssCard)]
    [InlineData("admin witcher", GameEditViewModel.EditField.RunAsAdmin)]
    [InlineData("closelauncher witcher", GameEditViewModel.EditField.CloseLauncher)]
    [InlineData("hdr witcher", GameEditViewModel.EditField.Hdr)]
    [InlineData("hdr on witcher", GameEditViewModel.EditField.Hdr)]
    [InlineData("autohdr witcher", GameEditViewModel.EditField.AutoHdr)]
    [InlineData("cores witcher", GameEditViewModel.EditField.CpuCores)]
    [InlineData("profile witcher", GameEditViewModel.EditField.ProfileCard)]
    [InlineData("is witcher hidden", GameEditViewModel.EditField.Hidden)]
    [InlineData("edit witcher", GameEditViewModel.EditField.IdentityCard)]
    [InlineData("edit witcher artwork", GameEditViewModel.EditField.ArtworkCard)]
    [InlineData("edit witcher launch", GameEditViewModel.EditField.RunOptionsCard)]
    [InlineData("edit witcher profile", GameEditViewModel.EditField.ProfileCard)]
    [InlineData("edit witcher display", GameEditViewModel.EditField.DisplayCard)]
    [InlineData("edit witcher sound", GameEditViewModel.EditField.SoundOutput)]
    [InlineData("edit witcher scripts", GameEditViewModel.EditField.ScriptsCard)]
    [InlineData("witcher display", GameEditViewModel.EditField.DisplayCard)]
    [InlineData("witcher microphone", GameEditViewModel.EditField.SoundOutput)]
    [InlineData("witcher scripts", GameEditViewModel.EditField.ScriptsCard)]
    [InlineData("witcher arguments", GameEditViewModel.EditField.RunOptionsCard)]
    [InlineData("witcher opens on the wrong monitor", GameEditViewModel.EditField.Monitor)]
    [InlineData("witcher looks washed out", GameEditViewModel.EditField.Hdr)]
    [InlineData("witcher launchdirectly", GameEditViewModel.EditField.HowItStartsCard)]
    [InlineData("witcher mouse leaves the game", GameEditViewModel.EditField.KeepMouse)]
    [InlineData("witcher sound comes out of my tv", GameEditViewModel.EditField.SoundOutput)]
    [InlineData("witcher steam badge", GameEditViewModel.EditField.SteamBadge)]
    [InlineData("witcher launch through the steam client", GameEditViewModel.EditField.SteamClient)]
    [InlineData("witcher main display", GameEditViewModel.EditField.MainDisplay)]
    [InlineData("witcher run scripts hidden", GameEditViewModel.EditField.ScriptOptionsCard)]
    [InlineData("witcher wait for the pre-launch script", GameEditViewModel.EditField.ScriptOptionsCard)]
    public void ShowSetting_LandsOnTheSetting(string typed, GameEditViewModel.EditField expected)
    {
        var sections = EditsFrom(typed);
        Assert.True(sections.Count > 0, $"\"{typed}\": no reply opened Edit Game");
        Assert.Equal(expected, GameEditViewModel.LandingFor(sections[0]));
    }

    /// <summary>Every reply to the examples and the rules test's questions that opens Edit Game names a setting it lands on.</summary>
    [Fact]
    public void EveryEditGameReply_NamesASetting()
    {
        var questions = AskReplyRulesTests.Cases().Select(c => (string)c[0])
            .Concat(["dlss witcher", "admin witcher", "closelauncher witcher", "autohdr witcher", "is witcher hidden", "edit witcher artwork"]);
        foreach (var typed in questions)
            foreach (var section in EditsFrom(typed))
                Assert.True(GameEditViewModel.LandingFor(section) != null, $"\"{typed}\" opens Edit Game at \"{section}\", which names no setting");
    }

    [Fact]
    public void NoReply_OpensEditGame_WithoutASetting()
    {
        foreach (var file in Directory.GetFiles(Path.Combine(SourceTree.Root, "Services", "Ask"), "*.cs"))
            Assert.DoesNotMatch(@"EditGame\(\w+\)", File.ReadAllText(file));
    }

    /// <summary>Each setting a link can land on is named in the panel, as the field (a card) or the field's row.</summary>
    [Fact]
    public void EveryLanding_IsNamedInThePanel()
    {
        string panel = File.ReadAllText(Path.Combine(SourceTree.Root, "Views", "GameEditPanel.xaml"));
        string code = File.ReadAllText(Path.Combine(SourceTree.Root, "Views", "GameEditPanel.xaml.cs"));
        string[] keys = ["identity", "hidden", "artwork", "howitstarts", "closelauncher", "launch", "admin", "hotkey", "performance",
            "cores", "hdr", "autohdr", "dlss", "display", "monitor", "mouse", "sound", "scripts"];
        foreach (var key in keys)
        {
            var field = GameEditViewModel.LandingFor(key)!.Value;
            var target = Regex.Match(code, $@"EditField\.{field} => (\w+),");
            Assert.True(target.Success, $"{field} has no target in GameEditPanel.TargetOf");
            Assert.Contains($"x:Name=\"{target.Groups[1].Value}\"", panel);
        }
    }

    /// <summary>
    /// The sections Edit Game was opened at by the first results for <paramref name="typed"/>: a result that opens it itself
    /// (Edit Game, a game's Display settings), and a reply's Show setting, after the change for one that confirms first.
    /// </summary>
    private static System.Collections.Generic.List<string> EditsFrom(string typed)
    {
        var host = new FakeAskHost(runningId: "w3");
        var engine = new AskEngine(host);
        engine.Context.Running = host.Game("w3");
        var found = new System.Collections.Generic.List<string>();
        foreach (var item in engine.Ask(typed + " ", includeFind: false).Take(3))
        {
            int before = host.Done.Count;
            var reply = item.Preview?.Invoke();
            if (reply?.OpenRun == null) reply = item.Run?.Invoke();
            reply?.OpenRun?.Invoke();
            found.AddRange(host.Done.Skip(before).Where(d => d.StartsWith("edit:", StringComparison.Ordinal)).Select(d => d.Split(':')[2]));
        }
        return found;
    }
}
