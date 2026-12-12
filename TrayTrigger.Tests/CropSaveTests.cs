using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// What happens to the player's picture around a crop: the whole of it is kept for Adjust..., whatever is saved, undone or
/// fails in between. Losing it can't be put right, so each way to a Save is walked through here.
/// </summary>
/// <remarks>A Save writes to Activity & History through the static <see cref="ActivityService.Current"/>, so these run apart from the tests that set it.</remarks>
[Collection(ActivityCurrentCollection.Name)]
public class CropSaveTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));
    private string Covers => Path.Combine(_root, "local", "Covers");

    /// <summary>The picture the crop window was last opened on; null when it wasn't.</summary>
    private string? _opened;
    private bool _cancel;
    // Crops wait in the app's own temp folder, so these tests take theirs out of it again.
    private readonly List<string> _crops = [];

    public void Dispose()
    {
        foreach (string crop in _crops) File.Delete(crop);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Picture(string name, int width, int height)
    {
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "files")).FullName, name);
        using var bmp = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bmp)) g.Clear(Color.DarkSlateBlue);
        bmp.Save(path, Path.GetExtension(name) switch
        {
            ".png" => ImageFormat.Png,
            ".gif" => ImageFormat.Gif,
            ".tif" => ImageFormat.Tiff,
            _ => ImageFormat.Jpeg,
        });
        return path;
    }

    private static (int Width, int Height) Size(string? path)
    {
        var picture = IconExtractorService.LoadBitmapSafely(path);
        Assert.NotNull(picture);
        return (picture.PixelWidth, picture.PixelHeight);
    }

    /// <summary>The crop window, answered: the frame it opens with, or cancelled.</summary>
    private string? Crop(string path, bool banner)
    {
        _opened = path;
        if (_cancel) return null;
        var picture = IconExtractorService.LoadBitmapSafely(path)!;
        double shape = banner ? ArtCrop.BannerShape : ArtCrop.PosterShape;
        _crops.Add(ArtCrop.Save(picture, ArtCrop.Frame(picture.PixelWidth, picture.PixelHeight, shape, 1, 0, 0), path, 4000));
        return _crops[^1];
    }

    private static GameEntry Game() => new() { Name = "Hades", Category = "Action" };

    private GameEditViewModel Edit(GameEntry game, string? covers = null) => new(
        game, new[] { "Action" },
        new IconExtractorService(new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"))))
    {
        CoversDirectory = covers ?? Covers,
        HeroArt = new HeroArtService(Path.Combine(_root, "Heroes")),
        CropImage = Crop,
    };

    private static string? Shown(GameEntry game, ArtSlot slot) => slot == ArtSlot.Banner ? game.HeroImagePath : game.CoverImagePath;
    private static string? Whole(GameEntry game, ArtSlot slot) => slot == ArtSlot.Banner ? game.HeroOriginalPath : game.CoverOriginalPath;
    private static void Adjust(GameEditViewModel vm, ArtSlot slot) => (slot == ArtSlot.Banner ? vm.AdjustHeroCommand : vm.AdjustPosterCommand).Execute(null);

    /// <summary>A game whose poster or banner was cut from a 1600x900 picture and saved.</summary>
    private GameEntry Cropped(ArtSlot slot)
    {
        var game = Game();
        var vm = Edit(game);
        Assert.Null(vm.TryUseImage(slot, Picture("chosen.png", 1600, 900)));
        vm.SaveCommand.Execute(null);
        Assert.NotEqual((1600, 900), Size(Shown(game, slot)));
        Assert.Equal((1600, 900), Size(Whole(game, slot)));
        Assert.Equal(game.Id, GameDataCleanup.KeyOf(Whole(game, slot)!));
        return game;
    }

    [Theory]
    [InlineData(ArtSlot.Poster)]
    [InlineData(ArtSlot.Banner)]
    public void SavingSomethingElse_KeepsTheWholePicture(ArtSlot slot) => StaThread.Run(() =>
    {
        var game = Cropped(slot);
        string whole = Whole(game, slot)!, shown = Shown(game, slot)!;

        var vm = Edit(game);
        vm.Name = "Hades II";
        vm.SaveCommand.Execute(null);

        Assert.Equal((whole, shown), (Whole(game, slot)!, Shown(game, slot)!));
        Assert.True(File.Exists(whole));
        Assert.Equal(2, Directory.GetFiles(Covers).Length);
    });

    [Theory]
    [InlineData(ArtSlot.Poster)]
    [InlineData(ArtSlot.Banner)]
    public void Adjust_StartsFromTheWholePicture_AgainAndAgain(ArtSlot slot) => StaThread.Run(() =>
    {
        var game = Cropped(slot);
        string whole = Whole(game, slot)!;

        var vm = Edit(game);
        Adjust(vm, slot);
        Assert.Equal(whole, _opened);
        Assert.True(vm.HasUnsavedChanges);
        // Once more before Save: still not the crop just made.
        Adjust(vm, slot);
        Assert.Equal(whole, _opened);
        vm.SaveCommand.Execute(null);

        Assert.Equal(whole, Whole(game, slot));
        Assert.Equal((1600, 900), Size(whole));
        // The crops and banners before this one are gone.
        Assert.Equal(2, Directory.GetFiles(Covers).Length);
    });

    [Theory]
    [InlineData(ArtSlot.Poster)]
    [InlineData(ArtSlot.Banner)]
    public void AdjustingAPictureSavedWithoutACrop_KeepsTheWholeOfIt(ArtSlot slot) => StaThread.Run(() =>
    {
        // As TrayTrigger saved every chosen picture before it could crop: only the one copy, which the crop is written over.
        Directory.CreateDirectory(Covers);
        var game = Game();
        string saved = Path.Combine(Covers, slot == ArtSlot.Banner ? $"{game.Id}_{DateTime.UtcNow.Ticks}.png" : $"{game.Id}.png");
        File.Copy(Picture("chosen.png", 1600, 900), saved);
        if (slot == ArtSlot.Banner) game.HeroImagePath = saved;
        else (game.CoverImagePath, game.HasCustomPoster) = (saved, true);

        var vm = Edit(game);
        Adjust(vm, slot);
        Assert.Equal(saved, _opened);
        vm.SaveCommand.Execute(null);

        Assert.NotEqual((1600, 900), Size(Shown(game, slot)));
        Assert.Equal((1600, 900), Size(Whole(game, slot)));
    });

    [Fact]
    public void AnotherPicture_ReplacesTheWholeOne_AndOneOfTheRightShapeNeedsNone() => StaThread.Run(() =>
    {
        var game = Cropped(ArtSlot.Poster);
        string first = game.CoverOriginalPath!;

        var vm = Edit(game);
        vm.TryUseImage(ArtSlot.Poster, Picture("another.png", 1700, 900));
        vm.SaveCommand.Execute(null);
        string second = game.CoverOriginalPath!;
        Assert.Equal((1700, 900), Size(second));
        Assert.False(File.Exists(first));

        vm = Edit(game);
        _opened = null;
        vm.TryUseImage(ArtSlot.Poster, Picture("poster.png", 600, 900));
        Assert.Null(_opened);
        vm.SaveCommand.Execute(null);
        Assert.Null(game.CoverOriginalPath);
        Assert.Equal((600, 900), Size(game.CoverImagePath));
        Assert.Single(Directory.GetFiles(Covers));
    });

    [Fact]
    public void UseAutomatic_LetsGoOfTheWholePicture_OnlyOnSave() => StaThread.Run(() =>
    {
        var game = Cropped(ArtSlot.Poster);
        string whole = game.CoverOriginalPath!;

        var vm = Edit(game);
        vm.UseAutomaticPosterCommand.Execute(null);
        Assert.True(File.Exists(whole));
        vm.SaveCommand.Execute(null);

        Assert.Null(game.CoverImagePath);
        Assert.Null(game.CoverOriginalPath);
        Assert.False(game.HasCustomPoster);
        Assert.False(File.Exists(whole));
    });

    [Fact]
    public void CancellingTheCrop_ChangesNothing() => StaThread.Run(() =>
    {
        var vm = Edit(Cropped(ArtSlot.Poster));
        _cancel = true;
        Assert.Null(vm.TryUseImage(ArtSlot.Poster, Picture("another.png", 1700, 900)));
        Assert.Null(vm.TryUseImage(ArtSlot.Banner, Picture("another.png", 1700, 900)));
        Adjust(vm, ArtSlot.Poster);
        Assert.False(vm.HasUnsavedChanges);
    });

    [Fact]
    public void Undo_PutsBackThePostersOwnWholePicture() => StaThread.Run(() =>
    {
        var game = Game();
        game.SteamAppId = "1145360";
        var vm = Edit(game);
        string mine = Picture("mine.png", 1600, 900);
        vm.TryUseImage(ArtSlot.Poster, mine);

        // A match replaces the poster with Steam's, and another picture is chosen before Undo.
        vm.RemoveMatchCommand.Execute(null);
        vm.ApplyFetchedCover(Picture("steams.jpg", 600, 900));
        vm.TryUseImage(ArtSlot.Poster, Picture("another.png", 1700, 900));
        vm.UndoLookUpCommand.Execute(null);

        Assert.Equal("Custom · mine.png", vm.PosterChip);
        Adjust(vm, ArtSlot.Poster);
        Assert.Equal(mine, _opened);
    });

    [Fact]
    public void TheCards_NameThePictureChosen_NotItsCrop() => StaThread.Run(() =>
    {
        var vm = Edit(Game());
        vm.TryUseImage(ArtSlot.Poster, Picture("mine.png", 1600, 900));
        vm.TryUseImage(ArtSlot.Banner, Picture("wide.png", 1600, 900));
        Assert.Equal("Custom · mine.png", vm.PosterChip);
        Assert.Equal("Custom · wide.png", vm.HeroChip);

        Adjust(vm, ArtSlot.Poster);
        Adjust(vm, ArtSlot.Banner);
        Assert.Equal("Custom · mine.png", vm.PosterChip);
        Assert.Equal("Custom · wide.png", vm.HeroChip);
    });

    [Fact]
    public void WhenCoversCantBeWritten_TheGameUsesTheWholePicture_NotTheTemporaryCrop() => StaThread.Run(() =>
    {
        string poster = Picture("mine.png", 1600, 900), banner = Picture("wide.png", 1600, 900);
        // A file where the folder should be: every copy into it fails.
        string blocked = Path.Combine(_root, "blocked");
        File.WriteAllText(blocked, "in the way");
        var game = Game();
        var vm = Edit(game, blocked);
        vm.TryUseImage(ArtSlot.Poster, poster);
        vm.TryUseImage(ArtSlot.Banner, banner);
        vm.SaveCommand.Execute(null);

        Assert.Equal(poster, game.CoverImagePath);
        Assert.Equal(banner, game.HeroImagePath);
        Assert.Null(game.CoverOriginalPath);
        Assert.Null(game.HeroOriginalPath);
    });

    [Fact]
    public void APosterAnotherProgramHasOpen_IsSavedUnderAnotherName() => StaThread.Run(() =>
    {
        var game = Cropped(ArtSlot.Poster);
        string inUse = game.CoverImagePath!;
        var vm = Edit(game);
        vm.TryUseImage(ArtSlot.Poster, Picture("another.png", 1700, 900));

        using (new FileStream(inUse, FileMode.Open, FileAccess.Read, FileShare.Read)) vm.SaveCommand.Execute(null);

        Assert.NotEqual(inUse, game.CoverImagePath);
        Assert.Equal(game.Id, GameDataCleanup.KeyOf(game.CoverImagePath!));
        Assert.Equal((600, 900), Size(game.CoverImagePath));
        Assert.Equal((1700, 900), Size(game.CoverOriginalPath));
    });

    [Fact]
    public void AWholePictureThatCantBeRead_LeavesAdjustThePosterItself_AndNeitherSaysSo() => StaThread.Run(() =>
    {
        var game = Cropped(ArtSlot.Poster);
        File.WriteAllText(game.CoverOriginalPath!, "damaged");
        Adjust(Edit(game), ArtSlot.Poster);
        Assert.Equal(game.CoverImagePath, _opened);

        File.WriteAllText(game.CoverImagePath!, "damaged too");
        _opened = null;
        var vm = Edit(game);
        Adjust(vm, ArtSlot.Poster);
        Assert.Null(_opened);
        Assert.Contains("can't be read", vm.StatusMessage);
    });

    [Fact]
    public void APosterFoundByName_WaitsForSave_AndLeavesYoursUntilThen() => StaThread.Run(() =>
    {
        // Yours and the one found by name both belong at {Id}.jpg.
        Directory.CreateDirectory(Covers);
        var game = Game();
        game.HasCustomPoster = true;
        game.CoverImagePath = Path.Combine(Covers, $"{game.Id}.jpg");
        File.Copy(Picture("mine.jpg", 600, 900), game.CoverImagePath);
        string found = Path.Combine(ArtCrop.StagingFolder(), $"{Guid.NewGuid():N}.jpg");
        File.Move(Picture("found.jpg", 300, 450), found);
        try
        {
            var vm = Edit(game);
            vm.ApplyFetchedCover(found);
            Assert.Equal((600, 900), Size(game.CoverImagePath));
            vm.SaveCommand.Execute(null);

            Assert.Equal(Path.Combine(Covers, $"{game.Id}.jpg"), game.CoverImagePath);
            Assert.Equal((300, 450), Size(game.CoverImagePath));
            Assert.False(game.HasCustomPoster);
        }
        finally { File.Delete(found); }
    });

    [Theory]
    [InlineData("poster.jfif")]
    [InlineData("poster.gif")]
    [InlineData("poster.tif")]
    public void APosterWindowsCanRead_IsTaken_WhateverItsName(string name) => StaThread.Run(() =>
    {
        var game = Game();
        var vm = Edit(game);
        Assert.Null(vm.TryUseImage(ArtSlot.Poster, Picture(name, 600, 900)));
        vm.SaveCommand.Execute(null);
        Assert.Equal((600, 900), Size(game.CoverImagePath));
    });

    [Theory]
    [InlineData("notes.txt", "That isn't a picture")]
    [InlineData("game.exe", "That isn't a picture")]
    [InlineData("broken.png", "couldn't be read")]
    public void AFileThatIsNoPicture_IsRefused_AndSaysWhy(string name, string why) => StaThread.Run(() =>
    {
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "files")).FullName, name);
        File.WriteAllText(path, "not a picture");
        var vm = Edit(Game());
        Assert.Contains(why, vm.TryUseImage(ArtSlot.Poster, path));
        Assert.Contains(why, vm.TryUseImage(ArtSlot.Banner, path));
        Assert.False(vm.HasUnsavedChanges);
    });

    [Fact]
    public void ADroppedPicture_OpensTheCropWindow_OnlyOnceTheDragIsOver() => StartupSmokeTests.WithAppResources(_ =>
    {
        var vm = Edit(Game());
        var panel = new GameEditPanel { DataContext = vm };
        vm.CropImage = Crop; // the panel has just set the window itself
        string picture = Picture("dropped.png", 1600, 900);

        // Its constructor isn't public: only Windows makes one, inside its own drag loop.
        var drop = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs), BindingFlags.NonPublic | BindingFlags.Instance, null,
            [new DataObject(DataFormats.FileDrop, new[] { picture }), DragDropKeyStates.None, DragDropEffects.Copy, panel, new System.Windows.Point()], null)!;
        drop.RoutedEvent = DragDrop.DropEvent;
        Find(panel, "Poster").RaiseEvent(drop);

        Assert.True(drop.Handled);
        Assert.Null(_opened);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Assert.Equal(picture, _opened);
        Assert.Equal("Custom · dropped.png", vm.PosterChip);
    });

    /// <summary>The Artwork card for a slot, by the name it carries for drops.</summary>
    private static UIElement Find(DependencyObject root, string slot)
    {
        var waiting = new Queue<DependencyObject>([root]);
        while (waiting.TryDequeue(out var next))
        {
            if (next is FrameworkElement { AllowDrop: true, Tag: string tag } card && tag == slot) return card;
            foreach (var child in LogicalTreeHelper.GetChildren(next).OfType<DependencyObject>()) waiting.Enqueue(child);
        }
        throw new InvalidOperationException($"No card takes a drop for the {slot}.");
    }

    // --- Poster Artwork... on a library card ---

    private LibraryViewModel Library(SteamMetadataService? metadata = null, string? gridKey = null)
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        var launcher = new ProcessLauncherService(
            storage, new PerformanceProfileService(storage), new GameScriptService(),
            new SteamScannerService(), new GogScannerService(), new EaScannerService(),
            new EpicScannerService(), new UbisoftScannerService(), new XboxScannerService(), new BattleNetScannerService());
        return new LibraryViewModel(
            storage, new IconExtractorService(storage), launcher, new HotkeyManager(),
            metadata ?? new SteamMetadataService(), new SteamSearchService(), new AppSettings { UseVerticalPosterArt = true },
            getUseVerticalPosterArt: () => true,
            getSteamGridDbApiKeyOrNull: () => gridKey);
    }

    [Fact]
    public void APosterChosenOnTheCard_KeepsTheWholePicture_AndLetsGoOfTheLastOne() => WpfTestHost.Run(() =>
    {
        using var _ = DialogHost.Use(new FakeDialogHost { Crop = Crop });
        var library = Library();
        var card = library.CreateCardViewModel(Game());

        library.UseAsCover(card, Picture("chosen.png", 1600, 900));
        string first = card.Game.CoverOriginalPath!;
        Assert.Equal((1600, 900), Size(first));
        Assert.NotEqual((1600, 900), Size(card.Game.CoverImagePath));
        Assert.True(card.Game.HasCustomPoster);

        // The poster's own file chosen again, from before there was a crop: what is written over is kept first.
        File.Copy(Picture("another.png", 1700, 900), card.Game.CoverImagePath!, overwrite: true);
        library.UseAsCover(card, card.Game.CoverImagePath!);
        Assert.Equal((1700, 900), Size(card.Game.CoverOriginalPath));
        Assert.False(File.Exists(first));

        _cancel = true;
        string before = card.Game.CoverOriginalPath!;
        library.UseAsCover(card, Picture("third.png", 1800, 900));
        Assert.Equal(before, card.Game.CoverOriginalPath);
        Assert.Equal((1700, 900), Size(before));
    });

    [Fact]
    public void APosterThatCantBeWritten_LeavesTheOldOneWithItsWholePicture() => WpfTestHost.Run(() =>
    {
        var dialogs = new FakeDialogHost { Crop = Crop };
        using var _ = DialogHost.Use(dialogs);
        var library = Library();
        var card = library.CreateCardViewModel(Game());
        library.UseAsCover(card, Picture("chosen.png", 1600, 900));
        string shown = card.Game.CoverImagePath!, whole = card.Game.CoverOriginalPath!;

        using (new FileStream(shown, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            library.UseAsCover(card, Picture("another.png", 1700, 900));
        }

        Assert.Single(dialogs.Shown, s => s.Title == "Couldn't Set the Poster");
        Assert.Equal((shown, whole), (card.Game.CoverImagePath!, card.Game.CoverOriginalPath!));
        Assert.Equal((1600, 900), Size(whole));
        Assert.Equal(2, Directory.GetFiles(Covers).Length);
    });

    [Fact]
    public async Task APosterFoundByName_ReplacesTheGamesOwn_OnlyWhenItIsForThatGame()
    {
        byte[] found = File.ReadAllBytes(Picture("found.jpg", 600, 900));
        string match = "Something Else Entirely";
        var metadata = new SteamMetadataService { FindGridArtByName = (_, _, _) => Task.FromResult<NamedGridArt?>(new NamedGridArt(found, match)) };
        LibraryViewModel? library = null;
        WpfTestHost.Run(() => library = Library(metadata, gridKey: "key"));
        var game = Game();
        game.HasCustomPoster = true;
        game.CoverImagePath = Path.Combine(Covers, $"{game.Id}.jpg");
        File.Copy(Picture("mine.jpg", 300, 450), game.CoverImagePath);

        await library!.TryFetchGridArtByNameAsync(game, replaceExisting: true);
        Assert.Equal((300, 450), Size(game.CoverImagePath));
        Assert.True(game.HasCustomPoster);

        match = game.Name;
        await library.TryFetchGridArtByNameAsync(game, replaceExisting: true);
        Assert.Equal((600, 900), Size(game.CoverImagePath));
        Assert.False(game.HasCustomPoster);
        Assert.Equal(Covers, Path.GetDirectoryName(game.CoverImagePath));
    }

    // --- The whole pictures are the game's: they come back, move and go with it ---

    [Fact]
    public void TheWholePictures_AreFoundAgain_WhenTheirFolderMoved()
    {
        var storage = new StorageService(Path.Combine(_root, "roaming"), Path.Combine(_root, "local"));
        var game = Game();
        game.CoverOriginalPath = $@"Q:\Old\Covers\{game.Id}_1.png";
        game.HeroOriginalPath = $@"Q:\Old\Covers\{game.Id}_2.png";
        File.WriteAllText(Path.Combine(Covers, $"{game.Id}_1.png"), "x");
        File.WriteAllText(Path.Combine(Covers, $"{game.Id}_2.png"), "x");
        storage.SaveGames([game]);

        var loaded = Assert.Single(storage.LoadGames());

        Assert.Equal(Path.Combine(Covers, $"{game.Id}_1.png"), loaded.CoverOriginalPath);
        Assert.Equal(Path.Combine(Covers, $"{game.Id}_2.png"), loaded.HeroOriginalPath);
    }

    [Fact]
    public void RemovingAGame_TakesItsWholePictures_AndLeavesAnotherGames()
    {
        string icons = Directory.CreateDirectory(Path.Combine(_root, "local", "Icons")).FullName;
        Directory.CreateDirectory(Covers);
        GameEntry gone = Game(), stays = Game();
        foreach (var game in new[] { gone, stays })
        {
            File.WriteAllText(game.CoverOriginalPath = Path.Combine(Covers, $"{game.Id}_1.png"), "x");
            File.WriteAllText(game.HeroOriginalPath = Path.Combine(Covers, $"{game.Id}_2.png"), "x");
        }

        GameDataCleanup.DeleteRemovedGameData([gone], [stays], icons, Covers);

        Assert.False(File.Exists(gone.CoverOriginalPath) || File.Exists(gone.HeroOriginalPath));
        Assert.True(File.Exists(stays.CoverOriginalPath) && File.Exists(stays.HeroOriginalPath));
    }
}
