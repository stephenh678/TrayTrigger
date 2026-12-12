using System.Text.RegularExpressions;
using System.IO;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>Fullscreen mode's hints, its Power menu, and which controller a press came from.</summary>
public class CouchBarTests
{
    private static string[] Labels(IEnumerable<CouchHint> hints) => hints.Select(h => h.Label).ToArray();

    // ---- The hints ----------------------------------------------------------------------------------

    [Fact]
    public void AController_OnTheGames_ShowsTabsSearchPlayDetailsTheGameMenu_AndHowToLeave() =>
        Assert.Equal(["Tabs", "Search", "Play", "Details", "Game menu", "Desktop mode"],
            Labels(CouchHints.For(CouchInput.Controller, PadKind.Xbox, CouchContext.Games)));

    [Theory]
    [InlineData(PadKind.Xbox, CouchContext.Games, "View")]
    [InlineData(PadKind.Xbox, CouchContext.Tools, "View")]
    [InlineData(PadKind.PlayStation, CouchContext.Games, "Create")]
    [InlineData(PadKind.PlayStation, CouchContext.Tools, "Create")]
    public void TheWayBackToDesktopMode_IsNamedAsTheControllerNamesIt(PadKind kind, CouchContext context, string button)
    {
        var leave = CouchHints.For(CouchInput.Controller, kind, context)[^1];
        Assert.Equal("Desktop mode", leave.Label);
        Assert.Equal([button], leave.Glyphs);
        Assert.Contains(CouchHints.Legend(kind), h => h.Glyphs.SequenceEqual([button]));
    }

    [Fact]
    public void AController_InTheBarAndInAMenu_ShowsSelectAndBack()
    {
        Assert.Equal(["Tabs", "Select", "Back to games"], Labels(CouchHints.For(CouchInput.Controller, PadKind.Xbox, CouchContext.TopBar)));
        Assert.Equal(["Select", "Close"], Labels(CouchHints.For(CouchInput.Controller, PadKind.Xbox, CouchContext.Menu)));
    }

    /// <summary>Beside Tabs, on the games and in the bar; not where there are none, on the Apps tab (Tools) or in a menu.</summary>
    [Theory]
    [InlineData(CouchInput.Controller, PadKind.Xbox, "LT RT")]
    [InlineData(CouchInput.Controller, PadKind.PlayStation, "L2 R2")]
    [InlineData(CouchInput.Keyboard, PadKind.Xbox, "Ctrl PgDn")]
    public void Collections_ShowWhatStepsThroughThem_OnlyWhereThereAreSome(CouchInput input, PadKind kind, string buttons)
    {
        foreach (var context in new[] { CouchContext.Games, CouchContext.TopBar })
        {
            var hints = CouchHints.For(input, kind, context, collections: true);
            Assert.Equal("Tabs", hints[0].Label);
            Assert.Equal("Collections", hints[1].Label);
            Assert.Equal(buttons, string.Join(' ', hints[1].Glyphs));
            Assert.DoesNotContain("Collections", Labels(CouchHints.For(input, kind, context)));
        }
        foreach (var context in new[] { CouchContext.Tools, CouchContext.Menu, CouchContext.Typing })
            Assert.DoesNotContain("Collections", Labels(CouchHints.For(input, kind, context, collections: true)));
    }

    [Fact]
    public void AKeyboard_ShowsKeys_AndHowToLeave()
    {
        var games = CouchHints.For(CouchInput.Keyboard, PadKind.Xbox, CouchContext.Games);
        Assert.Equal(["Tabs", "Search", "Play", "Details", "Desktop mode"], Labels(games));
        Assert.Equal(["Ctrl", "Tab"], games[0].Glyphs);
        Assert.Equal(["Ctrl", "F"], games[1].Glyphs);
        Assert.Equal(["Esc"], games[^1].Glyphs);
        Assert.All(games, h => Assert.Equal(CouchGlyphShape.Cap, h.Shape));
        Assert.Equal(["Select", "Close"], Labels(CouchHints.For(CouchInput.Keyboard, PadKind.Xbox, CouchContext.Menu)));
    }

