using System.IO;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// UX-11: the undo window is 10 seconds and pauses while the toast is held, and removing a scan
/// location or an ignored game / folder in Settings, or a tool, can be undone the same way.
/// </summary>
public class UndoWindowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));
    private static readonly DateTime T0 = new(2026, 9, 19, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void Window_IsTenSeconds()
    {
        var countdown = new UndoCountdown();
        countdown.Start(T0);
        Assert.False(countdown.IsExpired(T0.AddSeconds(9.9)));
        Assert.True(countdown.IsExpired(T0.AddSeconds(10)));
    }

    [Fact]
    public void Holding_PausesTheWindow_AndLettingGoResumesWithWhatWasLeft()
    {
        var countdown = new UndoCountdown();
        countdown.Start(T0);
        countdown.Pause(T0.AddSeconds(4));
        Assert.True(countdown.IsPaused);
        Assert.False(countdown.IsExpired(T0.AddMinutes(5)));
        Assert.Equal(TimeSpan.FromSeconds(6), countdown.Remaining(T0.AddMinutes(5)));

        countdown.Resume(T0.AddMinutes(5));
        Assert.False(countdown.IsExpired(T0.AddMinutes(5).AddSeconds(5.9)));
        Assert.True(countdown.IsExpired(T0.AddMinutes(5).AddSeconds(6)));
    }

    [Fact]
    public void Stopped_NeverExpires()
    {
        var countdown = new UndoCountdown();
        countdown.Start(T0);
        countdown.Stop();
        Assert.False(countdown.IsExpired(T0.AddHours(1)));
    }

    private SettingsViewModel CreateSettings(AppSettings settings)
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        return new SettingsViewModel(settings, storage, new StartupManager(), new TrayPromotionService(), new SteamScannerService());
    }

    [Fact]
    public void RemovingAScanLocation_CanBeUndoneInPlace() => StaThread.Run(() =>
    {
        var settings = new AppSettings();
        settings.ScanLocations.Add(new ScanLocation { Path = @"D:\Games", Source = ScanLocationSource.Manual, IsEnabled = true });
        settings.ScanLocations.Add(new ScanLocation { Path = @"E:\More Games", Source = ScanLocationSource.Manual, IsEnabled = false });
        var vm = CreateSettings(settings);
        var row = vm.ScanLocations.Single(r => r.Path == @"D:\Games");

        vm.RemoveScanLocationCommand.Execute(row);
        Assert.DoesNotContain(settings.ScanLocations, l => l.Path == @"D:\Games");
        Assert.True(vm.IsUndoToastVisible);

        vm.UndoRemovalCommand.Execute(null);
        Assert.Equal(@"D:\Games", settings.ScanLocations[0].Path);
        Assert.Equal(2, settings.ScanLocations.Count);
        Assert.False(vm.IsUndoToastVisible);
    });

    [Fact]
    public void RemovingAnIgnoredEntry_CanBeUndone_AndASecondRemovalReplacesTheFirst() => StaThread.Run(() =>
    {
        var settings = new AppSettings();
        settings.IgnoredGamePaths.Add(new IgnoredGamePath { FolderPath = @"D:\Games\Mods", Name = "Mods" });
        settings.IgnoredGamePaths.Add(new IgnoredGamePath { Name = "Launcher Helper" });
        var vm = CreateSettings(settings);

        vm.RemoveIgnoredGamePathCommand.Execute(vm.IgnoredGamePaths.Single(r => r.Name == "Mods"));
        vm.RemoveIgnoredGamePathCommand.Execute(vm.IgnoredGamePaths.Single(r => r.Name == "Launcher Helper"));
        Assert.Empty(settings.IgnoredGamePaths);

        // Only the most recent removal is offered; the first stays removed.
        vm.UndoRemovalCommand.Execute(null);
        Assert.Equal(new[] { "Launcher Helper" }, settings.IgnoredGamePaths.Select(p => p.Name));

        // Undo with nothing pending does nothing.
        vm.UndoRemovalCommand.Execute(null);
        Assert.Single(settings.IgnoredGamePaths);
    });

    [Fact]
    public void Dismiss_EndsTheWindow_WithoutPuttingItBack() => StaThread.Run(() =>
    {
        var settings = new AppSettings();
        settings.IgnoredGamePaths.Add(new IgnoredGamePath { Name = "Tool" });
        var vm = CreateSettings(settings);

        vm.RemoveIgnoredGamePathCommand.Execute(vm.IgnoredGamePaths.Single());
        vm.DismissUndoToastCommand.Execute(null);
        vm.UndoRemovalCommand.Execute(null);

        Assert.Empty(settings.IgnoredGamePaths);
        Assert.False(vm.IsUndoToastVisible);
    });

    private (ToolsViewModel Tools, StorageService Storage) CreateTools(params string[] names)
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        var tools = new ToolsViewModel(storage, new IconExtractorService(storage), new ShortcutService(), new ToolLauncherService(), new XboxScannerService(), new AppSettings());
        tools.ReplaceToolsForCapture(names.Select(n => new ToolEntry { Name = n, TargetPath = $@"C:\Tools\{n}.exe" }).ToList());
        return (tools, storage);
    }

    [Fact]
    public void RemovingATool_CanBeUndoneInPlace_WithItsIcon() => WpfTestHost.Run(() =>
    {
        var (tools, storage) = CreateTools("Discord", "OBS", "Afterburner");
        var obs = tools.Tools.Single(c => c.Name == "OBS");
        int index = tools.Tools.IndexOf(obs);
        Directory.CreateDirectory(storage.IconsDirectory);
        string icon = Path.Combine(storage.IconsDirectory, $"{obs.Tool.Id}.png");
        File.WriteAllText(icon, "png");

        tools.Remove(obs);
        Assert.DoesNotContain(obs, tools.Tools);
        Assert.DoesNotContain(storage.LoadTools(), t => t.Name == "OBS");
        Assert.True(tools.IsUndoToastVisible);
        Assert.Equal("Removed \"OBS\"", tools.UndoToastMessage);
        Assert.False(File.Exists(icon));   // gone with the removal, held in memory: ending inside the window leaves none behind

        tools.UndoRemoveCommand.Execute(null);
        Assert.Same(obs, tools.Tools[index]);
        Assert.Contains(storage.LoadTools(), t => t.Name == "OBS");
        Assert.False(tools.IsUndoToastVisible);
        Assert.Equal("png", File.ReadAllText(icon));
    });

    [Fact]
    public void DismissingTheToolsToast_EndsTheWindow_SoUndoPutsNothingBack() => WpfTestHost.Run(() =>
    {
        var (tools, storage) = CreateTools("Discord", "OBS");
        var obs = tools.Tools.Single(c => c.Name == "OBS");
        Directory.CreateDirectory(storage.IconsDirectory);
        string icon = Path.Combine(storage.IconsDirectory, $"{obs.Tool.Id}.png");
        File.WriteAllText(icon, "png");

        tools.Remove(obs);
        tools.DismissUndoToastCommand.Execute(null);
        tools.UndoRemoveCommand.Execute(null);

        Assert.False(File.Exists(icon));
        Assert.DoesNotContain(obs, tools.Tools);
        Assert.False(tools.IsUndoToastVisible);
    });
}
