using System.Diagnostics;
using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>
/// A game installed with Easy Anti-Cheat's starter (start_protected_game.exe) as the program to run. The starter closes
/// once the game's window is up; the session must go on with the game. Both are copies of ping.exe.
/// </summary>
public class AntiCheatStarterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerStarter", Guid.NewGuid().ToString("N"));
    private readonly string _starter;
    private readonly string _gameExe;
    private readonly List<Process> _started = [];

    public AntiCheatStarterTests()
    {
        string bin = Path.Combine(_root, "game", "Bin");
        Directory.CreateDirectory(bin);
        string ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");
        _starter = Path.Combine(_root, "game", "start_protected_game.exe");
        _gameExe = Path.Combine(bin, "TTProtected.exe");
        File.Copy(ping, _starter);
        File.Copy(ping, _gameExe);
    }

    public void Dispose()
    {
        foreach (var process in _started)
        {
            try { process.Kill(); process.WaitForExit(2000); } catch { }
            process.Dispose();
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private Process Run(string exe, int seconds)
    {
        var process = Process.Start(new ProcessStartInfo(exe, $"-n {seconds + 1} 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        _started.Add(process);
        return process;
    }

    private static bool WaitFor(Func<bool> condition, int seconds)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) return false;
            Thread.Sleep(50);
        }
        return true;
    }

    [Fact]
    public void OnlyTheGameIsFound_WhileTheStarterStillRuns()
    {
        string folder = ProcessPathResolver.NormalizeDirectory(Path.Combine(_root, "game"));
        Run(_starter, 20);
        Assert.Empty(ProcessPathResolver.FindProcessesUnderDirectory(folder));

        var game = Run(_gameExe, 20);
        var found = Assert.Single(ProcessPathResolver.FindProcessesUnderDirectory(folder));
        Assert.Equal(game.Id, found.Pid);
    }

    [Fact]
    public void StartedDirectly_TheSessionFollowsTheGame_PastTheStartersEnd_AndEndsWithTheGame()
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        var launcher = new ProcessLauncherService(
            storage, new PerformanceProfileService(storage), new GameScriptService(),
            new SteamScannerService(), new GogScannerService(), new EaScannerService(),
            new EpicScannerService(), new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService());
        // 17 s: past the time in which any program that exits is taken for a launcher stub.
        var entry = new GameEntry { Name = "Protected", ExecutablePath = _starter, Arguments = "-n 18 127.0.0.1" };
        try
        {
            Assert.True(launcher.LaunchGame(entry, out _, out _, withoutChanges: true));
            var game = Run(_gameExe, 60);
            var session = Assert.Single(launcher.GetActiveSessions());

            Assert.True(WaitFor(() => SessionPid(session) == game.Id, 40), "the session never moved to the game");
            Assert.True(launcher.IsGamePlaying(entry.Id));

            game.Kill();
            Assert.True(WaitFor(() => !launcher.IsSessionActive(entry.Id), 10), "the session outlived the game");
        }
        finally
        {
            launcher.EndSessionNow(entry.Id, forceCloseGame: true);
        }
    }

    private static int? SessionPid(ActiveGameSession session)
    {
        try { return session.Process?.Id; } catch (InvalidOperationException) { return null; }
    }
}
