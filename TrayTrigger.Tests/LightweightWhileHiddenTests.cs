using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// What TrayTrigger leaves undone while nobody can see it: posters wait for the window after a start in the tray, tool
/// icons are read off the window's thread, and neither the controller nor the hardware figures are read behind a game.
/// </summary>
[Collection(InstallIndexCollection.Name)]
public sealed class LightweightWhileHiddenTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerHiddenTests", Guid.NewGuid().ToString("N"));

    public LightweightWhileHiddenTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Picture(string name, int width = 20, int height = 30)
    {
        string path = Path.Combine(_root, name + ".png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, new byte[width * height], width)));
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    private GameCardViewModel Card(string? cover) =>
        new(new GameEntry { Name = "Game", CoverImagePath = cover ?? string.Empty }, _ => { }, _ => { }, _ => { }, deferHeavyInit: true);

    [Fact]
    public async Task AHeldPoster_IsLeftOutOfTheStartupRead_AndReadWhenTheWindowOpens()
    {
        var card = Card(Picture("cover"));
        card.HoldCover();
        var (availability, icon, iconTime, cover, coverTime) = card.ComputeHeavyState(withCover: false);
        Assert.Null(cover);
        card.ApplyHeavyState(availability, icon, iconTime, cover, coverTime);
        card.RefreshProperties(); // a launch, or details arriving: still not read
        Assert.Null(card.CoverImage);

        var read = card.RestoreCoverAsync();
        Assert.Same(read, card.RestoreCoverAsync()); // the window opening and the game's look both ask: one read
        await read;
        Assert.NotNull(card.CoverImage);

        // The startup read finishing after the window opened doesn't take it away again.
        card.ApplyHeavyState(availability, icon, iconTime, null, coverTime);
        Assert.NotNull(card.CoverImage);
    }

    [Fact]
    public async Task APosterChosenWhileHeld_IsTheOneRead()
    {
        var card = Card(null);
        card.HoldCover();
        card.Game.CoverImagePath = Picture("found", 40, 60);
        card.ReloadCover();
        Assert.Null(card.CoverImage);

        await card.RestoreCoverAsync();
        Assert.Equal(40, card.CoverImage?.PixelWidth);
    }

    [Fact]
    public async Task AGameStartingBeforeTheWindowOpened_LeavesThePosterToBeRead()
    {
        var card = Card(Picture("cover"));
        card.HoldCover();
        Assert.False(card.ReleaseCover()); // nothing was held, so nothing is counted
        await card.RestoreCoverAsync();
        Assert.NotNull(card.CoverImage);
        Assert.True(card.ReleaseCover());
        Assert.Null(card.CoverImage);
    }

    [Fact]
    public void StartedInTheTray_ThePostersWaitForTheWindow()
    {
        string app = Read("App.xaml.cs");
        Assert.Contains("holdPosters: startMinimized && !isScreenshot", app);
        // Asked for as the window is opened, before it is built.
        int show = app.IndexOf("public void ShowMainWindow()", StringComparison.Ordinal);
        int posters = app.IndexOf("ShowPostersAsync()", show, StringComparison.Ordinal);
        Assert.True(posters > show && posters < app.IndexOf("new MainWindow(", show, StringComparison.Ordinal));
        // A game ending with the window never opened doesn't read them.
        Assert.Contains("if (_mainViewModel.Library.PostersHeld) return", app);
        string main = Read(@"ViewModels\MainViewModel.cs");
        Assert.True(main.IndexOf("Library.HoldPosters();", StringComparison.Ordinal) < main.IndexOf("Library.LoadLibrary();", StringComparison.Ordinal));
    }

    [Fact]
    public void AReadPicture_IsNotKeptInUse()
    {
        // Straight from the FileStream, the decoder reads through the file's handle and can hold on to it.
        string path = Picture("cover", 400, 600);
        var poster = IconExtractorService.LoadBitmapSafely(path, decodePixelWidth: 260, asPoster: true);
        Assert.NotNull(poster);
        using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) file.SetLength(0);
        GC.KeepAlive(poster);
    }

    [Fact]
    public async Task ToolIcons_AndMissingPrograms_AreFoundInTheBackground()
    {
        await WpfTestHost.RunAsync(async () =>
        {
            var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
            storage.SaveTools([
                new ToolEntry { Name = "Here", TargetPath = Picture("program"), IconPath = Picture("icon") },
                new ToolEntry { Name = "Gone", TargetPath = Path.Combine(_root, "gone.exe") }]);
            var vm = new ToolsViewModel(storage, new IconExtractorService(storage), new ShortcutService(), new ToolLauncherService(), new XboxScannerService(), new AppSettings());
            int loaded = 0;
            vm.IconsLoaded += () => loaded++;

            vm.Load();
            Assert.All(vm.Tools, t => Assert.False(t.HasIcon)); // shown at once, nothing read yet

            await vm.IconsLoad;
            Assert.Equal(1, loaded);
            Assert.True(vm.Tools.Single(t => t.Name == "Here").HasIcon);
            var gone = vm.Tools.Single(t => t.Name == "Gone");
            for (int wait = 0; wait < 100 && !gone.IsMissing; wait++) await Task.Delay(20);
            Assert.True(gone.IsMissing);
            Assert.False(vm.Tools.Single(t => t.Name == "Here").IsMissing);
        });
    }

    [Fact]
    public void AnIconChosenBeforeTheStartupReadFinished_Stays()
    {
        WpfTestHost.Run(() =>
        {
            var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
            var vm = new ToolsViewModel(storage, new IconExtractorService(storage), new ShortcutService(), new ToolLauncherService(), new XboxScannerService(), new AppSettings());
            var card = new ToolCardViewModel(new ToolEntry { Name = "Tool", IconPath = Picture("new") }, vm, readNow: false);
            card.Refresh();
            card.ApplyIcon(null);
            Assert.True(card.HasIcon);
        });
    }

    [Fact]
    public void TheControllerTimer_StopsBehindAnotherProgram_AndStartsWhenTrayTriggerIsBack()
    {
        string navigator = Read(@"Views\GamepadNavigator.cs");
        Assert.Contains("if (window == null && !_testRun && IsAnotherProgramInFront()) _timer.Stop();", navigator);
        Assert.Contains("app.Activated += (_, _) => Wake();", navigator);
        // Windows can count TrayTrigger as active all along (its tray menu was open): then a window taking the keyboard wakes it.
        Assert.Contains("Keyboard.GotKeyboardFocusEvent", navigator);
    }

    [Fact]
    public void HardwareFigures_AreReadOnlyWhileThePageCanBeSeen()
    {
        Assert.Contains("if (!WindowInView()) return;", Read(@"ViewModels\SystemViewModel.cs"));
        Assert.Contains("SystemVM.WindowInView = LibraryInView;", Read("App.xaml.cs"));
    }

    [Fact]
    public void TheSearchPages_AreLaidOutWhenTheSearchOpens_NotAtStartup()
    {
        string window = Read("MainWindow.xaml.cs");
        Assert.DoesNotContain("BeginInvoke(RealizeSearchPages", window);
        int open = window.IndexOf("internal void OpenGlobalSearch(", StringComparison.Ordinal);
        Assert.True(window.IndexOf("RealizeSearchPages();", open, StringComparison.Ordinal) < window.IndexOf("SearchOverlay.Open();", open, StringComparison.Ordinal));
    }

    [Fact]
    public void ATrailersWebView2_IsReadOnlyWhereACrashIsExpected()
    {
        // WebView2's own property throws once its browser process has crashed: everything goes through CoreOf.
        string trailer = Read(@"Views\GameDetailsDialog.Trailer.cs");
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Split(trailer, @"\.CoreWebView2\b(?!\.)").Length);
        Assert.Contains("try { return view?.CoreWebView2; }", trailer);
        Assert.Contains("core.ProcessFailed += (_, e) => OnTrailerProcessFailed(view, e);", trailer);
        // One that crashed before that could be listened for is started again too.
        Assert.Contains("ReplaceCrashedTrailerView(view, what)", trailer);
        Assert.Contains("ReplaceCrashedTrailerView(view, \"as it started\")", trailer);
        // An older WebView2 throws for what it doesn't have: the crash's details, a setting, clearing its cache.
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Count(trailer, @"(catch \(|or )NotImplementedException\)?"));
    }

    [Fact]
    public void ThePicturesMemory_IsGivenBackOnce_AndNotWhenTheyAreBack()
    {
        string app = Read("App.xaml.cs");
        Assert.Contains("if (turn != Volatile.Read(ref _giveBack) || !_whilePlaying.PicturesAway) return;", app);
        // The first collection finishes before the wait: a background one would leave nothing to wait for.
        int first = app.IndexOf("            GC.Collect();", StringComparison.Ordinal);
        int wait = app.IndexOf("GC.WaitForPendingFinalizers();", StringComparison.Ordinal);
        int last = app.IndexOf("GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);", StringComparison.Ordinal);
        Assert.True(first > 0 && wait > first && last > wait);
        // The rest goes last, and only while TrayTrigger is still out of sight.
        int rest = app.IndexOf("if (turn == Volatile.Read(ref _giveBack) && _whilePlaying.PicturesAway) WhilePlaying.HandBackUnusedMemory();", StringComparison.Ordinal);
        Assert.True(rest > last);
    }
}
