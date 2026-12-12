using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TrayTrigger.Services;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// While a game runs TrayTrigger lets go of its pictures while none of the Library can be seen, and runs in efficiency
/// mode while it isn't in front; the last game's end puts everything back.
/// </summary>
public class WhilePlayingTests
{
    private sealed class Rig
    {
        public bool InFront;
        public bool InView;
        public bool Refuses;
        public int Releases, Restores;
        public readonly List<bool> Efficiency = new();
        public readonly WhilePlaying Playing;

        public Rig()
        {
            Playing = new WhilePlaying(
                () => { Releases++; return (3, 30L * 1024 * 1024); },
                () => { Restores++; return Task.CompletedTask; },
                on => { Efficiency.Add(on); return !Refuses; },
                () => InFront,
                () => InView);
        }

        /// <summary>Tabbed to: in front, and looked at once the switch is complete.</summary>
        public void TabTo() { InFront = InView = true; Playing.CameToFront(); Playing.Look(); }

        /// <summary>Another window takes the front; the Library can still be seen, or not.</summary>
        public void Leave(bool stillInView) { InFront = false; InView = stillInView; Playing.WentBehind(); }

        public bool Efficient => Efficiency.Count > 0 && Efficiency[^1];
    }

    [Fact]
    public void GameStarts_Behind_LetsGoAndRunsEfficiently_UntilItEnds()
    {
        var rig = new Rig();
        object game = new();
        rig.Playing.GameStarted(game);
        Assert.Equal(1, rig.Releases);
        Assert.True(rig.Efficient);

        rig.Playing.SessionEnded(game);
        Assert.False(rig.Efficient);
        Assert.Equal(1, rig.Restores);
        Assert.False(rig.Playing.IsPlaying);
    }

    [Fact]
    public void TabbedTo_RunsAsUsualWithPictures_AndEachTimeItGoesBehindLetsGoAgain()
    {
        var rig = new Rig();
        object game = new();
        rig.Playing.GameStarted(game);

        rig.TabTo();
        Assert.False(rig.Efficient);
        Assert.Equal(1, rig.Restores);

        rig.Leave(stillInView: false);
        Assert.True(rig.Efficient);
        rig.Playing.Look();
        Assert.Equal(2, rig.Releases); // tabbed back into the game: its memory again

        rig.Playing.Look();            // already let go of: not again
        Assert.Equal(2, rig.Releases);

        rig.TabTo();
        rig.Leave(stillInView: false);
        rig.Playing.Look();
        Assert.Equal(2, rig.Restores);
        Assert.Equal(3, rig.Releases);

        rig.Playing.SessionEnded(game);
        Assert.Equal(3, rig.Restores);
        Assert.False(rig.Efficient);
    }

    [Fact]
    public void StillInView_ItKeepsItsPictures_UntilTheGameCoversIt()
    {
        var rig = new Rig();
        rig.Playing.GameStarted(new object());
        rig.TabTo();

        // Another program beside it, the taskbar, or the game on another screen: its posters are in view.
        rig.Leave(stillInView: true);
        Assert.True(rig.Efficient);
        rig.Playing.Look();
        rig.Playing.Look();
        Assert.Equal(1, rig.Releases);

        // Then the game covers it. Nothing tells TrayTrigger, which had already lost the focus: the next look finds it.
        rig.InView = false;
        rig.Playing.Look();
        Assert.Equal(2, rig.Releases);

        // Uncovered again, on a second screen, without being clicked.
        rig.InView = true;
        rig.Playing.Look();
        Assert.Equal(2, rig.Restores);
        Assert.True(rig.Efficient);
    }

    [Fact]
    public void GoingBehind_LetsGoOfNothingUntilTheNextLook()
    {
        // Alt+Tab and back, or a glance at Start: the pictures are still there.
        var rig = new Rig();
        rig.Playing.GameStarted(new object());
        rig.TabTo();
        rig.Leave(stillInView: false);
        rig.TabTo();
        Assert.Equal(1, rig.Releases);
        Assert.Equal(1, rig.Restores);
    }

    [Fact]
    public void TheTrayMenuOverTheGame_ReadsNoPicturesBack()
    {
        // The menu makes TrayTrigger the active program with no window showing.
        var rig = new Rig();
        rig.Playing.GameStarted(new object());
        rig.Playing.CameToFront();
        rig.Playing.Look();
        Assert.False(rig.Efficient);
        Assert.Equal(0, rig.Restores);

        rig.Playing.WentBehind();
        rig.Playing.Look();
        Assert.True(rig.Efficient);
        Assert.Equal(1, rig.Releases);
    }