    [Theory]
    [InlineData(CouchContext.Games)]
    [InlineData(CouchContext.TopBar)]
    [InlineData(CouchContext.Tools)]
    public void Esc_SaysBack_WhileThereIsSomethingToClose(CouchContext context)
    {
        Assert.Equal("Desktop mode", CouchHints.For(CouchInput.Keyboard, PadKind.Xbox, context)[^1].Label);
        var back = CouchHints.For(CouchInput.Keyboard, PadKind.Xbox, context, escapeGoesBack: true)[^1];
        Assert.Equal("Back", back.Label);
        Assert.Equal(["Esc"], back.Glyphs);

        // The bar follows it with focus where it was: a search typed, then cleared.
        var bar = new CouchBarViewModel(withClock: false) { IsActive = true };
        bar.SetContext(context, escapeGoesBack: true);
        Assert.Equal("Back", bar.Hints[^1].Label);
        bar.SetContext(context, escapeGoesBack: false);
        Assert.Equal("Desktop mode", bar.Hints[^1].Label);
    }

    [Theory]
    [InlineData(CouchContext.Games)]
    [InlineData(CouchContext.TopBar)]
    [InlineData(CouchContext.Menu)]
    public void TheMouse_ShowsNoHints(CouchContext context) =>
        Assert.Empty(CouchHints.For(CouchInput.None, PadKind.Xbox, context));

    [Fact]
    public void Xbox_ShowsLetters_AndPlayStation_ShowsShapes()
    {
        var xbox = CouchHints.For(CouchInput.Controller, PadKind.Xbox, CouchContext.Games).Single(h => h.Label == "Play");
        var ps = CouchHints.For(CouchInput.Controller, PadKind.PlayStation, CouchContext.Games).Single(h => h.Label == "Play");
        Assert.Equal(["X"], xbox.Glyphs);
        Assert.Equal("BrushPadXboxX", xbox.Fill);
        Assert.Equal(["□"], ps.Glyphs);
        Assert.Equal("BrushPadPlayStation", ps.Fill);
        Assert.Equal(CouchGlyphShape.Round, ps.Shape);
        Assert.Equal(("L1", "R1"), CouchHints.ShoulderNames(PadKind.PlayStation));
        Assert.Equal(("LB", "RB"), CouchHints.ShoulderNames(PadKind.Xbox));
        Assert.Equal(("L2", "R2"), CouchHints.TriggerNames(PadKind.PlayStation));
        Assert.Equal(("LT", "RT"), CouchHints.TriggerNames(PadKind.Xbox));
    }

    [Fact]
    public void PlayStationShapes_AreDrawn_AndReadOutByName()
    {
        var hints = CouchHints.For(CouchInput.Controller, PadKind.PlayStation, CouchContext.Games).Select(CouchBarViewModel.ToItem).ToList();
        var search = hints.Single(h => h.Label == "Search");
        Assert.NotNull(search.Mark);
        Assert.False(search.IsLetter);
        Assert.Equal("Triangle: Search", search.Spoken);

        var xbox = CouchBarViewModel.ToItem(CouchHints.For(CouchInput.Controller, PadKind.Xbox, CouchContext.Games).Single(h => h.Label == "Search"));
        Assert.Null(xbox.Mark);
        Assert.True(xbox.IsLetter);
        Assert.Equal("Y: Search", xbox.Spoken);
    }

