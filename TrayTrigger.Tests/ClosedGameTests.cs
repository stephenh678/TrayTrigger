using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>
/// A game that closes within seconds of starting may be a launcher stub, so its session goes on while the real game is
/// looked for. Meanwhile it isn't playing: no PLAYING badge, no playtime, not in the tray's "Playing", and Play starts
/// it again. The game is a copy of ping.exe in a folder of its own.
/// </summary>
public class ClosedGameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerClosed", Guid.NewGuid().ToString("N"));
    private readonly ProcessLauncherService _launcher;
    private readonly GameEntry _game;

    public ClosedGameTests()
    {
        string folder = Path.Combine(_root, "game");
        Directory.CreateDirectory(folder);
        string exe = Path.Combine(folder, "TTClosed" + Guid.NewGuid().ToString("N")[..8] + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
        _game = new GameEntry { Name = "Doom", ExecutablePath = exe, Arguments = "-n 2 127.0.0.1" };

        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        _launcher = new ProcessLauncherService(
            storage, new PerformanceProfileService(storage), new GameScriptService(),
            new SteamScannerService(), new GogScannerService(), new EaScannerService(),
            new EpicScannerService(), new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService());
    }

    public void Dispose()
    {
        _launcher.EndSessionNow(_game.Id, forceCloseGame: true);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static ActiveGameSession Started(string name, DateTime startedUtc) =>
        new(new GameEntry { Name = name }, LaunchRoute.DirectExe) { GameStarted = true, StartedAt = startedUtc.ToLocalTime() };

    private bool Launch() => _launcher.LaunchGame(_game, out _, out _, withoutChanges: true);

    private static bool WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) return false;
            Thread.Sleep(50);
        }
        return true;
    }

    [Fact]
    public void PlaytimeStopsWhenTheGameCloses()
    {
        var now = DateTime.UtcNow;
        var session = Started("Doom", now.AddSeconds(-46));
        session.ClosedAtUtc = now.AddSeconds(-34);

        Assert.Equal(12, Math.Round(session.PlayedTime(now).TotalSeconds));
    }

    [Fact]
    public void TheTrayNamesOnlyTheGameStillPlaying()
    {
        var now = DateTime.UtcNow;
        var closed = Started("Doom", now.AddMinutes(-1));
        closed.ClosedAtUtc = now;
        var playing = Started("Call of Duty", now);

        Assert.Equal("Playing Call of Duty · 0m", App.BuildTrayToolTipText([closed, playing], now.ToLocalTime()));
        Assert.Equal("TrayTrigger - Game Launcher", App.BuildTrayToolTipText([closed], now.ToLocalTime()));
    }

    [Fact]
    public void AGameItHandedOverTo_IsPlayingAgain()
    {
        var session = Started("Doom", DateTime.UtcNow);
        var closedAtEvent = new List<bool>();
        _launcher.SessionClosedChanged += s => closedAtEvent.Add(s.ClosedAtUtc != null);

        _launcher.SetGameClosed(session, true);
        _launcher.SetGameClosed(session, true);
        _launcher.MarkGameStarted(session, DateTime.Now);

        Assert.Equal([true, false], closedAtEvent);
        Assert.Null(session.ClosedAtUtc);
    }

    [Fact]
    public void ClosedSoonAfterStarting_ItIsNotPlaying_AndPlayStartsItAgain()
    {
        Assert.True(Launch());
        Assert.True(_launcher.IsGamePlaying(_game.Id));
        var first = Assert.Single(_launcher.GetActiveSessions());

        Assert.True(WaitFor(() => !_launcher.IsGamePlaying(_game.Id)));
        // The search for a program it handed over to goes on.
        Assert.True(_launcher.IsSessionActive(_game.Id));
        Assert.Equal(ProcessLauncherService.TrackedLaunch.None, _launcher.TrackedLaunchOf(_game.Id));

        Assert.True(Launch());
        Assert.True(_launcher.IsGamePlaying(_game.Id));
        Assert.NotSame(first, Assert.Single(_launcher.GetActiveSessions()));

        // Close Game on a game that has already closed ends what is left of its session.
        Assert.True(WaitFor(() => !_launcher.IsGamePlaying(_game.Id)));
        Assert.Equal(ProcessLauncherService.CloseGameResult.Closed, _launcher.CloseGameNow(_game.Id));
        Assert.False(_launcher.IsSessionActive(_game.Id));
    }
}
