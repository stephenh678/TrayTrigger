using System.IO;
using System.Text.Json;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// Game Details' Media tab: the screenshots and trailers read from Steam's store answer, the small copies kept on disk,
/// the tab's first rows and Show All, the viewer, and the folder going with the game's last library entry.
/// </summary>
public class SteamMediaTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TrayTriggerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private const string Cdn = "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/1172380/";

    private static SteamAppDetails Parse(string json)
    {
        var details = new SteamAppDetails { AppId = "1172380", Name = "STAR WARS Jedi: Fallen Order" };
        using var doc = JsonDocument.Parse(json);
        SteamMetadataService.ParseMedia(doc.RootElement, details);
        return details;
    }

    [Fact]
    public void ParseMedia_KeepsTrailersAndScreenshots_OnSteamsOwnServersOnly()
    {
        var details = Parse($$"""
        {
          "movies": [
            { "id": 1, "name": "Launch Trailer", "thumbnail": "{{Cdn}}movie.293x165.jpg?t=1",
              "hls_h264": "https://video.akamai.steamstatic.com/store_trailers/1172380/1/a/1/hls_264_master.m3u8?t=1" },
            { "id": 2, "name": "", "thumbnail": "{{Cdn}}movie2.293x165.jpg", "hls_h264": "https://example.com/hls.m3u8" },
            { "id": 3, "name": "Elsewhere", "thumbnail": "https://example.com/movie.jpg" },
            { "id": 4, "name": "Plain http", "thumbnail": "http://shared.akamai.steamstatic.com/movie.jpg" }
          ],
          "screenshots": [
            { "id": 0, "path_thumbnail": "{{Cdn}}ss_a.600x338.jpg?t=1", "path_full": "{{Cdn}}ss_a.1920x1080.jpg?t=1" },
            { "id": 1, "path_thumbnail": "{{Cdn}}ss_b.600x338.jpg", "path_full": "https://evil.example/ss_b.jpg" }
          ]
        }
        """);

        Assert.Equal(["Launch Trailer", "Trailer"], details.Trailers.Select(t => t.Name));
        // A stream off Steam's servers is dropped, not the trailer: its tile opens the store page instead.
        Assert.StartsWith("https://video.akamai.steamstatic.com/", details.Trailers[0].StreamUrl);
        Assert.Equal("", details.Trailers[1].StreamUrl);
        var shot = Assert.Single(details.Screenshots);
        Assert.Equal($"{Cdn}ss_a.1920x1080.jpg?t=1", shot.FullUrl);
    }

    [Theory]
    [InlineData(1920, 1920)] // Steam's usual screenshot: its own size, sharp full screen on a 1080p screen
    [InlineData(1280, 1280)] // a smaller one: never enlarged
    [InlineData(5120, 3840)] // a 5K one: no wider than a 4K screen, as a banner
    public void FullSizeScreenshot_IsDecodedAtItsOwnSize_UpTo4K(int width, int decoded)
    {
        var image = GameDetailsViewModel.DecodeScreenshot(Jpeg(width, 8));
        Assert.Equal(decoded, Assert.IsType<System.Windows.Media.Imaging.BitmapImage>(image).PixelWidth);
    }

    /// <summary>A real JPEG of the given size.</summary>
    private static byte[] Jpeg(int width, int height)
    {
        int stride = width * 4;
        var pixels = new byte[stride * height];
        new Random(7).NextBytes(pixels);
        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, pixels, stride);
        var encoder = new System.Windows.Media.Imaging.JpegBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    [Fact]
    public void ParseMedia_AGameWithNone_HasNoMedia()
    {
        var details = Parse("""{ "name": "Quiet" }""");
        Assert.Empty(details.Trailers);
        Assert.Empty(details.Screenshots);
    }

    [Theory]
    [InlineData("https://shared.akamai.steamstatic.com/a.jpg", true)]
    [InlineData("https://cdn.cloudflare.steamstatic.com/a.jpg", true)]
    [InlineData("http://shared.akamai.steamstatic.com/a.jpg", false)]
    [InlineData("https://steamstatic.com.evil.example/a.jpg", false)]
    [InlineData("https://example.com/a.jpg", false)]
    [InlineData(null, false)]
    public void OnlySteamsImageServers_AreFetched(string? url, bool allowed) => Assert.Equal(allowed, SteamMetadataService.IsSteamMediaUrl(url));

    [Theory]
    [InlineData("The Blood of the Dawnwalker - Launch Trailer", "The Blood of Dawnwalker", "Launch Trailer")]
    [InlineData("STAR WARS Jedi: Fallen Order™ – Official Gameplay", "STAR WARS Jedi: Fallen Order™", "Official Gameplay")]
    [InlineData("Launch Trailer", "Hades", "Launch Trailer")]
    [InlineData("Act 1 - The Road", "Hades", "Act 1 - The Road")]
    public void ATrailersName_LosesTheGamesTitle_OnlyWhenItLeadsWithIt(string name, string game, string expected) =>
        Assert.Equal(expected, GameDetailsViewModel.TrailerLabel(name, game));

    [Fact]
    public void ASmallCopy_IsFiledByItsAddress_WithoutItsVersion()
    {
        var media = new SteamMediaService(_root);
        string? a = media.CachePathFor("1172380", $"{Cdn}ss_a.600x338.jpg?t=1");
        string? b = media.CachePathFor("1172380", $"{Cdn}ss_a.600x338.jpg?t=2");
        Assert.NotNull(a);
        Assert.Equal(a, b);
        Assert.StartsWith(Path.Combine(_root, "1172380"), a);
        Assert.Null(media.CachePathFor("../x", $"{Cdn}ss_a.600x338.jpg"));
        Assert.Null(media.CachePathFor("1172380", "https://example.com/ss.jpg"));
    }

    [Fact]
    public async Task ASmallCopy_IsFetchedOnce_ThenReadFromDisk()
    {
        int asked = 0;
        var media = new SteamMediaService(_root) { DownloadBytes = (_, _) => { asked++; return Task.FromResult<byte[]?>(Picture()); } };

        string? first = await media.GetThumbnailPathAsync("1172380", $"{Cdn}ss_a.600x338.jpg");
        string? again = await media.GetThumbnailPathAsync("1172380", $"{Cdn}ss_a.600x338.jpg");

        Assert.NotNull(first);
        Assert.True(File.Exists(first));
        Assert.Equal(first, again);
        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task SomethingThatIsntAPicture_IsNotKept()
    {
        var media = new SteamMediaService(_root) { DownloadBytes = (_, _) => Task.FromResult<byte[]?>(new byte[5000]) };
        Assert.Null(await media.GetThumbnailPathAsync("1172380", $"{Cdn}ss_a.600x338.jpg"));
        Assert.False(Directory.Exists(Path.Combine(_root, "1172380")));
    }

    [Fact]
    public void RemovingAGamesLastEntry_TakesItsMediaFolder_ButNotOneAnotherGameStillUses()
    {
        string media = Path.Combine(_root, "Media");
        Directory.CreateDirectory(Path.Combine(media, "111"));
        Directory.CreateDirectory(Path.Combine(media, "222"));
        File.WriteAllText(Path.Combine(media, "111", "a.jpg"), "x");
        File.WriteAllText(Path.Combine(media, "222", "a.jpg"), "x");
        Directory.CreateDirectory(Path.Combine(_root, "Icons"));
        Directory.CreateDirectory(Path.Combine(_root, "Covers"));

        GameDataCleanup.DeleteRemovedGameData(
            [new GameEntry { Name = "Gone", SteamAppId = "111" }], [new GameEntry { Name = "Kept", SteamAppId = "222" }],
            Path.Combine(_root, "Icons"), Path.Combine(_root, "Covers"), mediaDirectory: media);

        Assert.False(Directory.Exists(Path.Combine(media, "111")));
        Assert.True(File.Exists(Path.Combine(media, "222", "a.jpg")));
    }

    [Fact]
    public void ARemoval_AlsoTakesMediaNoEntryLinksTo_ButNotTheTrailerPlayer()
    {
        // 333: kept for a listing shown without linking the game, or the one a Change Match moved it off.
        string media = Path.Combine(_root, "Media");
        foreach (string folder in new[] { "111", "222", "333", "Player" })
        {
            Directory.CreateDirectory(Path.Combine(media, folder));
            File.WriteAllText(Path.Combine(media, folder, "a.jpg"), "x");
        }
        Directory.CreateDirectory(Path.Combine(_root, "Icons"));
        Directory.CreateDirectory(Path.Combine(_root, "Covers"));

        GameDataCleanup.DeleteRemovedGameData(
            [new GameEntry { Name = "Gone", SteamAppId = "111" }],
            [new GameEntry { Name = "Kept", SteamAppId = "222" }, new GameEntry { Name = "Unlinked" }],
            Path.Combine(_root, "Icons"), Path.Combine(_root, "Covers"), mediaDirectory: media);

        Assert.False(Directory.Exists(Path.Combine(media, "111")));
        Assert.False(Directory.Exists(Path.Combine(media, "333")));
        Assert.True(File.Exists(Path.Combine(media, "222", "a.jpg")));
        Assert.True(File.Exists(Path.Combine(media, "Player", "a.jpg")));
    }

    [Fact]
    public void AtStartup_WhatATrailerLeftIsRemoved()
    {
        // TrayTrigger ended while a trailer played: WebView2's files and the viewer's page were never cleared.
        string webView = Path.Combine(_root, "WebView2");
        string pages = Path.Combine(_root, "Player");
        Directory.CreateDirectory(Path.Combine(webView, "EBWebView", "Default", "Cache"));
        File.WriteAllText(Path.Combine(webView, "EBWebView", "Default", "Cache", "data_1"), "x");
        Directory.CreateDirectory(pages);
        File.WriteAllText(Path.Combine(pages, "viewer-a.html"), "x");
        File.WriteAllText(Path.Combine(pages, "hls.min.js"), "x");

        TrailerPage.RemoveLeftovers(webView, pages);

        Assert.False(Directory.Exists(webView));
        Assert.False(File.Exists(Path.Combine(pages, "viewer-a.html")));
        Assert.True(File.Exists(Path.Combine(pages, "hls.min.js")));
    }

    // --- The trailer page ---

    private const string Stream = "https://video.akamai.steamstatic.com/store_trailers/1172380/1/a/1/hls_264_master.m3u8?t=1";

    [Fact]
    public void ThePage_EncodesWhatSteamSent_AndOnlyLinksSteamsStore() => StaThread.Run(() =>
    {
        string html = TrailerPage.Html(Stream, "<b>Launch</b> \"Trailer\"", "Jedi & Co", "https://evil.example/app/1");

        Assert.Contains("<title>&lt;b&gt;Launch&lt;/b&gt; &quot;Trailer&quot; &#183; Jedi &amp; Co</title>", html);
        Assert.DoesNotContain("<b>Launch</b>", html);
        Assert.Contains("const src = \"https://video.akamai.steamstatic.com/", html);
        Assert.DoesNotContain("evil.example", html);
        Assert.Contains("<script src=\"hls.min.js\">", html);

        Assert.Contains("href=\"https://store.steampowered.com/app/1172380\"",
            TrailerPage.Html(Stream, "Launch", "Jedi", "https://store.steampowered.com/app/1172380"));
    });

    [Fact]
    public void OpeningATrailer_WritesItsPageBesideThePlayerAndItsLicence_ThenOpensIt() => StaThread.Run(() =>
    {
        var opened = new List<string>();
        var previous = TrailerPage.OpenPage;
        TrailerPage.OpenPage = path => { opened.Add(path); return true; };
        try
        {
            Assert.True(TrailerPage.Open(Stream, "Launch", "Jedi", "https://store.steampowered.com/app/1172380", _root));
            Assert.False(TrailerPage.Open("https://example.com/x.m3u8", "Elsewhere", "Jedi", null, _root));
        }
        finally
        {
            TrailerPage.OpenPage = previous;
        }

        string page = Assert.Single(opened);
        Assert.Equal(Path.Combine(_root, TrailerPage.PageName(Stream)), page);
        Assert.True(File.Exists(page));
        Assert.True(new FileInfo(Path.Combine(_root, "hls.min.js")).Length > 100_000);
        Assert.Contains("Apache License", File.ReadAllText(Path.Combine(_root, "hls.js-LICENSE.txt")));
    });

    [Fact]
    public void ATrailerWithoutAStream_OpensTheStorePage() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 1, screenshots: 0);
        string? store = null;
        vm.OpenStorePageOverride = url => store = url;
        vm.SelectedTab = GameDetailsTab.Media;

        vm.PlayTrailerCommand.Execute(vm.Trailers[0]);

        Assert.Equal("https://store.steampowered.com/app/1172380", store);
    });

    [Fact]
    public void TheViewersPage_HasNoTitle_AndSendsTheViewersKeys() => StaThread.Run(() =>
    {
        string html = TrailerPage.Html(Stream, "Launch", "Jedi", null, embedded: true);
        Assert.DoesNotContain("<h1>", html);
        Assert.Contains("window.chrome.webview.postMessage(event.key)", html);
        Assert.Contains("\"Escape\", \"ArrowLeft\", \"ArrowRight\"", html);
        Assert.DoesNotContain("postMessage", TrailerPage.Html(Stream, "Launch", "Jedi", null));
        Assert.StartsWith("viewer-", TrailerPage.PageName(Stream, embedded: true));
    });

    [Fact]
    public void FullScreen_TheViewersPage_StepsOnTheArrows_AndEscOnlyLeavesFullScreen() => StaThread.Run(() =>
    {
        string html = TrailerPage.Html(Stream, "Launch", "Jedi", null, embedded: true);
        // Full screen, the arrows step trailers as they do in the viewer: nothing in the page keeps them to seek.
        Assert.DoesNotContain("seekBy(event.key", html);
        Assert.DoesNotContain("isFull()", html);
        Assert.Contains("document.fullscreenElement && event.key === \"Escape\"", html);
        Assert.Contains("document.exitFullscreen()", html);
        Assert.Contains("event.key === \"f\"", html);
        Assert.Contains("postMessage(\"f\")", html);
        Assert.Contains("body.full", html);
        // Esc in the video's own full screen is checked before the keys go to the viewer, so it only leaves full screen.
        Assert.True(html.IndexOf("document.fullscreenElement", StringComparison.Ordinal) < html.IndexOf("toViewer.has(event.key)", StringComparison.Ordinal));
    });

    [Fact]
    public void TrailerPages_DoNotLinger_ViewerPagesOnClose_BrowserPagesAfterADay() => StaThread.Run(() =>
    {
        Directory.CreateDirectory(_root);
        string viewer = Path.Combine(_root, "viewer-a.html");
        string oldBrowser = Path.Combine(_root, "trailer-old.html");
        string newBrowser = Path.Combine(_root, "trailer-new.html");
        string player = Path.Combine(_root, "hls.min.js");
        foreach (string f in new[] { viewer, oldBrowser, newBrowser, player }) File.WriteAllText(f, "x");
        File.SetLastWriteTimeUtc(oldBrowser, DateTime.UtcNow - TrailerPage.BrowserPageKept - TimeSpan.FromMinutes(1));

        TrailerPage.RemoveViewerPages(_root);
        Assert.False(File.Exists(viewer));
        Assert.True(File.Exists(oldBrowser));

        TrailerPage.RemoveOldBrowserPages(_root);
        Assert.False(File.Exists(oldBrowser));
        Assert.True(File.Exists(newBrowser));
        Assert.True(File.Exists(player));
    });

    [Fact]
    public void WithWebView2_ATrailerPlaysInTheViewer_SteppingThroughEveryTrailer() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 5, screenshots: 0);
        vm.CanShowTrailerViewer = () => true;
        vm.TrailerPageDirectory = _root;
        vm.SelectedTab = GameDetailsTab.Media;
        Assert.Equal(3, vm.Trailers.Count);

        vm.PlayTrailerCommand.Execute(vm.Trailers[1]);

        Assert.True(vm.IsTrailerViewerOpen);
        Assert.Equal("2 of 5 · Trailer 1", vm.TrailerCaption);
        Assert.True(File.Exists(vm.TrailerPagePath));
        Assert.False(vm.IsTrailerUnavailable);

        vm.TrailerPreviousCommand.Execute(null);
        vm.TrailerPreviousCommand.Execute(null);
        Assert.Equal("5 of 5 · Trailer 4", vm.TrailerCaption); // round past the first, and past the first row: the viewer has them all

        vm.CloseTrailerViewerCommand.Execute(null);
        Assert.False(vm.IsTrailerViewerOpen);
        Assert.Null(vm.TrailerPagePath);
    });

    [Fact]
    public void ATrailerWithoutAStream_InTheViewer_SaysSo_AndOffersTheStorePage() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 2, screenshots: 0);
        vm.CanShowTrailerViewer = () => true;
        vm.TrailerPageDirectory = _root;
        string? store = null;
        vm.OpenStorePageOverride = url => store = url;
        vm.SelectedTab = GameDetailsTab.Media;
        vm.PlayTrailerCommand.Execute(vm.Trailers[1]);
        Assert.True(vm.IsTrailerViewerOpen);

        vm.TrailerPreviousCommand.Execute(null); // Trailer 0 has no stream in Page()

        Assert.True(vm.IsTrailerUnavailable);
        vm.TrailerStorePageCommand.Execute(null);
        Assert.Equal("https://store.steampowered.com/app/1172380", store);
    });

    [Fact]
    public void LeavingTheTab_ClosesTheTrailerViewer() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 2, screenshots: 0);
        vm.CanShowTrailerViewer = () => true;
        vm.TrailerPageDirectory = _root;
        vm.SelectedTab = GameDetailsTab.Media;
        vm.PlayTrailerCommand.Execute(vm.Trailers[1]);

        vm.SelectedTab = GameDetailsTab.Overview;

        Assert.False(vm.IsTrailerViewerOpen);
    });

    // --- The tab ---

    private GameDetailsViewModel Page(int trailers, int screenshots)
    {
        var game = new GameEntry { Name = "Zq" + Guid.NewGuid().ToString("N")[..8], Category = "Action" };
        var vm = new GameDetailsViewModel(game, new SteamMetadataService(), new CatalogueSteamSearchService())
        {
            // Nothing goes to the network: every picture "can't be had", so the tiles keep their placeholders.
            Media = new SteamMediaService(_root) { DownloadBytes = (_, _) => Task.FromResult<byte[]?>(null) }
        };
        var details = new SteamAppDetails { AppId = "1172380", Name = game.Name, DataVersion = SteamAppDetails.CurrentDataVersion };
        // Trailer 0 has no stream (its tile opens the store page); the rest have one.
        for (int i = 0; i < trailers; i++)
            details.Trailers.Add(new SteamTrailer { Name = $"Trailer {i}", ThumbnailUrl = $"{Cdn}movie{i}.jpg", StreamUrl = i == 0 ? "" : $"https://video.akamai.steamstatic.com/store_trailers/1172380/{i}/a/1/hls_264_master.m3u8" });
        for (int i = 0; i < screenshots; i++) details.Screenshots.Add(new SteamScreenshot { ThumbnailUrl = $"{Cdn}ss{i}.600x338.jpg", FullUrl = $"{Cdn}ss{i}.1920x1080.jpg" });
        vm.Details = details;
        return vm;
    }

    [Fact]
    public void WithoutMedia_TheTabIsStillThere_AndSaysSteamHasNone() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 0, screenshots: 0);
        vm.IsLoading = false;
        Assert.False(vm.HasMedia);
        vm.SelectedTab = GameDetailsTab.Media;
        Assert.True(vm.IsMediaTab);
        Assert.True(vm.ShowMediaMessage);
        Assert.False(vm.IsMediaLoading);
        Assert.Equal("Steam has no trailers or screenshots for this game.", vm.MediaMessage);
    });

    [Fact]
    public void WhileSteamIsAsked_TheTabSaysSo_ThenFillsIn() => StaThread.Run(() =>
    {
        var game = new GameEntry { Name = "Zq" + Guid.NewGuid().ToString("N")[..8], Category = "Action" };
        var vm = new GameDetailsViewModel(game, new SteamMetadataService(), new CatalogueSteamSearchService())
        {
            Media = new SteamMediaService(_root) { DownloadBytes = (_, _) => Task.FromResult<byte[]?>(null) }
        };
        vm.IsLoading = true;
        vm.SelectedTab = GameDetailsTab.Media;
        Assert.True(vm.IsMediaTab);
        Assert.True(vm.IsMediaLoading);
        Assert.Equal("Getting trailers and screenshots from Steam...", vm.MediaMessage);

        var details = new SteamAppDetails { AppId = "1172380", Name = game.Name };
        details.Screenshots.Add(new SteamScreenshot { ThumbnailUrl = $"{Cdn}ss0.600x338.jpg", FullUrl = $"{Cdn}ss0.1920x1080.jpg" });
        vm.Details = details;
        vm.IsLoading = false;

        Assert.False(vm.ShowMediaMessage);
        Assert.Single(vm.Screenshots);
    });

    [Fact]
    public void OpenedOnAnOlderCopyWithNoMedia_TheTabStillFillsWhenSteamAnswers() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 0, screenshots: 0); // the copy on show first, with no media in it
        vm.SelectedTab = GameDetailsTab.Media;
        Assert.True(vm.ShowMediaMessage);
        // While Steam is asked again behind it, the tab says so rather than "Steam has none".
        vm.BeginSteamRevalidation();
        Assert.True(vm.IsMediaLoading);
        Assert.Equal("Getting trailers and screenshots from Steam...", vm.MediaMessage);
        vm.EndSteamRevalidation();

        var fresh = new SteamAppDetails { AppId = "1172380", Name = "Fresh" }; // the same listing, from Steam
        fresh.Trailers.Add(new SteamTrailer { Name = "Launch Trailer", ThumbnailUrl = $"{Cdn}movie.jpg", StreamUrl = "" });
        fresh.Screenshots.Add(new SteamScreenshot { ThumbnailUrl = $"{Cdn}ss0.600x338.jpg", FullUrl = $"{Cdn}ss0.1920x1080.jpg" });
        vm.Details = fresh;

        Assert.False(vm.ShowMediaMessage);
        Assert.Single(vm.Trailers);
        Assert.Single(vm.Screenshots);
    });

    [Fact]
    public void ACopySavedBeforeTheMediaTab_IsNotTakenForSteamHavingNone() => StaThread.Run(() =>
    {
        // Saved by an older TrayTrigger, with no media in it, and Steam not reached for a new one (the refresh interval at
        // Never, or offline): the tab doesn't say Steam has none.
        var vm = Page(trailers: 0, screenshots: 0);
        vm.Details!.DataVersion = 2;
        vm.IsLoading = false;
        vm.SelectedTab = GameDetailsTab.Media;

        Assert.False(vm.IsMediaLoading);
        Assert.StartsWith("Couldn't reach Steam", vm.MediaMessage);
    });

    [Fact]
    public void RawgsRefresh_IsNotTakenForSteamBeingAsked() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 0, screenshots: 0);
        vm.IsLoading = false;
        vm.SelectedTab = GameDetailsTab.Media;

        // The page's "Updating..." counts RAWG's refresh as well as Steam's: only Steam's brings media.
        typeof(GameDetailsViewModel).GetMethod("BeginRefreshing", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(vm, null);
        Assert.True(vm.IsRefreshingNow);
        Assert.False(vm.IsMediaLoading);
        Assert.Equal("Steam has no trailers or screenshots for this game.", vm.MediaMessage);
    });

    [Fact]
    public void SteamsAnswerWithOtherMediaForTheSameListing_RebuildsTheTiles() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 1, screenshots: 2); // the copy on show: its trailer has no stream
        vm.SelectedTab = GameDetailsTab.Media;
        Assert.Null(vm.Trailers[0].StreamUrl);

        var fresh = new SteamAppDetails { AppId = "1172380", Name = "Fresh", DataVersion = SteamAppDetails.CurrentDataVersion };
        fresh.Trailers.Add(new SteamTrailer { Name = "Trailer 0", ThumbnailUrl = $"{Cdn}movie0.jpg", StreamUrl = "https://video.akamai.steamstatic.com/store_trailers/1172380/0/a/1/hls_264_master.m3u8" });
        fresh.Trailers.Add(new SteamTrailer { Name = "New Trailer", ThumbnailUrl = $"{Cdn}movie9.jpg", StreamUrl = "" });
        foreach (var shot in vm.Details!.Screenshots) fresh.Screenshots.Add(shot);
        vm.Details = fresh;

        Assert.Equal(2, vm.Trailers.Count);
        Assert.NotNull(vm.Trailers[0].StreamUrl);
        Assert.Equal(2, vm.Screenshots.Count);

        // The same media again (a refresh that changed nothing) leaves the tiles, and a viewer open on them, alone.
        var first = vm.Trailers[0];
        var same = new SteamAppDetails { AppId = "1172380", Name = "Fresh", DataVersion = SteamAppDetails.CurrentDataVersion };
        same.Trailers.AddRange(fresh.Trailers);
        same.Screenshots.AddRange(fresh.Screenshots);
        vm.Details = same;
        Assert.Same(first, vm.Trailers[0]);
    });

    [Fact]
    public void WithoutASteamListing_TheTabPointsToChangeMatch() => StaThread.Run(() =>
    {
        var game = new GameEntry { Name = "Zq" + Guid.NewGuid().ToString("N")[..8], Category = "Action" };
        var vm = new GameDetailsViewModel(game, new SteamMetadataService(), new CatalogueSteamSearchService());
        vm.IsLoading = false;
        Assert.Contains("Change Match", vm.MediaMessage);
    });

    [Fact]
    public void TheTab_ShowsOneRowOfTrailers_AndEightScreenshots_UntilShowAll() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 5, screenshots: 12);
        Assert.True(vm.HasMedia);
        Assert.Empty(vm.Screenshots); // nothing is built, or fetched, before the tab is opened

        vm.SelectedTab = GameDetailsTab.Media;

        Assert.Equal(3, vm.Trailers.Count);
        Assert.Equal(8, vm.Screenshots.Count);
        Assert.True(vm.HasMoreTrailers);
        Assert.True(vm.HasMoreScreenshots);
        Assert.Equal("Show All 12", vm.ShowAllScreenshotsLabel);
        Assert.Equal("12 from Steam", vm.ScreenshotsCaption);

        vm.ShowAllScreenshotsCommand.Execute(null);
        vm.ShowAllTrailersCommand.Execute(null);

        Assert.Equal(12, vm.Screenshots.Count);
        Assert.Equal(5, vm.Trailers.Count);
        Assert.False(vm.HasMoreScreenshots);
        Assert.False(vm.HasMoreTrailers);
    });

    [Fact]
    public void TheViewer_StepsThroughEveryScreenshot_GoingRound_AndClosesWithTheTab() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 0, screenshots: 10);
        vm.SelectedTab = GameDetailsTab.Media;

        vm.OpenScreenshotCommand.Execute(vm.Screenshots[0]);
        Assert.True(vm.IsViewerOpen);
        Assert.Equal("1 of 10", vm.ViewerCaption);

        vm.ViewerPreviousCommand.Execute(null);
        Assert.Equal("10 of 10", vm.ViewerCaption); // past the first eight: the viewer has them all
        vm.ViewerNextCommand.Execute(null);
        Assert.Equal("1 of 10", vm.ViewerCaption);

        vm.SelectedTab = GameDetailsTab.Overview;
        Assert.False(vm.IsViewerOpen);
    });

    [Fact]
    public void ARematchToAListingWithoutMedia_EmptiesTheTab_AndSaysSo() => StaThread.Run(() =>
    {
        var vm = Page(trailers: 1, screenshots: 2);
        vm.IsLoading = false;
        vm.SelectedTab = GameDetailsTab.Media;

        vm.Details = new SteamAppDetails { AppId = "999", Name = "Other" };

        Assert.True(vm.IsMediaTab);
        Assert.False(vm.HasMedia);
        Assert.True(vm.ShowMediaMessage);
        Assert.Empty(vm.Trailers);
        Assert.Empty(vm.Screenshots);
    });

    /// <summary>A real picture, big enough to pass the "more than 1000 bytes" check: random pixels don't compress.</summary>
    private static byte[] Picture()
    {
        using var bitmap = new System.Drawing.Bitmap(64, 64);
        var random = new Random(7);
        for (int x = 0; x < 64; x++)
            for (int y = 0; y < 64; y++)
                bitmap.SetPixel(x, y, System.Drawing.Color.FromArgb(random.Next(256), random.Next(256), random.Next(256)));
        using var stream = new MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }
}