    [Theory]
    [InlineData(PadKind.Xbox)]
    [InlineData(PadKind.PlayStation)]
    public void TheLegend_NamesEveryFaceButton(PadKind kind)
    {
        var labels = Labels(CouchHints.Legend(kind));
        foreach (var label in new[] { "Search", "Play", "Back" })
            Assert.Contains(labels, l => l.Contains(label, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EveryBrushAHintNames_IsInTheColorsFile()
    {
        var colors = File.ReadAllText(Path.Combine(RepoRoot(), "Resources", "Colors.xaml"));
        var keys = new[] { PadKind.Xbox, PadKind.PlayStation }
            .SelectMany(k => CouchHints.Legend(k).Concat(CouchHints.For(CouchInput.Controller, k, CouchContext.Games)))
            .SelectMany(h => new[] { h.Fill, h.Ink }).OfType<string>().Distinct();
        Assert.All(keys, k => Assert.Contains($"x:Key=\"{k}\"", colors));
    }

    // ---- What was used last -------------------------------------------------------------------------

    [Theory]
    [InlineData(System.Windows.Input.Key.A, true)]
    [InlineData(System.Windows.Input.Key.Escape, true)]
    [InlineData(System.Windows.Input.Key.LeftShift, true)]
    [InlineData(System.Windows.Input.Key.OemComma, true)]
    [InlineData(System.Windows.Input.Key.VolumeUp, false)]
    [InlineData(System.Windows.Input.Key.VolumeDown, false)]
    [InlineData(System.Windows.Input.Key.VolumeMute, false)]
    [InlineData(System.Windows.Input.Key.MediaPlayPause, false)]
    [InlineData(System.Windows.Input.Key.BrowserBack, false)]
    [InlineData(System.Windows.Input.Key.LaunchApplication2, false)]
    [InlineData(System.Windows.Input.Key.Sleep, false)]
    public void AVolumeOrMediaButton_IsNotAKeyboardBeingUsed(System.Windows.Input.Key key, bool keyboard) =>
        Assert.Equal(keyboard, TrayTrigger.MainWindow.IsKeyboardKey(key));

    [Fact]
    public void TheHints_FollowTheLastInput()
    {
        var bar = new CouchBarViewModel(withClock: false) { IsActive = true };
        Assert.True(bar.ShowHints); // nothing used yet: the keys
        Assert.Equal("Search", bar.Hints[1].Label);

        bar.NoteController(PadKind.PlayStation);
        Assert.True(bar.ShowHints);
        Assert.True(bar.ShowShoulders);
        Assert.Equal("L1", bar.LeftShoulder);
        Assert.Equal("R2", bar.RightTrigger);

        bar.NoteKeyboard();
        Assert.True(bar.ShowHints);
        Assert.False(bar.ShowShoulders);
        Assert.Equal("Search", bar.Hints[1].Label);

        // The mouse keeps the last hints, so the row never comes and goes and the page above it doesn't move.
        bar.NotePointer();
        Assert.True(bar.ShowHints);
        Assert.Equal("Search", bar.Hints[1].Label);
        bar.NoteController(PadKind.Xbox);
        bar.NotePointer();
        Assert.Equal("LB RB", string.Join(' ', bar.Hints[0].Glyphs));
    }

    [Fact]
    public void TheContext_ChangesTheHints_AndNothingShowsOutsideFullScreen()
    {
        var bar = new CouchBarViewModel(withClock: false) { IsActive = true };
        bar.NoteController(PadKind.Xbox);
        bar.SetContext(CouchContext.Menu);
        Assert.Equal(["Select", "Close"], bar.Hints.Select(h => h.Label));

        bar.IsActive = false;
        Assert.False(bar.ShowHints);
        Assert.False(bar.ShowShoulders);
    }

    // ---- Power ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestartAndShutDown_AskFirst(bool yes)
    {
        var ran = new List<PowerAction>();
        var before = PowerActions.Run;
        PowerActions.Run = ran.Add;
        try
        {
            var host = new FakeDialogHost { Answer = (_, _) => yes };
            using var _ = DialogHost.Use(host);
            var bar = new CouchBarViewModel(withClock: false);
            bar.RestartCommand.Execute(null);
            bar.ShutDownCommand.Execute(null);
            Assert.Equal(["Restart", "Shut Down"], host.Asked.Select(a => a.Title));
            Assert.Equal(yes ? [PowerAction.Restart, PowerAction.ShutDown] : [], ran);
        }
        finally { PowerActions.Run = before; }
    }

    [Fact]
    public void Sleep_DoesNotAsk()
    {
        var ran = new List<PowerAction>();
        var before = PowerActions.Run;
        PowerActions.Run = ran.Add;
        try
        {
            var host = new FakeDialogHost();
            using var _ = DialogHost.Use(host);
            new CouchBarViewModel(withClock: false).SleepCommand.Execute(null);
            Assert.Empty(host.Asked);
            Assert.Equal([PowerAction.Sleep], ran);
        }
        finally { PowerActions.Run = before; }
    }

    // ---- Which controller -----------------------------------------------------------------------------

    [Fact]
    public void APress_SaysWhichControllerItCameFrom()
    {
        PadState? xbox = new PadState(0, 0, 0), ps = new PadState(0, 0, 0);
        var used = new List<PadKind>();
        var read = GamepadNavigator.Combine(() => xbox, () => ps, used.Add);

        read();
        Assert.Empty(used); // nothing held

        ps = new PadState(XInputReader.A, 0, 0);
        read();
        xbox = new PadState(XInputReader.B, 0, 0);
        ps = null;
        read();
        Assert.Equal([PadKind.PlayStation, PadKind.Xbox], used);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TrayTrigger.csproj"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("TrayTrigger.csproj");
    }

    // ---- The hover look under a resting pointer -------------------------------------------------------

    [Fact]
    public void AfterAControllerPressOrAKey_ACardUnderThePointer_DoesNotLookPointedAt()
    {
        var bar = new CouchBarViewModel(withClock: false);
        bar.NoteController(PadKind.Xbox);
        Assert.True(bar.ShowsPointerLook);   // Desktop mode: as it always was
        bar.IsActive = true;
        Assert.False(bar.ShowsPointerLook);
        bar.NotePointer();
        Assert.True(bar.ShowsPointerLook);   // the mouse moved: pointing shows again
        bar.NoteKeyboard();
        Assert.False(bar.ShowsPointerLook);
    }

    [Theory]
    [InlineData(true, true, false, false, true)]    // pointed at, pointer used last
    [InlineData(true, false, false, false, false)]  // pointed at, controller used last: not in use
    [InlineData(true, false, true, false, true)]    // ...but focused
    [InlineData(false, true, false, true, true)]    // its menu is open
    [InlineData(false, true, false, false, false)]
    public void ACardInUse_IsPointedAtWhileThePointerIsInUse_OrFocused(bool over, bool pointer, bool focused, bool menu, bool expected) =>
        Assert.Equal(expected, new TrayTrigger.Converters.PointedAtConverter().Convert([over, pointer, focused, menu], typeof(bool), null, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void EveryCardHoverLook_WaitsForThePointer()
    {
        // The card templates' IsMouseOver triggers all go with ShowsPointerLook (or PointedAtConverter), so none is left
        // to light a card under a resting pointer while the controller moves on.
        string xaml = File.ReadAllText(Path.Combine(SourceTree.Root, "Views", "LibraryView.xaml"));
        Assert.DoesNotContain("<DataTrigger Binding=\"{Binding IsMouseOver, ElementName=CardBorder}\"", xaml);
        // Each use of a card's IsMouseOver (a trigger condition or a binding) has the flag beside it.
        int overs = Regex.Matches(xaml, @"\{Binding IsMouseOver, ElementName=CardBorder\}|<Binding Path=""IsMouseOver"" ElementName=""CardBorder""/>").Count;
        Assert.True(overs >= 8);
        Assert.Equal(overs, Regex.Matches(xaml, "ShowsPointerLook").Count);
    }
}