    [Fact]
    public void GameStartsWithTheLibraryInView_BehindTheLauncher_KeepsItsPictures()
    {
        var rig = new Rig { InView = true };
        rig.Playing.GameStarted(new object());
        Assert.True(rig.Efficient);
        Assert.Equal(0, rig.Releases);

        rig.InView = false;
        rig.Playing.Look();
        Assert.Equal(1, rig.Releases);
    }

    [Fact]
    public void GameStartsWithTrayTriggerInFront_LetsGoWhenItFirstGoesBehind()
    {
        var rig = new Rig { InFront = true, InView = true };
        object game = new();
        rig.Playing.GameStarted(game);
        Assert.Equal(0, rig.Releases);
        Assert.Empty(rig.Efficiency);

        rig.Leave(stillInView: false);
        rig.Playing.Look();
        Assert.Equal(1, rig.Releases);
        Assert.True(rig.Efficient);
    }

    [Fact]
    public void TwoGames_TheLastOneToEndPutsItBack()
    {
        var rig = new Rig();
        object first = new(), second = new();
        rig.Playing.GameStarted(first);
        rig.Playing.GameStarted(second);
        Assert.Equal(1, rig.Releases);

        rig.Playing.SessionEnded(first);
        Assert.True(rig.Efficient);
        Assert.Equal(0, rig.Restores);

        rig.Playing.SessionEnded(second);
        Assert.False(rig.Efficient);
        Assert.Equal(1, rig.Restores);
    }

    [Fact]
    public void NoGame_WindowSwitchingChangesNothing_AndAnUnstartedSessionEndingIsIgnored()
    {
        var rig = new Rig();
        rig.Playing.CameToFront();
        rig.Playing.WentBehind();
        rig.Playing.Look();
        rig.Playing.SessionEnded(new object()); // a launch that never reached its game
        Assert.Empty(rig.Efficiency);
        Assert.Equal(0, rig.Releases + rig.Restores);
    }

    [Fact]
    public void EfficiencyMode_KeepsTimerRequestsHonoured_AndLeavesPriorityAlone()
    {
        string source = Read(@"Services\WhilePlaying.cs");
        Assert.Contains("ExecutionSpeed | IgnoreTimerResolution, ExecutionSpeed", source);
        Assert.DoesNotContain("PriorityClass", source);
    }

    [Fact]
    public void FullScreenLibraryReturnsAfterThePictures()
    {
        string app = Read("App.xaml.cs");
        Assert.Contains("await Task.WhenAny(_whilePlaying.Restored", app);
        // The end handler that starts the pictures coming back is subscribed first, so its item is always queued
        // before the return's: an idle window thread could otherwise run the return first, before Restored is set.
        int ends = app.IndexOf("_whilePlaying.SessionEnded(s);", StringComparison.Ordinal);
        int returns = app.IndexOf("SessionEnded += _ => Dispatcher.BeginInvoke(ReturnAfterPicturesAsync", StringComparison.Ordinal);
        Assert.True(ends > 0 && returns > ends);
        Assert.Equal(1, app.Split("ReturnAfterPicturesAsync, System.Windows.Threading.DispatcherPriority.Background").Length - 1);
        // The banner is part of what the return waits for.
        Assert.Contains(".Append(banner)", app);
    }

    [Fact]
    public void TheApp_LooksAtWhatCanBeSeen_OnlyWhileAGameRuns()
    {
        string app = Read("App.xaml.cs");
        // In view: the main window is the top one somewhere, whichever window is in front and on whichever screen.
        Assert.Contains("WindowFromPoint(new System.Drawing.Point(x, y)) == handle", app);
        Assert.DoesNotContain("MonitorFromWindow", app);
        // The look runs from the game's start to the last one's end, and not in between.
        Assert.Equal(2, app.Split("look.IsEnabled = _whilePlaying.IsPlaying;").Length - 1);
        Assert.Contains("look.Tick += (_, _) => _whilePlaying.Look();", app);
        // At once when TrayTrigger comes to the front, once Windows has finished the switch, and when its window is
        // opened from the tray menu, which had already made it the active program.
        Assert.Contains("Dispatcher.BeginInvoke(_whilePlaying.Look);", app);
        Assert.Contains("_whilePlaying?.Look();", app);
    }

    [Fact]
    public void WindowsRefusingEfficiencyMode_IsNotLoggedAsOn()
    {
        var rig = new Rig { Refuses = true };
        rig.Playing.GameStarted(new object());
        Assert.Equal(new[] { true }, rig.Efficiency); // asked for once, and not asked again while it stands
        string source = Read(@"Services\WhilePlaying.cs");
        Assert.Contains("Windows refused efficiency mode for TrayTrigger", source);
    }
}
