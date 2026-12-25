#if DEBUG
#pragma warning disable CS8602, CS8604
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

public partial class App
{
#if DEBUG
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);
    private const int ATTACH_PARENT_PROCESS = -1;

    // Used by --test-dialog-cloak to dismiss a modal shell dialog from a helper thread.
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    private const uint WM_CLOSE = 0x0010;

    // Used by --test-poster-zoom: WPF's IsMouseOver only reacts to the real pointer, so the
    // hover trigger cannot be exercised without actually moving it. POINT is declared further
    // down, alongside the screenshot helpers.
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    /// <summary>The card's current ScaleTransform, read fresh - see the note at its call sites.</summary>
    private static System.Windows.Media.ScaleTransform ScaleOf(Border card) =>
        card.RenderTransform as System.Windows.Media.ScaleTransform
        ?? throw new Exception($"CardBorder.RenderTransform is {card.RenderTransform?.GetType().Name ?? "null"}, expected ScaleTransform.");
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    // Used by the trailer crash check: which window has the keyboard, WPF's own or the video's.
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();

    /// <summary>

    private async System.Threading.Tasks.Task RunXboxDiagnosticAsync(bool launch, string? target)
    {
        static void Log(string m) => LoggingService.Info("XboxTest", m);
        try
        {
            var vm = _mainViewModel!;
            var existing = vm.Games.Where(g => g.Game.IsXboxGame && g.Game.XboxAumid != null).Select(g => g.Game.XboxAumid!).ToList();
            var found = _xboxScannerService.ScanInstalledGames(existing);
            Log($"Scan found {found.Count}: {string.Join("; ", found.Select(g => $"{g.Name} [{g.Aumid}] alreadyImported={g.IsAlreadyImported} exe={g.ExePath}"))}");

            var toImport = found.Where(g => !g.IsAlreadyImported).ToList();
            int added = await vm.Import.ImportXboxGamesAsync(toImport);
            Log($"ImportXboxGamesAsync added {added} (candidates {toImport.Count}).");

            foreach (var card in vm.Games.Where(g => g.Game.IsXboxGame))
            {
                var route = LaunchRouter.Resolve(card.Game, default);
                Log($"Library entry '{card.Name}': aumid={card.Game.XboxAumid} exe={card.Game.ExecutablePath} workDir={card.Game.WorkingDirectory} category={card.Game.Category} importedFrom={card.Game.ImportedFrom} route={route} isLocal={card.IsLocalGame} showCategoryBadge={card.ShowCategoryBadge} isMissing={card.IsMissing} icon={(card.IconImage != null ? "yes" : "no")}");
            }

            if (!launch)
            {
                Log("Import-only run complete; exiting.");
                ExitApplication();
                return;
            }

            var targetCard = vm.Games.FirstOrDefault(g => g.Game.IsXboxGame && (target == null || g.Name.Contains(target, StringComparison.OrdinalIgnoreCase)));
            if (targetCard == null)
            {
                Log($"No Xbox library entry matches '{target}'; exiting.");
                ExitApplication();
                return;
            }

            targetCard.Game.PerformanceProfile = PerformanceProfileMode.Optimized;
            Log($"Launching '{targetCard.Name}' with PerformanceProfile=Optimized. Staying resident to observe the session.");
            vm.LaunchGame(targetCard);
        }
        catch (Exception ex)
        {
            Log($"FAILED: {ex}");
            ExitApplication();
        }
    }

    private void ProcessDevArguments(StartupEventArgs e)
    {
        AttachConsole(ATTACH_PARENT_PROCESS);
        // A deliberate failure at start-up, to see what a person would get (crash.log, the exit code) without waiting for a real one.
        if (e.Args.Any(a => a.Equals("--test-startup-crash", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Deliberate start-up failure (--test-startup-crash).");
        // TRAYTRIGGER_MOTION=off: behave as if Windows' Animation effects were off (Views/Motion.cs),
        // for checking the reduced-motion paths without changing the system setting.
        if (string.Equals(Environment.GetEnvironmentVariable("TRAYTRIGGER_MOTION"), "off", StringComparison.OrdinalIgnoreCase))
        {
            Views.Motion.IsEnabled = false;
        }
        for (int i = 0; i < e.Args.Length; i++)
        {
            string arg = e.Args[i];
            bool isScan = arg.Equals("--test-scan", StringComparison.OrdinalIgnoreCase) ||
                          arg.Equals("-test-scan", StringComparison.OrdinalIgnoreCase) ||
                          arg.Equals("--test-identify", StringComparison.OrdinalIgnoreCase) ||
                          arg.Equals("-test-identify", StringComparison.OrdinalIgnoreCase) ||
                          // The DLSS probe reads the driver and a process, never the library, so it
                          // must run before the view model exists - a game need not be imported to
                          // be probed.
                          arg.Equals("--test-dlss", StringComparison.OrdinalIgnoreCase);
            bool requiresVm = !isScan && (
                              arg.StartsWith("--screenshot", StringComparison.OrdinalIgnoreCase) ||
                              arg.StartsWith("-screenshot", StringComparison.OrdinalIgnoreCase) ||
                              arg.StartsWith("--test-", StringComparison.OrdinalIgnoreCase) ||
                              arg.StartsWith("-test-", StringComparison.OrdinalIgnoreCase));
            if (requiresVm && (_mainViewModel == null || _mainWindow == null)) continue;

            if (e.Args[i].Equals("--test-identify", StringComparison.OrdinalIgnoreCase) ||
                e.Args[i].Equals("-test-identify", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("=== TESTING ENHANCED GAME IDENTIFICATION ===");
                var steam = new SteamSearchService();

                // Test 1: Gothic 1 reamek with Unreal Engine subpath
                string gothicExe = @"C:\Games\Gothic 1 reamek\Gothic\Binaries\Win64\Gothic-Win64-Shipping.exe";
                string gothicFolder = "Gothic 1 reamek";
                var resGothic = GameNameExtractor.ResolveGameMatchAsync(gothicExe, gothicFolder, preferExe: true, searchOnline: true, steamSearch: steam).GetAwaiter().GetResult();
                Console.WriteLine($"[TEST 1 - Gothic 1 reamek] Title: \"{resGothic.ResolvedTitle}\" | SteamAppId: {resGothic.SteamAppId ?? "NULL"}");

                // Test 2: Trailing non-title word in the folder name
                string dawnExe = @"C:\Games\The-Blood-of-Dawnwalker-Backup\The Blood of Dawnwalker\Dawnwalker\Binaries\Win64\Dawnwalker.exe";
                string dawnFolder = "The-Blood-of-Dawnwalker-Backup";
                var resDawn = GameNameExtractor.ResolveGameMatchAsync(dawnExe, dawnFolder, preferExe: true, searchOnline: true, steamSearch: steam).GetAwaiter().GetResult();
                Console.WriteLine($"[TEST 2 - Trailing word] Title: \"{resDawn.ResolvedTitle}\" | SteamAppId: {resDawn.SteamAppId ?? "NULL"}");

                // Test 3: Store name + version number
                string hkExe = @"C:\Games\Hollow.Knight.v1.5.78.11833.GoG\hollow_knight.exe";
                string hkFolder = "Hollow.Knight.v1.5.78.11833.GoG";
                var resHk = GameNameExtractor.ResolveGameMatchAsync(hkExe, hkFolder, preferExe: true, searchOnline: true, steamSearch: steam).GetAwaiter().GetResult();
                Console.WriteLine($"[TEST 3 - Store / Version] Title: \"{resHk.ResolvedTitle}\" | SteamAppId: {resHk.SteamAppId ?? "NULL"}");

                // Test 4: Unknown / non-Steam game should reject low-confidence matches and preserve clean local name
                string fakeExe = @"C:\Games\CustomUnreleasedGame2026\CustomUnreleasedGame2026.exe";
                string fakeFolder = "CustomUnreleasedGame2026";
                var resFake = GameNameExtractor.ResolveGameMatchAsync(fakeExe, fakeFolder, preferExe: true, searchOnline: true, steamSearch: steam).GetAwaiter().GetResult();
                Console.WriteLine($"[TEST 4 - Unknown Game] Title: \"{resFake.ResolvedTitle}\" | SteamAppId: {resFake.SteamAppId ?? "NULL"} (Expected: NULL AppId, preserved name)");

                // Test 5: String similarity checks
                double simGeneric = SteamSearchService.CalculateSimilarity("Remake", "Heroes of Might and Magic III Remake");
                double simGothicTypo = SteamSearchService.CalculateSimilarity("Gothic 1 reamek", "Gothic 1 Remake");
                double simRoman = SteamSearchService.CalculateSimilarity("Civilization VI", "Civilization 6");
                Console.WriteLine($"[TEST 5 - Similarity] 'Remake' vs 'Heroes...': {simGeneric:F2} (Must be < 0.60)");
                Console.WriteLine($"[TEST 5 - Similarity] 'Gothic 1 reamek' vs 'Gothic 1 Remake': {simGothicTypo:F2} (Must be >= 0.60)");
                Console.WriteLine($"[TEST 5 - Similarity] 'Civilization VI' vs 'Civilization 6': {simRoman:F2} (Must be >= 0.85)");

                Console.WriteLine("=== ALL TESTS FINISHED ===");
                ExitApplication();
                return;
            }

            // --test-xbox: scan Gaming Services for GDK titles, import them into the real library,
            // log what the library now holds and how each would route, then exit.
            // --test-xbox-launch <name>: same, then launch the named entry with an Optimized
            // profile and stay running so the session (profile apply/revert, tracking, exit) can be
            // followed in debug.log.
            if (e.Args[i].Equals("--test-xbox", StringComparison.OrdinalIgnoreCase) ||
                e.Args[i].Equals("--test-xbox-launch", StringComparison.OrdinalIgnoreCase))
            {
                bool launch = e.Args[i].EndsWith("-launch", StringComparison.OrdinalIgnoreCase);
                string? target = launch && i + 1 < e.Args.Length ? e.Args[i + 1] : null;
                _ = RunXboxDiagnosticAsync(launch, target);
                return;
            }
            // --test-dlss [exe path | exe name | library title]: read-only DLSS report. The
            // executable is optional - without one it still prints the driver-side half.
            if (e.Args[i].Equals("--test-dlss", StringComparison.OrdinalIgnoreCase))
            {
                string? target = i + 1 < e.Args.Length && !e.Args[i + 1].StartsWith('-') ? e.Args[i + 1] : null;
                RunDlssDiagnostic(target);
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-scan", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string targetFolder = e.Args[i + 1];
                var scanner = new FolderScannerService();
                var list = scanner.ScanFolder(targetFolder);
                Console.WriteLine($"[TEST-SCAN-RESULT] Count={list.Count}");
                foreach (var c in list)
                {
                    Console.WriteLine($"[CANDIDATE] Name={c.Name} | Score={c.ConfidenceScore} | RelPath={c.RelativePath} | Size={c.DisplaySize}");
                }
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-scan-library", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string targetFolder = e.Args[i + 1];
                var scanner = new FolderScannerService();
                var res = scanner.ScanFolderOrLibrary(targetFolder);
                Console.WriteLine($"[TEST-LIBRARY-RESULT] IsMultiGameLibrary={res.IsMultiGameLibrary} | DiscoveredGamesCount={res.DiscoveredGames.Count} | SingleCandidatesCount={res.SingleGameCandidates.Count}");
                foreach (var g in res.DiscoveredGames)
                {
                    Console.WriteLine($"[DETECTED-GAME] Name={g.Name} | Exe={g.ExePath} | Score={g.ConfidenceScore} | RelPath={g.RelativePath}");
                }
                ExitApplication();
                return;
            }


            if (e.Args[i].Equals("--test-gamename", StringComparison.OrdinalIgnoreCase) ||
                e.Args[i].Equals("-test-gamename", StringComparison.OrdinalIgnoreCase))
            {
                string testExe = @"C:\Games\The-Blood-of-Dawnwalker-Backup\The Blood of Dawnwalker\Dawnwalker\Binaries\Win64\Dawnwalker.exe";
                string folder = "The-Blood-of-Dawnwalker-Backup";
                string localName = GameNameExtractor.ExtractGameName(testExe, folder, preferExe: true);
                var steamSearch = new SteamSearchService();
                var match = steamSearch.FindBestMatchAsync(localName).GetAwaiter().GetResult();
                Console.WriteLine($"[TEST-LOCAL-NAME]  '{localName}'");
                Console.WriteLine($"[TEST-ONLINE-NAME] '{match?.Name}' (AppId: {match?.AppId})");
                if (match?.AppId != null)
                {
                    using var http = new System.Net.Http.HttpClient();
                    string json = http.GetStringAsync($"https://store.steampowered.com/api/appdetails?appids={match.AppId}&l=english").GetAwaiter().GetResult();
                    Console.WriteLine($"[APPDETAILS-LENGTH] {json.Length} chars");
                    using var doc = System.Text.Json.JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty(match.AppId, out var appElem) && appElem.GetProperty("success").GetBoolean())
                    {
                        var data = appElem.GetProperty("data");
                        Console.WriteLine($"[NAME] {data.GetProperty("name").GetString()}");
                        if (data.TryGetProperty("genres", out var genres))
                        {
                            foreach (var g in genres.EnumerateArray())
                            {
                                Console.WriteLine($"[GENRE] {g.GetProperty("description").GetString()}");
                            }
                        }
                        if (data.TryGetProperty("developers", out var devs))
                        {
                            foreach (var d in devs.EnumerateArray())
                            {
                                Console.WriteLine($"[DEVELOPER] {d.GetString()}");
                            }
                        }
                        if (data.TryGetProperty("publishers", out var pubs))
                        {
                            foreach (var p in pubs.EnumerateArray())
                            {
                                Console.WriteLine($"[PUBLISHER] {p.GetString()}");
                            }
                        }
                        if (data.TryGetProperty("release_date", out var rd))
                        {
                            Console.WriteLine($"[RELEASE DATE] {rd.GetProperty("date").GetString()}");
                        }
                        if (data.TryGetProperty("capsule_imagev5", out var v5))
                        {
                            Console.WriteLine($"[CAPSULE_V5] {v5.GetString()}");
                        }
                        if (data.TryGetProperty("short_description", out var sd))
                        {
                            Console.WriteLine($"[SHORT_DESC] {sd.GetString()}");
                        }
                        if (data.TryGetProperty("categories", out var cats))
                        {
                            foreach (var c in cats.EnumerateArray())
                            {
                                Console.WriteLine($"[CATEGORY/PLAYMODE] {c.GetProperty("description").GetString()}");
                            }
                        }
                        if (data.TryGetProperty("pc_requirements", out var pcr))
                        {
                            if (pcr.TryGetProperty("minimum", out var min))
                                Console.WriteLine($"[PC MIN LENGTH] {min.GetString()?.Length}");
                            if (pcr.TryGetProperty("recommended", out var rec))
                                Console.WriteLine($"[PC REC LENGTH] {rec.GetString()?.Length}");
                        }

                        // Test Cyberpunk 1091500 poster
                        var cpPoster = http.GetAsync("https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/1091500/library_600x900_2x.jpg").GetAwaiter().GetResult();
                        Console.WriteLine($"[CYBERPUNK POSTER STATUS] {cpPoster.StatusCode}");
                    }
                }
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-view-modes", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"[TEST-VIEW-MODES] Initial mode: {_mainViewModel.SettingsVM.LibraryViewMode} (IsGrid={_mainViewModel.SettingsVM.IsGridView}, IsIcons={_mainViewModel.SettingsVM.IsIconsView}, IsList={_mainViewModel.SettingsVM.IsListView})");
                if (!_mainViewModel.SettingsVM.IsGridView || _mainViewModel.SettingsVM.LibraryViewMode != SettingsViewModel.ViewModePosterGrid)
                {
                    Console.WriteLine("[TEST-VIEW-MODES-ERROR] Expected initial mode to default to Poster Grid");
                    ExitApplication();
                    return;
                }

                _mainViewModel.SettingsVM.SetViewModeCommand.Execute(SettingsViewModel.ViewModeCompactIcons);
                Console.WriteLine($"[TEST-VIEW-MODES] After Compact Icons: {_mainViewModel.SettingsVM.LibraryViewMode} (IsGrid={_mainViewModel.SettingsVM.IsGridView}, IsIcons={_mainViewModel.SettingsVM.IsIconsView}, IsList={_mainViewModel.SettingsVM.IsListView})");
                if (!_mainViewModel.SettingsVM.IsIconsView || _mainViewModel.SettingsVM.LibraryViewMode != SettingsViewModel.ViewModeCompactIcons)
                {
                    Console.WriteLine("[TEST-VIEW-MODES-ERROR] Failed switching to Compact Icons");
                    ExitApplication();
                    return;
                }

                _mainViewModel.SettingsVM.SetViewModeCommand.Execute(SettingsViewModel.ViewModeDetailsList);
                Console.WriteLine($"[TEST-VIEW-MODES] After Details List: {_mainViewModel.SettingsVM.LibraryViewMode} (IsGrid={_mainViewModel.SettingsVM.IsGridView}, IsIcons={_mainViewModel.SettingsVM.IsIconsView}, IsList={_mainViewModel.SettingsVM.IsListView})");
                if (!_mainViewModel.SettingsVM.IsListView || _mainViewModel.SettingsVM.LibraryViewMode != SettingsViewModel.ViewModeDetailsList)
                {
                    Console.WriteLine("[TEST-VIEW-MODES-ERROR] Failed switching to Details List");
                    ExitApplication();
                    return;
                }

                _mainViewModel.SettingsVM.SetViewModeCommand.Execute(SettingsViewModel.ViewModePosterGrid);
                Console.WriteLine($"[TEST-VIEW-MODES] After Poster Grid: {_mainViewModel.SettingsVM.LibraryViewMode} (IsGrid={_mainViewModel.SettingsVM.IsGridView}, IsIcons={_mainViewModel.SettingsVM.IsIconsView}, IsList={_mainViewModel.SettingsVM.IsListView})");
                if (!_mainViewModel.SettingsVM.IsGridView || _mainViewModel.SettingsVM.LibraryViewMode != SettingsViewModel.ViewModePosterGrid)
                {
                    Console.WriteLine("[TEST-VIEW-MODES-ERROR] Failed switching to Poster Grid");
                    ExitApplication();
                    return;
                }

                // Backward compatibility normalization test
                _mainViewModel.SettingsVM.SetViewModeCommand.Execute("Icons");
                if (!_mainViewModel.SettingsVM.IsIconsView) { Console.WriteLine("[TEST-VIEW-MODES-ERROR] 'Icons' alias failed"); ExitApplication(); return; }
                _mainViewModel.SettingsVM.SetViewModeCommand.Execute("List");
                if (!_mainViewModel.SettingsVM.IsListView) { Console.WriteLine("[TEST-VIEW-MODES-ERROR] 'List' alias failed"); ExitApplication(); return; }
                _mainViewModel.SettingsVM.SetViewModeCommand.Execute("Grid");
                if (!_mainViewModel.SettingsVM.IsGridView) { Console.WriteLine("[TEST-VIEW-MODES-ERROR] 'Grid' alias failed"); ExitApplication(); return; }
                _mainViewModel.SettingsVM.SetViewModeCommand.Execute("invalid_xyz");
                if (!_mainViewModel.SettingsVM.IsGridView || _mainViewModel.SettingsVM.LibraryViewMode != SettingsViewModel.ViewModePosterGrid)
                {
                    Console.WriteLine("[TEST-VIEW-MODES-ERROR] Invalid mode fallback failed");
                    ExitApplication();
                    return;
                }

                Console.WriteLine("[TEST-VIEW-MODES-SUCCESS] All view mode transitions and Poster Grid defaults verified successfully!");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-updater", StringComparison.OrdinalIgnoreCase) ||
                e.Args[i].Equals("-test-updater", StringComparison.OrdinalIgnoreCase))
            {
                void LogOut(string msg)
                {
                    Console.WriteLine(msg);
                    LoggingService.Info("DevTest", msg);
                }

                LogOut($"[TEST-UPDATER] Current Version: {UpdateService.CurrentVersionDisplay} ({UpdateService.CurrentVersion})");
                
                // 1. Verify semantic version parsing
                var release1 = new GitHubReleaseInfo { TagName = "v1.0.1" };
                if (release1.ParsedVersion != new Version(1, 0, 1))
                {
                    LogOut($"[TEST-UPDATER-ERROR] Expected 1.0.1 but got {release1.ParsedVersion}");
                    ExitApplication();
                    return;
                }

                var release2 = new GitHubReleaseInfo { TagName = "v2.0.0-beta.1" };
                if (release2.ParsedVersion != new Version(2, 0, 0))
                {
                    LogOut($"[TEST-UPDATER-ERROR] Expected 2.0.0 but got {release2.ParsedVersion}");
                    ExitApplication();
                    return;
                }

                // 2. Verify asset detection
                var releaseWithAssets = new GitHubReleaseInfo
                {
                    TagName = "v1.1.0",
                    Assets = new List<GitHubReleaseAsset>
                    {
                        new() { Name = "TrayTrigger-v1.1.0-portable.zip", BrowserDownloadUrl = "http://example.com/zip", Size = 25000000 },
                        new() { Name = "TrayTrigger-v1.1.0-Setup.exe", BrowserDownloadUrl = "http://example.com/setup", Size = 28000000 }
                    }
                };
                if (releaseWithAssets.InstallerAsset?.Name != "TrayTrigger-v1.1.0-Setup.exe")
                {
                    LogOut("[TEST-UPDATER-ERROR] Failed finding InstallerAsset");
                    ExitApplication();
                    return;
                }
                if (releaseWithAssets.ZipAsset?.Name != "TrayTrigger-v1.1.0-portable.zip")
                {
                    LogOut("[TEST-UPDATER-ERROR] Failed finding ZipAsset");
                    ExitApplication();
                    return;
                }

                // 3. Test GitHub query (graceful 404 handling if repo not yet published)
                var result = Task.Run(() => UpdateService.Instance.CheckForUpdatesAsync()).GetAwaiter().GetResult();
                LogOut($"[TEST-UPDATER] CheckForUpdates result: Status={result.Status}, ErrorMessage={result.ErrorMessage ?? "(none)"}");

                // 4. Test Settings bindings
                if (!_mainViewModel.SettingsVM.AutoCheckForUpdates)
                {
                    LogOut("[TEST-UPDATER-ERROR] AutoCheckForUpdates should default to true");
                    ExitApplication();
                    return;
                }

                LogOut("[TEST-UPDATER-SUCCESS] All update service tests passed!");
                ExitApplication();
                return;
            }

            // --screenshot-sidebar-expanded <out.png>: the window with the sidebar open (brand mark and
            // name). The setting saves itself, so it's put back the way it was before exiting.
            if ((e.Args[i].Equals("--screenshot-sidebar-expanded", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-sidebar-expanded", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                bool wasExpanded = _mainViewModel.IsSidebarExpanded;
                _mainViewModel.IsSidebarExpanded = true;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                _mainViewModel.IsSidebarExpanded = wasExpanded;
                ExitApplication();
                return;
            }

            // --screenshot-crop <picture> <out-prefix>: Adjust Crop for a poster and a banner.
            if (e.Args[i].Equals("--screenshot-crop", StringComparison.OrdinalIgnoreCase) && i + 2 < e.Args.Length)
            {
                _skipSettingsSaveOnExit = true;
                var picture = IconExtractorService.LoadBitmapSafely(e.Args[i + 1])!;
                foreach (bool banner in new[] { false, true })
                {
                    var crop = new CropArtDialog(picture, e.Args[i + 1], banner);
                    crop.Show();
                    crop.UpdateLayout();
                    CaptureVisual(crop, 700, 600, $"{e.Args[i + 2]}-{(banner ? "banner" : "poster")}.png");
                    crop.Close();
                }
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-updater-dialog", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-updater-dialog", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                var mockRelease = new GitHubReleaseInfo
                {
                    TagName = "v1.1.0",
                    Name = "TrayTrigger v1.1.0 - Windows Setup & Auto-Update Engine",
                    // The shape release.yml gives a release: Highlights bullets with bold titles, then the commit list folded away.
                    Body = "## Highlights\n- **More than one category** - a game can now be in more than one category.\n- **Add Steam Genres** - every genre Steam lists, in one click.\n"
                         + "- **Game Details has just Close** - closing asks Save, Don't Save or Cancel.\n- **Refresh All Game Info** - fresh details for every game.\n"
                         + "- **A Media tab in Game Details** - trailers and screenshots.\n- **Cards act the same everywhere** - one hover lift.\n- **One Play button everywhere** - in every view.\n"
                         + "\n<details><summary>All changes</summary>\n\n- abc1234 Some commit\n</details>",
                    HtmlUrl = "https://github.com/stephenh678/TrayTrigger/releases/tag/v1.1.0",
                    Assets = new List<GitHubReleaseAsset>
                    {
                        new() { Name = "TrayTrigger-v1.1.0-Setup.exe", Size = 26588200 },
                        new() { Name = "TrayTrigger-v1.1.0-portable.zip", Size = 31200000 }
                    }
                };

                var dlg = new UpdateDialog(mockRelease);
                dlg.Show();
                dlg.UpdateLayout();
                CaptureVisual(dlg, 540, 360, targetPng);
                dlg.Close();
                ExitApplication();
                return;
            }

            // --screenshot-focus <Library|Tools|System|Settings|About> <tabs> <out-prefix>: presses Tab
            // <tabs> times through the real input pipeline and captures the window after each
            // press as <out-prefix>-NN.png, with the focused element's type and name in the log.
            // For checking that every stop shows a focus indicator.
            if ((e.Args[i].Equals("--screenshot-focus", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-focus", StringComparison.OrdinalIgnoreCase)) &&
                i + 3 < e.Args.Length)
            {
                var section = Enum.Parse<NavSection>(e.Args[i + 1], ignoreCase: true);
                // A count ("24") means that many Tabs; otherwise a list such as "Tab*22,Right,Down".
                var keys = new List<System.Windows.Input.Key>();
                foreach (string token in e.Args[i + 2].Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] parts = token.Split('*');
                    int repeat = parts.Length > 1 ? int.Parse(parts[1]) : 1;
                    var key = int.TryParse(parts[0], out int n) ? System.Windows.Input.Key.Tab : Enum.Parse<System.Windows.Input.Key>(parts[0], ignoreCase: true);
                    if (int.TryParse(parts[0], out n)) repeat = n;
                    keys.AddRange(Enumerable.Repeat(key, repeat));
                }
                int tabs = keys.Count;
                string prefix = e.Args[i + 3];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = section;
                _mainWindow.Show();
                _mainWindow.WindowState = WindowState.Normal;
                _mainWindow.Width = 960;
                _mainWindow.Height = 700;
                WindowThemeService.WhenContentRendered(_mainWindow, () =>
                {
                    // Keys sent through ProcessInput don't make the keyboard the "most recent input
                    // device", so WPF would suppress every FocusVisualStyle. Force it the way the
                    // Windows "always show focus rectangles" setting does.
                    typeof(System.Windows.Input.KeyboardNavigation)
                        .GetProperty("AlwaysShowFocusVisual", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                        ?.SetValue(null, true);
                    int pressed = 0;
                    var focusLog = new System.Text.StringBuilder();
                    var step = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                    step.Tick += (s, args) =>
                    {
                        if (pressed > 0)
                        {
                            var focused = System.Windows.Input.Keyboard.FocusedElement as FrameworkElement;
                            string what = focused == null ? "(nothing)" : $"{focused.GetType().Name} '{System.Windows.Automation.AutomationProperties.GetName(focused)}' {(focused as ContentControl)?.Content as string}";
                            focusLog.AppendLine($"{pressed:00} {keys[pressed - 1]}: {what}");
                            SaveWindowContentPng(_mainWindow, $"{prefix}-{pressed:00}.png");
                        }
                        if (pressed >= tabs)
                        {
                            step.Stop();
                            File.WriteAllText($"{prefix}-focus.txt", focusLog.ToString());
                            ExitApplication();
                            return;
                        }
                        pressed++;
                        _mainWindow.Activate();
                        SendTestKey(keys[pressed - 1]);
                    };
                    step.Start();
                });
                return;
            }

            // --screenshot-tooltip <Library|Tools|System|Settings|About> <text> <out.png>: a real screen
            // grab of the page with the tooltip of the first element whose tooltip contains <text>
            // open beside it. Tooltips are popups, so they never render into a RenderTargetBitmap.
            if ((e.Args[i].Equals("--screenshot-tooltip", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-tooltip", StringComparison.OrdinalIgnoreCase)) &&
                i + 3 < e.Args.Length)
            {
                var section = Enum.Parse<NavSection>(e.Args[i + 1], ignoreCase: true);
                string needle = e.Args[i + 2];
                string targetPng = e.Args[i + 3];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = section;
                _mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                _mainWindow.Left = 0;
                _mainWindow.Top = 0;
                _mainWindow.Width = 960;
                _mainWindow.Height = 700;
                _mainWindow.Show();
                WindowThemeService.WhenContentRendered(_mainWindow, () =>
                {
                    var open = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
                    open.Tick += (s, args) =>
                    {
                        open.Stop();
                        var target = FindVisualChild<FrameworkElement>(_mainWindow, fe => fe.IsVisible && fe.ToolTip is string t && t.Contains(needle, StringComparison.OrdinalIgnoreCase));
                        if (target == null)
                        {
                            _logger($"[screenshot-tooltip] No visible element has a tooltip containing '{needle}'.");
                            ExitApplication();
                            return;
                        }
                        target.BringIntoView();
                        _mainWindow.UpdateLayout();
                        var tip = new ToolTip { Content = target.ToolTip, PlacementTarget = target, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, IsOpen = true };
                        var grab = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                        grab.Tick += (s2, args2) =>
                        {
                            grab.Stop();
                            CaptureScreen(_mainWindow, targetPng);
                            tip.IsOpen = false;
                            ExitApplication();
                        };
                        grab.Start();
                    };
                    open.Start();
                });
                return;
            }

            // --screenshot-batch-menu <out.png>: a real screen grab (popups don't render into a
            // RenderTargetBitmap) of the poster grid with two cards selected and the batch
            // context menu open over the second one.
            if ((e.Args[i].Equals("--screenshot-batch-menu", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-batch-menu", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SettingsVM.LibraryViewMode = SettingsViewModel.ViewModePosterGrid;
                _mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                _mainWindow.Left = 0;
                _mainWindow.Top = 0;
                _mainWindow.Width = 1020;
                _mainWindow.Height = 700;
                _mainWindow.Show();
                var selected = _mainViewModel.FilteredGames.Cast<GameCardViewModel>().Take(2).ToList();
                foreach (var card in selected)
                {
                    _mainViewModel.SetCardSelected(card, true);
                }
                WindowThemeService.WhenContentRendered(_mainWindow, () =>
                {
                    var open = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                    open.Tick += (s, args) =>
                    {
                        open.Stop();
                        var target = FindVisualChild<Border>(_mainWindow, b => b.Name == "CardBorder" && ReferenceEquals(b.DataContext, selected.LastOrDefault()));
                        var menu = (ContextMenu)_mainWindow.LibraryPage.FindResource("GameBatchContextMenu");
                        menu.DataContext = _mainViewModel;
                        menu.PlacementTarget = target ?? (UIElement)_mainWindow;
                        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Center;
                        menu.IsOpen = true;
                        var grab = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                        grab.Tick += (s2, args2) =>
                        {
                            grab.Stop();
                            CaptureScreen(_mainWindow, targetPng);
                            menu.IsOpen = false;
                            ExitApplication();
                        };
                        grab.Start();
                    };
                    open.Start();
                });
                return;
            }

            // --screenshot-poster-details <view mode> <out-prefix>: "Show details on hover" in the given
            // poster view ("Poster Grid" or "Extra Large"), stepped through its states on the first
            // card - at rest, keyboard-focused, the setting switched off and back on under it, its
            // right-click menu open and closed, the same with Animation effects switched off mid-run,
            // and the setting off for the ordinary lift - as <out-prefix>-NN-<state>.png, with the
            // card's fade, art zoom and lift values per step in <out-prefix>-log.txt. Everything it
            // changes is put back before it exits, the window placement included.
            if ((e.Args[i].Equals("--screenshot-poster-details", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-poster-details", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string viewMode = e.Args[i + 1];
                string prefix = e.Args[i + 2];
                var settingsVm = _mainViewModel.SettingsVM;
                string previousMode = settingsVm.LibraryViewMode;
                bool previousDetails = settingsVm.PosterDetailsOnHover;
                bool previousMotion = Views.Motion.IsEnabled;
                var keptAtRest = settingsVm.PosterDetails;
                var previousKept = (keptAtRest.LauncherLogo, keptAtRest.Title, keptAtRest.Playtime);
                // The capture moves and resizes the window, and MainWindow copies its placement into
                // settings on every move - which the setters below then save. Put the user's back.
                var placementSettings = settingsVm.Settings;
                var placement = (placementSettings.MainWindowLeft, placementSettings.MainWindowTop, placementSettings.MainWindowWidth,
                    placementSettings.MainWindowHeight, placementSettings.MainWindowMaximized);
                _skipSettingsSaveOnExit = true;
                var log = new System.Text.StringBuilder();
                try
                {
                    _mainViewModel.CurrentSection = NavSection.Library;
                    settingsVm.LibraryViewMode = viewMode;
                    settingsVm.PosterDetailsOnHover = true;
                    _mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                    _mainWindow.WindowState = WindowState.Normal;
                    _mainWindow.Left = 0;
                    _mainWindow.Top = 0;
                    _mainWindow.Width = 1020;
                    _mainWindow.Height = 700;
                    _mainWindow.Show();
                    _mainWindow.Activate();
                    var heavyState = _mainViewModel.Library.HeavyStateLoad;
                    PumpDispatcher(TimeSpan.FromSeconds(10), () => heavyState.IsCompleted);
                    PumpDispatcher(TimeSpan.FromMilliseconds(800));

                    // A card with poster art, installed if there is one: the art zoom and the dimming
                    // are what there is to see.
                    var card = FindVisualChild<Border>(_mainWindow, b => b.Name == "CardBorder" && b.IsVisible && b.DataContext is GameCardViewModel { ShowPosterArt: true, IsUnavailable: false })
                        ?? FindVisualChild<Border>(_mainWindow, b => b.Name == "CardBorder" && b.IsVisible && b.DataContext is GameCardViewModel { ShowPosterArt: true })
                        // Compact Icons' cards are CardBorder too, so its focused Play button can be captured as well.
                        ?? FindVisualChild<Border>(_mainWindow, b => b.Name == "CardBorder" && b.IsVisible && b.DataContext is GameCardViewModel { IsUnavailable: false })
                        ?? FindVisualChild<Border>(_mainWindow, b => b.Name == "CardBorder" && b.IsVisible);
                    var cardVm = card?.DataContext as GameCardViewModel;
                    var fade = card == null ? null : FindVisualChild<FrameworkElement>(card, fe => fe.Name == "DetailsFade");
                    var shown = card == null ? null : FindVisualChild<FrameworkElement>(card, fe => fe.Name == "DetailsOpacity");
                    var art = card == null ? null : FindVisualChild<Grid>(card, g => g.Name == "PosterArt");
                    log.AppendLine($"Motion={Views.Motion.IsEnabled} card='{cardVm?.Name}' poster art={cardVm?.ShowPosterArt}");

                    int step = 0;
                    void Shot(string state)
                    {
                        step++;
                        double lift = (card?.RenderTransform as ScaleTransform)?.ScaleX ?? double.NaN;
                        double zoom = (art?.RenderTransform as ScaleTransform)?.ScaleX ?? double.NaN;
                        log.AppendLine($"{step:00} {state}: active={fade?.Tag} details={shown?.Opacity:0.##} artZoom={zoom:0.###} cardLift={lift:0.###}");
                        SaveWindowContentPng(_mainWindow, $"{prefix}-{step:00}-{state}.png");
                    }
                    void Settle() => PumpDispatcher(TimeSpan.FromMilliseconds(600));

                    Shot("rest");
                    if (card != null)
                    {
                        _mainWindow.Activate();
                        System.Windows.Input.Keyboard.Focus(card);
                        Settle();
                        Shot("focused");
                        settingsVm.PosterDetailsOnHover = false;
                        Settle();
                        Shot("off-focused");
                        System.Windows.Input.Keyboard.ClearFocus();
                        Settle();
                        Shot("off-rest");
                        settingsVm.PosterDetailsOnHover = true;
                        Settle();
                        Shot("on-again-rest");
                    }
                    if (cardVm != null)
                    {
                        cardVm.IsContextMenuOpen = true;
                        Settle();
                        Shot("menu-open");
                        cardVm.IsContextMenuOpen = false;
                        Settle();
                        Shot("menu-closed");

                        // Animation effects switched off mid-run. Read after 60 ms: a fade still
                        // running would show as a value between 0 and 1.
                        void Quick() => PumpDispatcher(TimeSpan.FromMilliseconds(60));
                        Views.Motion.IsEnabled = false;
                        Quick();
                        Shot("still-rest");
                        cardVm.IsContextMenuOpen = true;
                        Quick();
                        Shot("still-menu-open");
                        cardVm.IsContextMenuOpen = false;
                        Quick();
                        Shot("still-menu-closed");
                        Views.Motion.IsEnabled = previousMotion;
                        Settle();
                        Shot("motion-back-rest");

                        // The setting off: the old card lift, unchanged.
                        settingsVm.PosterDetailsOnHover = false;
                        cardVm.IsContextMenuOpen = true;
                        Settle();
                        Shot("normal-menu-open");
                        cardVm.IsContextMenuOpen = false;
                        Settle();
                        Shot("normal-menu-closed");

                        // Details on hover with the logo, title and playtime kept at rest
                        // (Settings > Library & Art): those stay, everything else waits.
                        settingsVm.PosterDetailsOnHover = true;
                        (keptAtRest.LauncherLogo, keptAtRest.Title, keptAtRest.Playtime) = (true, true, true);
                        Settle();
                        Shot("kept-rest");
                        log.AppendLine("   parts: " + string.Join(", ", FindVisualChildren<FrameworkElement>(card!)
                            .Where(fe => PosterDetailFade.GetPart(fe) != PosterDetailPart.None)
                            .Select(fe => $"{PosterDetailFade.GetPart(fe)}={fe.Opacity:0.##}")));
                        System.Windows.Input.Keyboard.Focus(card);
                        Settle();
                        Shot("kept-focused");
                        System.Windows.Input.Keyboard.ClearFocus();
                    }
                }
                catch (Exception ex)
                {
                    log.AppendLine(ex.ToString());
                }
                finally
                {
                    Views.Motion.IsEnabled = previousMotion;
                    (placementSettings.MainWindowLeft, placementSettings.MainWindowTop, placementSettings.MainWindowWidth,
                        placementSettings.MainWindowHeight, placementSettings.MainWindowMaximized) = placement;
                    (keptAtRest.LauncherLogo, keptAtRest.Title, keptAtRest.Playtime) = previousKept;
                    settingsVm.PosterDetailsOnHover = previousDetails;
                    settingsVm.LibraryViewMode = previousMode;
                    // Saved even when neither setter changed anything: the toggles mid-run already
                    // wrote the capture's placement to disk.
                    settingsVm.AutoSaveSettings();
                    File.WriteAllText($"{prefix}-log.txt", log.ToString());
                }
                ExitApplication();
                return;
            }

            // --screenshot-library <view mode> <out.png> [WxH]: the library as it is, in the given view
            // ("Poster Grid", "Extra Large", "Compact Icons", "Details List"), for the site and README.
            if ((e.Args[i].Equals("--screenshot-library", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-library", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string viewMode = e.Args[i + 1];
                string targetPng = e.Args[i + 2];
                _skipSettingsSaveOnExit = true;
                string previousMode = _mainViewModel.SettingsVM.LibraryViewMode;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SettingsVM.LibraryViewMode = viewMode;
                // "collections": a few demonstration collections on the games in this run only (never saved), and a
                // larger window, for the site's hero image.
                bool withCollections = e.Args.Any(a => a.Equals("collections", StringComparison.OrdinalIgnoreCase));
                if (withCollections)
                {
                    var demoCards = _mainViewModel.Library.Games.OrderBy(c => c.Name).ToList();
                    for (int n = 0; n < demoCards.Count; n++)
                    {
                        var demo = new List<string>();
                        if (n % 3 == 0) demo.Add("Co-op");
                        if (n % 4 == 1) demo.Add("With Discord");
                        if (n % 5 == 2) demo.Add("Family");
                        // "many": more collections than a narrow row holds, to see the strips share it and their arrows.
                        if (e.Args.Any(a => a.Equals("many", StringComparison.OrdinalIgnoreCase)))
                            demo.AddRange(["Weekend", "Racing Nights", "Story Games", "Kids", "Old Favorites"]);
                        demoCards[n].Game.Collections = demo;
                    }
                    // Twelve games make two full rows of six.
                    for (int n = demoCards.Count - 1; n >= 12; n--) _mainViewModel.Library.Games.Remove(demoCards[n]);
                    _mainViewModel.Library.RebuildCategories();
                }
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                // "narrow": the usual 960 wide even with collections, to see the tab row share a narrow window.
                bool narrow = e.Args.Any(a => a.Equals("narrow", StringComparison.OrdinalIgnoreCase));
                // "lifted": the second game that isn't a favorite as if its right-click menu were open - the lift and
                // heart pointing at it gives, which a capture can't do with the mouse.
                if (e.Args.Any(a => a.Equals("lifted", StringComparison.OrdinalIgnoreCase))
                    && _mainViewModel.Library.FilteredGames.Cast<GameCardViewModel>().Where(c => !c.IsFavorite).Skip(1).FirstOrDefault() is { } liftedCard)
                {
                    liftedCard.IsContextMenuOpen = true;
                    PumpDispatcher(TimeSpan.FromMilliseconds(400));
                    _mainWindow.UpdateLayout();
                }
                // "WxH": the window at that size instead.
                var sized = e.Args.Select(a => a.Split('x')).FirstOrDefault(p => p.Length == 2 && int.TryParse(p[0], out _) && int.TryParse(p[1], out _));
                if (sized != null) CaptureVisual(_mainWindow, int.Parse(sized[0]), int.Parse(sized[1]), targetPng);
                else CaptureVisual(_mainWindow, withCollections && !narrow ? 1380 : 960, withCollections && !narrow ? 900 : 700, targetPng);
                _mainViewModel.SettingsVM.LibraryViewMode = previousMode;
                ExitApplication();
                return;
            }

            // --test-display <info|hold|restore|switch> <out.txt> [seconds]: checks the display calls on this
            // PC, writing what happened to <out.txt>. info only reads (the modes, and whether Windows
            // would accept each - nothing is changed). hold sets a temporary mode and keeps it for
            // [seconds] so a harness can kill the process and check Windows put the display back.
            // restore asks for the desktop's own mode. switch runs the real service end to end: set,
            // check, put back, check. The mode used is one Windows has already said it would accept,
            // with the smallest change from the current one.
            if ((e.Args[i].Equals("--test-display", StringComparison.OrdinalIgnoreCase)) && i + 2 < e.Args.Length)
            {
                string action = e.Args[i + 1].ToLowerInvariant();
                string outFile = e.Args[i + 2];
                int seconds = i + 3 < e.Args.Length && int.TryParse(e.Args[i + 3], out int s) ? s : 20;
                var lines = new List<string>();
                try
                {
                    var backend = new Win32DisplayBackend();
                    string? device = backend.PrimaryDevice();
                    var current = device == null ? null : backend.Current(device);
                    lines.Add($"device={device} remote={backend.IsRemoteSession} current={current}");

                    DisplayMode? Candidate()
                    {
                        if (device == null || current is not { } now) return null;
                        return backend.Modes(device)
                            .Where(m => m != now && backend.Test(device, m) == DisplayChange.Ok)
                            .OrderBy(m => m.Width == now.Width && m.Height == now.Height ? 0 : 1)
                            .ThenBy(m => Math.Abs((long)m.Width * m.Height - (long)now.Width * now.Height))
                            .ThenBy(m => Math.Abs(m.RefreshHz - now.RefreshHz))
                            .Cast<DisplayMode?>().FirstOrDefault();
                    }

                    switch (action)
                    {
                        case "info":
                        {
                            var modes = device == null ? [] : backend.Modes(device);
                            int accepted = modes.Count(m => backend.Test(device!, m) == DisplayChange.Ok);
                            lines.Add($"modes={modes.Count} acceptedByWindows={accepted}");
                            lines.Add($"candidate={Candidate()}");
                            lines.Add($"attached={(device != null && backend.IsAttached(device))}");
                            lines.Add($"dpi awareness={GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext())} (0 unaware, 1 system, 2 per-monitor), system dpi={GetDpiForSystem()}");
                            break;
                        }
                        case "hold":
                        {
                            var pick = Candidate();
                            lines.Add($"candidate={pick}");
                            if (pick is { } mode && device != null)
                            {
                                lines.Add($"apply={backend.ApplyTemporary(device, mode)} now={backend.Current(device)}");
                                File.WriteAllLines(outFile, lines);
                                PumpDispatcher(TimeSpan.FromSeconds(seconds));
                                lines.Add($"released={backend.RestoreDefault(device)} now={backend.Current(device)}");
                            }
                            break;
                        }
                        case "restore":
                            if (device != null) lines.Add($"restore={backend.RestoreDefault(device)} now={backend.Current(device)}");
                            break;
                        case "monitors":
                            foreach (var m in backend.Monitors()) lines.Add($"monitor {m.Label} primary={m.IsPrimary} bounds={m.Bounds} id={m.Id}");
                            lines.Add("placements: " + string.Join(", ", backend.Placements().Select(p => $"{p.Device}@{p.X},{p.Y}")));
                            break;
                        case "layout-noop":
                            // The layout call with every monitor where it already is: nothing should move.
                            var placed = backend.Placements();
                            lines.Add($"before: {string.Join(", ", placed.Select(p => $"{p.Device}@{p.X},{p.Y}"))}");
                            lines.Add($"result={backend.SetLayout(placed)}");
                            lines.Add($"after:  {string.Join(", ", backend.Placements().Select(p => $"{p.Device}@{p.X},{p.Y}"))} current={(device == null ? null : backend.Current(device))}");
                            break;
                        case "holdservice":
                        {
                            // The real service, then wait: a harness kills this process to test the crash recovery.
                            var pick = Candidate();
                            lines.Add($"candidate={pick}");
                            if (pick is { } mode && device != null)
                            {
                                var game = new GameEntry { Id = "display-test", Name = "Display test", DisplayWidth = mode.Width, DisplayHeight = mode.Height, DisplayRefreshHz = mode.RefreshHz };
                                lines.Add($"begin={DisplayModeService.Shared.Begin(game)} now={backend.Current(device)}");
                                File.WriteAllLines(outFile, lines);
                                PumpDispatcher(TimeSpan.FromSeconds(seconds));
                                DisplayModeService.Shared.End(game.Id);
                                lines.Add($"ended now={backend.Current(device)}");
                            }
                            break;
                        }
                        case "recover":
                            DisplayModeService.Shared.RecoverIfNeeded();
                            if (device != null) lines.Add($"recovered now={backend.Current(device)}");
                            break;
                        case "switch":
                        {
                            var pick = Candidate();
                            lines.Add($"candidate={pick}");
                            if (pick is { } mode && device != null && current is { } before)
                            {
                                var game = new GameEntry { Id = "display-test", Name = "Display test", DisplayWidth = mode.Width, DisplayHeight = mode.Height, DisplayRefreshHz = mode.RefreshHz };
                                var service = DisplayModeService.Shared;
                                lines.Add($"begin={service.Begin(game)}");
                                PumpDispatcher(TimeSpan.FromSeconds(2));
                                lines.Add($"during={backend.Current(device)} ({(backend.Current(device) == mode ? "ok" : "WRONG")})");
                                service.End(game.Id);
                                PumpDispatcher(TimeSpan.FromSeconds(2));
                                lines.Add($"after={backend.Current(device)} ({(backend.Current(device) == before ? "ok" : "WRONG")})");
                            }
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    lines.Add("error=" + ex);
                }
                File.WriteAllLines(outFile, lines);
                ExitApplication();
                return;
            }

            // --test-editgame-monitor <out.txt>: opens Edit Game for a game that has a mode saved, switches the Monitor list
            // away and back through the real ComboBox, and writes what the Resolution and Refresh rate lists show each time,
            // to check the lists keep the chosen mode when the monitor changes (WPF clears a ComboBox's selection when its
            // items are replaced, and writes that back to the view model).
            if (e.Args[i].Equals("--test-editgame-monitor", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                var lines = new List<string>();
                try
                {
                    var monitors = DisplayModeService.Shared.AvailableMonitors();
                    var modes = DisplayModeService.Shared.AvailableModes();
                    var mode = modes[1];
                    var game = new GameEntry { Id = "t", Name = "Test", DisplayWidth = mode.Width, DisplayHeight = mode.Height, DisplayRefreshHz = mode.RefreshHz, DisplayMonitorId = monitors[0].Id };
                    var dialog = NewEditGameWindow(game, GameEditSection.Display);
                    dialog.Show();
                    dialog.UpdateLayout();
                    var vm = dialog.EditViewModel!;
                    var combo = FindVisualChild<ComboBox>(dialog, c => System.Windows.Automation.AutomationProperties.GetName(c) == "Monitor");
                    string State(string label) => $"{label}: monitor='{vm.SelectedMonitor.Label}' resolution='{vm.SelectedResolution.Label}' rate='{vm.SelectedRate?.Label}' (saved {mode})";
                    lines.Add(State("opened"));
                    combo!.SelectedIndex = 0;
                    PumpDispatcher(TimeSpan.FromMilliseconds(300));
                    lines.Add(State("main display chosen"));
                    combo.SelectedIndex = 1;
                    PumpDispatcher(TimeSpan.FromMilliseconds(300));
                    lines.Add(State("monitor 1 chosen"));
                    dialog.Close();
                }
                catch (Exception ex)
                {
                    lines.Add("error=" + ex);
                }
                File.WriteAllLines(e.Args[i + 1], lines);
                ExitApplication();
                return;
            }
            // --test-overlay <identify|dim> <out.png> <out.txt>: puts the overlay on this PC's screen and checks it: a
            // picture of the screen with it showing, whether it took the focus, and whether a click at its middle would
            // go through to what is under it. The dim case covers a block of the monitor, since there is only one.
            if (e.Args[i].Equals("--test-overlay", StringComparison.OrdinalIgnoreCase) && i + 3 < e.Args.Length)
            {
                string kind = e.Args[i + 1].ToLowerInvariant(), png = e.Args[i + 2], report = e.Args[i + 3];
                var lines = new List<string>();
                var backend = new Win32CursorBackend();
                var surface = new OverlayDimSurface();
                try
                {
                    var monitors = DisplayModeService.Shared.AvailableMonitors();
                    var main = monitors.First();
                    int? before = backend.Foreground()?.ProcessId;
                    ScreenRect covered;
                    if (kind == "identify")
                    {
                        MonitorIdentifier.Flash(monitors);
                        int w = Math.Min(900, main.Bounds.Right - main.Bounds.Left), h = Math.Min(480, main.Bounds.Bottom - main.Bounds.Top);
                        int l = main.Bounds.Left + (main.Bounds.Right - main.Bounds.Left - w) / 2, tp = main.Bounds.Top + (main.Bounds.Bottom - main.Bounds.Top - h) / 2;
                        covered = new ScreenRect(l, tp, l + w, tp + h);
                    }
                    else
                    {
                        covered = new ScreenRect(main.Bounds.Left + 200, main.Bounds.Top + 200, main.Bounds.Left + 1400, main.Bounds.Top + 900);
                        surface.Show([covered]);
                    }
                    PumpDispatcher(TimeSpan.FromMilliseconds(900));
                    lines.Add($"covering {covered} on {main.Label}");
                    lines.Add($"focus: foreground before={before} after={backend.Foreground()?.ProcessId} ({(before == backend.Foreground()?.ProcessId ? "not taken" : "CHANGED")})");
                    var middle = new System.Drawing.Point((covered.Left + covered.Right) / 2, (covered.Top + covered.Bottom) / 2);
                    var under = WindowFromPoint(middle);
                    var name = new System.Text.StringBuilder(256);
                    GetClassName(under, name, name.Capacity);
                    lines.Add($"window at its middle: class '{name}' ({(name.ToString() == "TrayTriggerOverlay" ? "the overlay would catch a click" : "clicks go through")})");
                    using (var bmp = new System.Drawing.Bitmap(main.Bounds.Right - main.Bounds.Left, main.Bounds.Bottom - main.Bounds.Top))
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(main.Bounds.Left, main.Bounds.Top, 0, 0, bmp.Size);
                        // Thumbnail: the full screenshot is large.
                        using var small = new System.Drawing.Bitmap(bmp, new System.Drawing.Size(bmp.Width / 3, bmp.Height / 3));
                        small.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    lines.Add($"saved {png}");
                }
                catch (Exception ex)
                {
                    lines.Add("error=" + ex);
                }
                finally
                {
                    surface.Hide();
                    PumpDispatcher(TimeSpan.FromMilliseconds(300));
                }
                File.WriteAllLines(report, lines);
                ExitApplication();
                return;
            }
            // --test-audio <info|switch> <out.txt>: checks the sound output calls on this PC. info lists the playback
            // devices and which has each job. switch sends a test game's sound to another device, checks it took,
            // puts it back through the real service, checks that, and in any case gives every job back to the device
            // that had it. The sound moves for about two seconds.
            if (e.Args[i].Equals("--test-audio", StringComparison.OrdinalIgnoreCase) && i + 2 < e.Args.Length)
            {
                string action = e.Args[i + 1].ToLowerInvariant();
                string outFile = e.Args[i + 2];
                var lines = new List<string>();
                var backend = new Win32AudioBackend();
                var originals = new Dictionary<AudioRole, string?>();
                foreach (AudioRole role in Enum.GetValues<AudioRole>()) originals[role] = backend.DefaultId(role);
                try
                {
                    var devices = backend.PlaybackDevices();
                    string NameOf(string? id) => devices.Where(d => d.Id == id).Select(d => d.Name).FirstOrDefault() ?? id ?? "none";
                    foreach (var d in devices) lines.Add($"device {d.Name} id={d.Id}");
                    foreach (var (role, id) in originals) lines.Add($"{role} -> {NameOf(id)}");
                    // "order": does what the service does, one role at a time, and says what every role is after each call, to
                    // show whether putting back one role moves another. The jobs go back to what they were at the end whatever happens.
                    if (action == "order")
                    {
                        var other = devices.Where(d => d.Id != originals[AudioRole.Console]).Cast<AudioDevice?>().FirstOrDefault();
                        if (other is not { } target) { lines.Add("only one playback device: nothing to switch to"); }
                        else
                        {
                            void Show(string when) => lines.Add($"{when}: " + string.Join(", ", Enum.GetValues<AudioRole>().Select(r => $"{r}={NameOf(backend.DefaultId(r))}")));
                            Show("start");
                            lines.Add($"SetDefault(headset, Console) -> {backend.SetDefault(target.Id, AudioRole.Console)}"); Show("after setting Console to the other device");
                            lines.Add($"SetDefault(headset, Multimedia) -> {backend.SetDefault(target.Id, AudioRole.Multimedia)}"); Show("after setting Multimedia to the other device");
                            PumpDispatcher(TimeSpan.FromSeconds(1));
                            lines.Add($"SetDefault(original, Console) -> {backend.SetDefault(originals[AudioRole.Console]!, AudioRole.Console)}"); Show("after putting Console back");
                            PumpDispatcher(TimeSpan.FromMilliseconds(500));
                            Show("half a second later");
                            if (backend.DefaultId(AudioRole.Multimedia) != originals[AudioRole.Multimedia])
                            {
                                lines.Add($"SetDefault(original, Multimedia) -> {backend.SetDefault(originals[AudioRole.Multimedia]!, AudioRole.Multimedia)}"); Show("after putting Multimedia back");
                            }
                        }
                    }
                    if (action == "switch")
                    {
                        var other = devices.Where(d => d.Id != originals[AudioRole.Console]).Cast<AudioDevice?>().FirstOrDefault();
                        if (other is not { } target) { lines.Add("only one playback device: nothing to switch to"); }
                        else
                        {
                            string path = Path.Combine(Path.GetTempPath(), "audio-test-" + Guid.NewGuid().ToString("N") + ".json");
                            var service = new AudioOutputService(backend, path);
                            var game = new GameEntry { Id = "audio-test", Name = "Audio test", AudioOutputDeviceId = target.Id };
                            lines.Add($"begin={service.Begin(game)} target={target.Name}");
                            PumpDispatcher(TimeSpan.FromSeconds(2));
                            foreach (AudioRole role in Enum.GetValues<AudioRole>()) lines.Add($"during {role} -> {NameOf(backend.DefaultId(role))}");
                            service.End(game.Id);
                            PumpDispatcher(TimeSpan.FromSeconds(1));
                            foreach (AudioRole role in Enum.GetValues<AudioRole>())
                                lines.Add($"after {role} -> {NameOf(backend.DefaultId(role))} ({(backend.DefaultId(role) == originals[role] ? "ok" : "WRONG")})");
                            lines.Add($"note removed={!File.Exists(path)}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    lines.Add("error=" + ex);
                }
                finally
                {
                    // Whatever happened: every job back to the device that had it.
                    foreach (var (role, id) in originals)
                    {
                        if (id != null && backend.DefaultId(role) != id) backend.SetDefault(id, role);
                    }
                }
                foreach (var (role, id) in originals) lines.Add($"final {role} -> {(backend.DefaultId(role) == id ? "unchanged" : "CHANGED")}");
                File.WriteAllLines(outFile, lines);
                ExitApplication();
                return;
            }
            // --test-rebar <out.txt> [exe,exe,...]: READS, never writes, the three NVIDIA Resizable BAR settings
            // (0x000F00BA, 0x000F00BB, 0x000F00FF) on the Global profile and on the profile NVIDIA has for each
            // executable, with where each value comes from, and says whether this process is elevated. For settling
            // what the Resizable BAR tweak has to set.
            if (e.Args[i].Equals("--test-rebar", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string outFile = e.Args[i + 1];
                string[] exes = i + 2 < e.Args.Length
                    ? e.Args[i + 2].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    : ["Cyberpunk2077.exe", "RDR2.exe", "HorizonZeroDawn.exe", "Gears5.exe", "ACValhalla.exe", "bfv.exe", "Borderlands3.exe",
                       "HITMAN3.exe", "DeadSpace.exe", "ForzaHorizon4.exe", "HogwartsLegacy.exe", "AlanWake2.exe", "ffxvi.exe",
                       "DeltaForce-Win64-Shipping.exe", "eldenring.exe", "Hellraiser-Win64-Shipping.exe"];
                var lines = new List<string>();
                uint[] ids = [0x000F00BA, 0x000F00BB, 0x000F00FF];
                try
                {
                    bool elevated = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
                        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                    lines.Add($"this process is elevated: {elevated}");
                    foreach (uint id in ids) lines.Add($"0x{id:X8} is '{NvApi.GetSettingName(id) ?? "(not known to the driver)"}'");
                    using var session = NvApi.Session.TryOpen(out string? error);
                    if (session == null)
                    {
                        lines.Add("could not open the driver's settings: " + error);
                    }
                    else
                    {
                        void Report(string label, IntPtr handle, NvApi.DrsProfileInfo info)
                        {
                            lines.Add($"{label}: profile '{info.ProfileName}' (NVIDIA's own: {info.IsPredefined}, {info.ApplicationCount} apps, {info.SettingCount} settings)");
                            foreach (uint id in ids)
                            {
                                var v = session.GetSetting(handle, id, out string? err);
                                lines.Add(v == null
                                    ? $"    0x{id:X8}: {(err == null ? "absent" : "unreadable: " + err)}"
                                    : $"    0x{id:X8}: 0x{v.CurrentValue:X8}, from {v.Origin}, NVIDIA's own value: {v.IsCurrentPredefined}");
                            }
                        }
                        var global = session.GetGlobalProfile(out IntPtr globalHandle, out error);
                        if (global == null) lines.Add("GLOBAL: could not be read: " + error);
                        else Report("GLOBAL", globalHandle, global);
                        foreach (string exe in exes)
                        {
                            var info = session.FindProfileForExecutable(exe, out IntPtr handle, out error);
                            if (info == null) lines.Add($"{exe}: no profile ({error ?? "NVIDIA has none"})");
                            else Report(exe, handle, info);
                        }
                    }
                }
                catch (Exception ex)
                {
                    lines.Add("error=" + ex);
                }
                File.WriteAllLines(outFile, lines);
                ExitApplication();
                return;
            }
            // --test-rebar-write <out.txt>: tries the Resizable BAR write the Aggressive profile makes, on the Global profile
            // (0x000F00BA = 1), saves it, reads it back, then puts back what was there and checks that. Run it once normally and
            // once elevated to see which step, if any, the driver refuses without administrator rights.
            if (e.Args[i].Equals("--test-rebar-write", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string outFile = e.Args[i + 1];
                const uint id = 0x000F00BA;
                var lines = new List<string>();
                try
                {
                    bool elevated = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
                        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                    lines.Add($"this process is elevated: {elevated}");
                    using var session = NvApi.Session.TryOpen(out string? error);
                    if (session == null)
                    {
                        lines.Add("could not open the driver's settings: " + error);
                    }
                    else
                    {
                        var global = session.GetGlobalProfile(out IntPtr handle, out error);
                        if (global == null)
                        {
                            lines.Add("could not read the Global profile: " + error);
                        }
                        else
                        {
                            string Read()
                            {
                                var v = session.GetSetting(handle, id, out string? err);
                                return v == null ? (err == null ? "absent" : "absent or unreadable (" + err + ")") : $"0x{v.CurrentValue:X8} from {v.Origin}";
                            }
                            var before = session.GetSetting(handle, id, out _);
                            lines.Add($"profile '{global.ProfileName}', before: {Read()}");

                            bool set = session.SetSetting(handle, id, 1, out error);
                            lines.Add($"SetSetting 0x{id:X8} = 1: {(set ? "ok" : "REFUSED: " + error)}");
                            bool saved = false;
                            if (set)
                            {
                                lines.Add($"read back before saving: {Read()}");
                                saved = session.Save(out error);
                                lines.Add($"Save: {(saved ? "ok" : "REFUSED: " + error)}");
                            }

                            // Put back what was there: the old value, or nothing.
                            if (set)
                            {
                                bool back = before != null
                                    ? session.SetSetting(handle, id, before.CurrentValue, out error)
                                    : session.DeleteSetting(handle, id, out error);
                                lines.Add($"put back ({(before != null ? "old value" : "delete")}): {(back ? "ok" : "FAILED: " + error)}");
                                if (saved)
                                {
                                    bool saved2 = session.Save(out error);
                                    lines.Add($"Save after putting back: {(saved2 ? "ok" : "FAILED: " + error)}");
                                }
                                lines.Add($"after: {Read()}");
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    lines.Add("error=" + ex);
                }
                File.WriteAllLines(outFile, lines);
                ExitApplication();
                return;
            }
            // --test-rebar-profile <out.txt>: like --test-rebar-write, but on a throwaway per-game profile for a made-up
            // executable (created, written, saved, read back, deleted, saved), to see whether that write needs administrator rights.
            if (e.Args[i].Equals("--test-rebar-profile", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string outFile = e.Args[i + 1];
                const uint id = 0x000F00BA;
                var lines = new List<string>();
                try
                {
                    bool elevated = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
                        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                    lines.Add($"this process is elevated: {elevated}");
                    using var session = NvApi.Session.TryOpen(out string? error);
                    if (session == null) lines.Add("could not open the driver's settings: " + error);
                    else
                    {
                        IntPtr profile = session.CreateProfileForExecutable("TrayTrigger rebar test", "tt-rebar-test.exe", out error);
                        lines.Add($"create a throwaway profile: {(profile != IntPtr.Zero ? "ok" : "REFUSED: " + error)}");
                        if (profile != IntPtr.Zero)
                        {
                            bool set = session.SetSetting(profile, id, 1, out error);
                            lines.Add($"SetSetting 0x{id:X8} = 1 on it: {(set ? "ok" : "REFUSED: " + error)}");
                            bool saved = false;
                            if (set)
                            {
                                var v = session.GetSetting(profile, id, out _);
                                lines.Add($"read back: {(v == null ? "absent" : "0x" + v.CurrentValue.ToString("X8"))}");
                                saved = session.Save(out error);
                                lines.Add($"Save: {(saved ? "ok" : "REFUSED: " + error)}");
                            }
                            bool deleted = session.DeleteProfile(profile, out error);
                            lines.Add($"delete the throwaway profile: {(deleted ? "ok" : "FAILED: " + error)}");
                            if (deleted || saved)
                            {
                                bool saved2 = session.Save(out error);
                                lines.Add($"Save after deleting: {(saved2 ? "ok" : "FAILED: " + error)}");
                            }
                        }
                        var check = session.FindProfileForExecutable("tt-rebar-test.exe", out _, out _);
                        lines.Add($"throwaway profile still there afterwards: {(check != null ? "YES (" + check.ProfileName + ")" : "no")}");
                    }
                }
                catch (Exception ex)
                {
                    lines.Add("error=" + ex);
                }
                File.WriteAllLines(outFile, lines);
                ExitApplication();
                return;
            }
            // --test-elevated <out.txt>: the real one-prompt elevated step, end to end. Sends a registry change that changes nothing
            // (the value System Responsiveness already has) together with Resizable BAR on the Global profile through
            // ElevatedHelper.Run - one administrator prompt, to be answered - reads it back, then does the same to take it out again
            // (a second prompt). If anything is left set at the end, one more step removes it.
            if (e.Args[i].Equals("--test-elevated", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string outFile = e.Args[i + 1];
                const uint id = PerformanceProfileService.NvResizableBarSettingId;
                const string key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                var lines = new List<string>();
                var drs = new NvApiDrsBackend();
                string ReadRebar()
                {
                    // Straight from a session: NvidiaGlobalSetting.Read asks the driver to name the setting first, and it won't name this one.
                    using var session = drs.OpenSession(out string? err);
                    var global = session?.GetGlobalProfile(out err);
                    if (session == null || global == null) return "unreadable: " + err;
                    var reading = session.GetSetting(global, id, out err);
                    return reading != null ? $"{reading.Value} ({reading.Origin})" : err != null ? "absent (" + err + ")" : "absent";
                }
                try
                {
                    lines.Add($"this process is elevated: {SystemTweaksService.IsElevated}");
                    var backend = new WindowsTweakBackend();
                    int? current = backend.ReadHklmDword(key, "SystemResponsiveness");
                    lines.Add($"SystemResponsiveness now: {current?.ToString() ?? "absent"}");
                    var noop = current is int v
                        ? new SystemTweaksService.RegFileEntry(key, "SystemResponsiveness", v, Microsoft.Win32.RegistryValueKind.DWord, Delete: false)
                        : new SystemTweaksService.RegFileEntry(key, "SystemResponsiveness", null, Microsoft.Win32.RegistryValueKind.None, Delete: true);
                    lines.Add($"Resizable BAR before: {ReadRebar()}");

                    var on = ElevatedHelper.Run([noop], [new NvidiaAdminOp(id, NvidiaAdminAction.Set, 1)]);
                    lines.Add($"step 1 (registry no-op + Resizable BAR on): registry ok={on.RegistryOk}, NVIDIA ok={on.NvidiaOk}, problem={on.Problem ?? "none"}");
                    lines.Add($"Resizable BAR after step 1: {ReadRebar()}");

                    var off = ElevatedHelper.Run([noop], [new NvidiaAdminOp(id, NvidiaAdminAction.Delete)]);
                    lines.Add($"step 2 (registry no-op + Resizable BAR removed): registry ok={off.RegistryOk}, NVIDIA ok={off.NvidiaOk}, problem={off.Problem ?? "none"}");
                    lines.Add($"Resizable BAR after step 2: {ReadRebar()}");

                    if (!ReadRebar().StartsWith("absent"))
                    {
                        var clean = ElevatedHelper.Run([], [new NvidiaAdminOp(id, NvidiaAdminAction.Delete)]);
                        lines.Add($"clean-up step: NVIDIA ok={clean.NvidiaOk}; Resizable BAR now: {ReadRebar()}");
                    }
                    lines.Add($"SystemResponsiveness at the end: {backend.ReadHklmDword(key, "SystemResponsiveness")?.ToString() ?? "absent"}");
                }
                catch (Exception ex)
                {
                    lines.Add("error=" + ex);
                }
                File.WriteAllLines(outFile, lines);
                ExitApplication();
                return;
            }
            // --test-cursor <info|clip|free|service> <out.txt> [seconds]: checks the mouse confinement on this PC.
            // info reads the current confinement. clip confines the mouse to the left half of the main monitor and
            // waits [seconds], so a harness can kill the process and see whether Windows frees the mouse. free
            // lifts any confinement. service runs the real service end to end with a test window as the game
            // (the monitor shrunk by 200 pixels, so the confinement shows on a single monitor): in front, another
            // program in front, back in front, then the end. Whatever happens, the mouse is freed at the end.
            if (e.Args[i].Equals("--test-cursor", StringComparison.OrdinalIgnoreCase) && i + 2 < e.Args.Length)
            {
                string action = e.Args[i + 1].ToLowerInvariant();
                string outFile = e.Args[i + 2];
                int seconds = i + 3 < e.Args.Length && int.TryParse(e.Args[i + 3], out int s) ? s : 20;
                var lines = new List<string>();
                var backend = new Win32CursorBackend();
                try
                {
                    var front = backend.Foreground();
                    lines.Add($"clip={backend.CurrentClip()} foreground={front?.ProcessId} monitor={(front is { } f ? backend.MonitorOf(f.Handle) : null)}");
                    switch (action)
                    {
                        case "clip":
                        {
                            var monitor = backend.MonitorOf(front!.Value.Handle)!.Value;
                            var half = new ScreenRect(monitor.Left, monitor.Top, monitor.Left + (monitor.Right - monitor.Left) / 2, monitor.Bottom);
                            lines.Add($"clipped={backend.Clip(half)} now={backend.CurrentClip()}");
                            File.WriteAllLines(outFile, lines);
                            PumpDispatcher(TimeSpan.FromSeconds(seconds));
                            break;
                        }
                        case "free":
                            lines.Add($"freed={backend.Clip(null)} now={backend.CurrentClip()}");
                            break;
                        case "service":
                        {
                            // The window in front belongs to someone else, and Windows won't let a background process take the
                            // front, so the checks use what is already there: the program in front is "the game", then its
                            // parent is "the game" (a launcher that started it), then an unrelated program is.
                            var service = new CursorLockService(new ShrunkMonitorCursor(backend));
                            var fg = backend.Foreground();
                            if (fg is not { } front2) { lines.Add("no foreground window"); break; }
                            int frontPid = front2.ProcessId;
                            int? parent = ParentOf(frontPid);
                            string Now(string label) => $"{label}: clip={backend.CurrentClip()}";
                            try
                            {
                                service.Track(new GameEntry { Id = "t1", Name = "In front", KeepMouseOnGameScreen = true }, frontPid);
                                lines.Add(Now("the program in front is the game (expect the monitor less 200 px)"));
                                service.Untrack("t1");
                                lines.Add(Now("the game ended (expect the whole monitor)"));
                                if (parent is { } p)
                                {
                                    service.Track(new GameEntry { Id = "t2", Name = "Parent", KeepMouseOnGameScreen = true }, p);
                                    lines.Add(Now($"its parent {p} is the game, the program in front started by it (expect the monitor less 200 px)"));
                                    service.Untrack("t2");
                                }
                                service.Track(new GameEntry { Id = "t3", Name = "Other", KeepMouseOnGameScreen = true }, Environment.ProcessId);
                                lines.Add(Now("an unrelated program is the game (expect the whole monitor)"));
                                service.Untrack("t3");
                            }
                            finally
                            {
                                service.ReleaseAll();
                            }
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    lines.Add("error=" + ex);
                }
                finally
                {
                    backend.Clip(null);
                }
                lines.Add($"final clip={backend.CurrentClip()}");
                File.WriteAllLines(outFile, lines);
                ExitApplication();
                return;
            }

            // --screenshot-playing <view mode> <text size %> <out.png>: the library at the given text size with
            // the first three visible cards marked as playing, to check where the PLAYING tag sits. Nothing
            // is saved; the text size is only applied to this run.
            if ((e.Args[i].Equals("--screenshot-playing", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-playing", StringComparison.OrdinalIgnoreCase)) &&
                i + 3 < e.Args.Length && int.TryParse(e.Args[i + 2], out int playingPercent))
            {
                string viewMode = e.Args[i + 1];
                string targetPng = e.Args[i + 3];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SettingsVM.LibraryViewMode = viewMode;
                Services.AppTypography.SystemPercent = playingPercent;
                Services.AppTypography.ApplyForTheme(null);
                _mainWindow.Show();
                var heavyState = _mainViewModel.Library.HeavyStateLoad;
                PumpDispatcher(TimeSpan.FromSeconds(10), () => heavyState.IsCompleted);
                PumpDispatcher(TimeSpan.FromMilliseconds(500));
                for (int marked = 0; marked < 3; marked++)
                {
                    var next = FindVisualChild<Border>(_mainWindow, b => b.Name == "CardBorder" && b.IsVisible && b.DataContext is GameCardViewModel { IsPlaying: false });
                    if (next?.DataContext is GameCardViewModel vm) vm.IsPlaying = true;
                }
                _mainWindow.UpdateLayout();
                PumpDispatcher(TimeSpan.FromMilliseconds(300));
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-select <view mode> <out.png>: the library in Select mode with the first
            // two visible cards checked, in the given view ("Poster Grid", "Extra Large",
            // "Compact Icons", "Details List").
            if ((e.Args[i].Equals("--screenshot-select", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-select", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string viewMode = e.Args[i + 1];
                string targetPng = e.Args[i + 2];
                string previousMode = _mainViewModel.SettingsVM.LibraryViewMode;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SettingsVM.LibraryViewMode = viewMode;
                foreach (var card in _mainViewModel.FilteredGames.Cast<GameCardViewModel>().Take(2))
                {
                    _mainViewModel.SetCardSelected(card, true);
                }
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                _mainViewModel.SettingsVM.LibraryViewMode = previousMode;
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-icons", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-icons", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string previousMode = _mainViewModel.SettingsVM.LibraryViewMode;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SettingsVM.LibraryViewMode = SettingsViewModel.ViewModeCompactIcons;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                _mainViewModel.SettingsVM.LibraryViewMode = previousMode;
                ExitApplication();
                return;
            }

            // --screenshot-list-fit <out.png>: the Details List after Size All Columns to Fit, then the widths put back.
            if (e.Args[i].Equals("--screenshot-list-fit", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SettingsVM.LibraryViewMode = SettingsViewModel.ViewModeDetailsList;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                // The availability check (NOT INSTALLED badges) runs after start: fit what the list will show.
                PumpDispatcher(TimeSpan.FromSeconds(3));
                _mainWindow.LibraryPage.SizeAllColumnsToFit();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                TrayTrigger.ViewModels.DetailsListColumns.Instance.Reset();
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-list", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-list", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string previousMode = _mainViewModel.SettingsVM.LibraryViewMode;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SettingsVM.LibraryViewMode = SettingsViewModel.ViewModeDetailsList;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                _mainViewModel.SettingsVM.LibraryViewMode = previousMode;
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-tools", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-tools", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                // The Tools page with sample tools that are never saved:
                // --screenshot-tools <file.png> [Large Icons|Small Icons|List] [select|lifted|fit]
                string targetPng = e.Args[i + 1];
                _skipSettingsSaveOnExit = true;
                if (i + 2 < e.Args.Length && !e.Args[i + 2].StartsWith("-", StringComparison.Ordinal))
                {
                    _mainViewModel.Settings.ToolsViewMode = ToolCatalog.NormalizeViewMode(e.Args[i + 2]);
                }
                string system = Environment.SystemDirectory;
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                // "real": the library's own tools with their own icons (run it on a copy, TRAYTRIGGER_CAPTURE_DATA), for the site.
                bool realTools = e.Args.Any(a => a.Equals("real", StringComparison.OrdinalIgnoreCase));
                if (!realTools) _mainViewModel.Tools.ReplaceToolsForCapture(new[]
                {
                    new ToolEntry { Name = "DLSS Swapper", TargetPath = System.IO.Path.Combine(system, "notepad.exe"), Category = "Graphics", IsFavorite = true, Hotkey = "Ctrl+Alt+D" },
                    new ToolEntry { Name = "MSI Afterburner", TargetPath = System.IO.Path.Combine(system, "calc.exe"), Category = "Graphics", RunAsAdmin = true, StartWithGames = true, CloseAfterGames = true },
                    new ToolEntry { Name = "Vortex", TargetPath = System.IO.Path.Combine(windows, "explorer.exe"), Category = "Mods", IsFavorite = true },
                    new ToolEntry { Name = "Discord", TargetPath = System.IO.Path.Combine(system, "cmd.exe"), Category = "Chat", CloseForGames = true, ReopenAfterGames = true },
                    new ToolEntry { Name = "Old Trainer", TargetPath = @"C:\Missing\trainer.exe", Category = "Mods" },
                });
                _mainViewModel.CurrentSection = NavSection.Tools;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                // "select" as the view argument's neighbour: two tools selected, for the selection bar.
                if (e.Args.Any(a => a.Equals("select", StringComparison.OrdinalIgnoreCase)))
                {
                    var list = _mainWindow.ToolsPage.ToolsList;
                    foreach (var item in list.Items.Cast<object>().Take(2)) list.SelectedItems.Add(item);
                    _mainWindow.UpdateLayout();
                }
                // "lifted": MSI Afterburner (not a favorite) as if its right-click menu were open - the Large Icons lift and
                // heart that pointing at it gives, which a capture can't do with the mouse.
                if (e.Args.Any(a => a.Equals("lifted", StringComparison.OrdinalIgnoreCase)))
                {
                    var card = _mainWindow.ToolsPage.ToolsList.Items.Cast<ToolCardViewModel>().First(t => t.Name == "MSI Afterburner");
                    card.IsContextMenuOpen = true;
                    var until = DateTime.Now.AddMilliseconds(400);
                    while (DateTime.Now < until)
                    {
                        _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                        System.Threading.Thread.Sleep(15);
                    }
                    _mainWindow.UpdateLayout();
                }
                // "fit": the List view after Size All Columns to Fit; the widths are put back after the capture.
                bool fit = e.Args.Any(a => a.Equals("fit", StringComparison.OrdinalIgnoreCase));
                if (fit)
                {
                    _mainWindow.ToolsPage.SizeAllColumnsToFit();
                    _mainWindow.UpdateLayout();
                }
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                if (fit) TrayTrigger.ViewModels.ToolListColumns.Instance.Reset();
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-tool-edit", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-tool-edit", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                // Edit Tool for a sample program that starts and closes with games; nothing is saved.
                // "bottom" scrolls to the Launch card's last options first:
                // --screenshot-tool-edit <file.png> [bottom] [games [collections]] [hotkey]
                string targetPng = e.Args[i + 1];
                _skipSettingsSaveOnExit = true;
                var tool = new ToolEntry
                {
                    Name = "MSI Afterburner",
                    TargetPath = System.IO.Path.Combine(Environment.SystemDirectory, "calc.exe"),
                    Category = "Graphics",
                    RunAsAdmin = true,
                    StartWithGames = true,
                    WaitBeforeGame = true,
                    CloseAfterGames = true
                };
                // "hotkey" opens it at the hotkey, outlined, as About's list of hotkeys does.
                bool showHotkey = e.Args.Any(a => a.Equals("hotkey", StringComparison.OrdinalIgnoreCase));
                var dlg = new ToolEditDialog(tool, ["Graphics"], _iconExtractorService, showHotkey);
                dlg.Show();
                dlg.UpdateLayout();
                if (showHotkey)
                {
                    dlg.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    dlg.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    dlg.UpdateLayout();
                }
                // "games" shows the With Games tab.
                if (e.Args.Any(a => a.Equals("games", StringComparison.OrdinalIgnoreCase)))
                {
                    ((ToolEditViewModel)dlg.DataContext).IsWithGamesTab = true;
                    // "collections" limits it to two, for Which Games' pills.
                    if (e.Args.Any(a => a.Equals("collections", StringComparison.OrdinalIgnoreCase)))
                        ((ToolEditViewModel)dlg.DataContext).OnlyForCollections = ["Play with Discord", "Co-op"];
                    dlg.UpdateLayout();
                }
                if (e.Args.Any(a => a.Equals("bottom", StringComparison.OrdinalIgnoreCase)))
                {
                    FindVisualChild<ScrollViewer>(dlg, sv => sv.IsVisible)?.ScrollToEnd();
                    dlg.UpdateLayout();
                }
                CaptureVisual(dlg, 620, 700, targetPng);
                dlg.Close();
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-theme-edit", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-theme-edit", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                // Edit Theme on the built-in Dark theme, which opens as a copy; nothing is saved. "green" first
                // changes the accent, to show the preview following it:
                // --screenshot-theme-edit [green|picker|hard|leaf|pill|extreme|customize|preview|closed|tall|random<N>] <file.png>
                // (leaf, pill and extreme set the corners, customize opens the per-kind list with a square poster, preview and
                // closed force the live preview panel open or shut, tall makes the window tall enough to show everything)
                string targetPng = e.Args.Skip(i + 1).FirstOrDefault(a => a.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) ?? e.Args[i + 1];
                _skipSettingsSaveOnExit = true;
                var editor = new TrayTrigger.ViewModels.ThemeEditorViewModel(
                    TrayTrigger.Services.Theming.ThemeService.Instance.Active, TrayTrigger.Services.Theming.ThemeService.Instance);
                if (e.Args.Any(a => a.Equals("green", StringComparison.OrdinalIgnoreCase)))
                {
                    editor.Accent.Hex = "#238636";
                    editor.Accent.CommitHex();
                }
                if (e.Args.Any(a => a.Equals("hard", StringComparison.OrdinalIgnoreCase)))
                {
                    // Text almost the color of the cards, to show which colors are marked as hard to read.
                    editor.Text.Hex = "#26262E";
                    editor.Text.CommitHex();
                }
                if (e.Args.Any(a => a.Equals("picker", StringComparison.OrdinalIgnoreCase)))
                {
                    // The color picker on its own, as it looks in the popup under a swatch.
                    var panel = new ColorPickerPanel { Color = editor.Accent.Color, OriginalColor = editor.Accent.Original, Suggestions = editor.Accent.Suggestions };
                    var host = new Window
                    {
                        Width = 280, Height = 340, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
                        Background = (System.Windows.Media.Brush)FindResource("BrushSurface"),
                        Content = new System.Windows.Controls.Border { Padding = new Thickness(12), Child = panel },
                    };
                    host.Show();
                    host.UpdateLayout();
                    CaptureVisual(host, 280, 340, targetPng);
                    host.Close();
                    ExitApplication();
                    return;
                }
                bool Has(string flag) => e.Args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));
                if (Has("leaf") || Has("pill") || Has("extreme"))
                {
                    editor.Corners.Shape = TrayTrigger.Services.Theming.ThemeCorners.Shapes.First(s => s.Id == (Has("leaf") ? "leaf" : Has("pill") ? "pill" : "rounded"));
                    editor.Corners.Roundness = Has("extreme") ? 14 : 6;
                }
                // random<N>: Randomize with seed N (random3, random12 ...), to see what a roll looks like
                if (e.Args.FirstOrDefault(a => a.StartsWith("random", StringComparison.OrdinalIgnoreCase) && int.TryParse(a.AsSpan(6), out _)) is { } roll)
                {
                    editor.Random = new Random(int.Parse(roll.AsSpan(6)));
                    editor.RandomizeCommand.Execute(null);
                }
                if (Has("customize"))
                {
                    editor.Corners.ShowCustomize = true;
                    editor.Corners.Posters.SelectedShape = editor.Corners.Posters.Choices.First(c => c.Id == "rounded");
                    editor.Corners.Posters.Step = 0;
                }
                var dlg = new ThemeEditDialog(editor);
                if (Has("preview")) editor.IsPreviewOpen = true;
                if (Has("closed")) editor.IsPreviewOpen = false;
                if (Has("tall")) dlg.Height = 1300;
                dlg.Show();
                dlg.UpdateLayout();
                CaptureVisual(dlg, (int)dlg.ActualWidth, (int)dlg.ActualHeight, targetPng);
                dlg.Close();
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-settings", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                var sv = FindVisualChild<ScrollViewer>(_mainWindow, s => s.ScrollableHeight > 0);
                sv?.ScrollToBottom();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-settings-top", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings-top", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.SettingsVM.SelectedTab = SettingsCategoryTab.General;
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-settings-diagnostics", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings-diagnostics", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.SettingsVM.SelectedTab = SettingsCategoryTab.Diagnostics;
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-settings-library", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings-library", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.SettingsVM.SelectedTab = SettingsCategoryTab.Library;
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            // --test-activity <out.txt>: Activity & History's live wiring in the real app, against the
            // capture run's in-memory history: a problem lights the dot, leads the tray tooltip, adds
            // the tray menu's first row, becomes one notification once no game is running (and
            // clicking it is routed to the page), and opening the page clears what was seen.
            if (e.Args[i].Equals("--test-activity", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string outFile = e.Args[i + 1];
                var results = new List<string>();
                bool ok = true;
                void Check(bool condition, string what) { results.Add($"{(condition ? "PASS" : "FAIL")} {what}"); ok &= condition; }
                _skipSettingsSaveOnExit = true;
                try
                {
                    InitializeTrayIcon();
                    InitializeActivityNotifications();
                    var activity = ActivityService.Current!;
                    Check(activity.AttentionCount == 0, "nothing needs attention at the start");

                    activity.Record(ActivityLevel.Problem, "Test Game: post-exit script failed (exit code 1)", subject: "Test Game", groupKey: "test.script");
                    PumpDispatcher(TimeSpan.FromMilliseconds(500));
                    Check(_mainViewModel.ActivityVM.HasAttention, "the bell's dot is lit");
                    Check(_trayIcon?.ToolTipText?.StartsWith("1 thing needs attention") == true, $"the tray tooltip leads with it ('{_trayIcon?.ToolTipText?.Split('\n')[0]}')");
                    // First after the search box, which stays the menu's first row so typing still works.
                    var rows = _trayIcon?.ContextMenu?.Items.OfType<System.Windows.Controls.MenuItem>().ToList() ?? [];
                    int attentionAt = rows.FindIndex(r => r.Header is string h && h.Contains("1 thing needs attention"));
                    bool firstAfterSearch = attentionAt == 0 || (attentionAt == 1 && rows[0] is TraySearchRow);
                    Check(firstAfterSearch, $"the tray menu's first row under the search box says so (at {attentionAt})");

                    bool toastShown = false;
                    PumpDispatcher(ActivityToastGather + TimeSpan.FromSeconds(2), () => toastShown = _lastToastOpensActivity);
                    Check(toastShown, "one notification after the gather window, with no game running");

                    _mainViewModel.CurrentSection = NavSection.Activity;
                    PumpDispatcher(TimeSpan.FromMilliseconds(500));
                    Check(activity.AttentionCount == 0, "opening the page marks the problem seen");
                    Check(!_mainViewModel.ActivityVM.HasAttention, "the dot goes out");
                    Check(_trayIcon?.ToolTipText?.Contains("need") != true, "the tooltip line goes");
                    Check(_mainViewModel.ActivityVM.Groups.Any(g => g.Text.StartsWith("Test Game")), "the entry stays in the history");
                }
                catch (Exception ex)
                {
                    Check(false, $"threw: {ex}");
                }
                File.WriteAllLines(outFile, results.Prepend(ok ? "[TEST-ACTIVITY-SUCCESS]" : "[TEST-ACTIVITY-FAILURE]"));
                ExitApplication();
                return;
            }

            // --screenshot-activity <out.png> [empty] [expanded]: Activity & History with sample entries
            // and a NEEDS ATTENTION item, recorded into the capture run's in-memory history (a capture
            // run never writes activity.json). "empty" shows the page with nothing recorded.
            if ((e.Args[i].Equals("--screenshot-activity", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-activity", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                bool empty = e.Args.Skip(i + 2).Any(a => a.Equals("empty", StringComparison.OrdinalIgnoreCase));
                bool expanded = e.Args.Skip(i + 2).Any(a => a.Equals("expanded", StringComparison.OrdinalIgnoreCase));
                // "played": only the Played row open, as the site shows it.
                bool playedOnly = e.Args.Skip(i + 2).Any(a => a.Equals("played", StringComparison.OrdinalIgnoreCase));
                // "narrow": the window at its minimum width, so the lines wrap and can be cropped large.
                bool narrow = e.Args.Skip(i + 2).Any(a => a.Equals("narrow", StringComparison.OrdinalIgnoreCase));
                _skipSettingsSaveOnExit = true;
                if (!empty && ActivityService.Current is { } activity)
                {
                    var readSample = activity.Record(ActivityLevel.Activity, "Updated to 1.6.1", detail: "From 1.6.0.");
                    var fixedSample = activity.Record(ActivityLevel.Critical, "Hades: couldn't put back Windows' multimedia scheduler settings", subject: "Hades",
                        detail: "Put Back on this page tries again. Windows Settings can also change them back by hand.", groupKey: "sample.fixed");
                    activity.MarkFixed([fixedSample.Id]);
                    var readScan = activity.Record(ActivityLevel.Activity, "The startup scan found 3 new games", detail: "Add them with Scan for Games on the Library page.");
                    // Two already read, so the capture shows read rows beside new ones.
                    activity.MarkRead([readSample.Id, readScan.Id]);
                    activity.Record(ActivityLevel.Activity, "Played Hades · 48m", subject: "Hades",
                        detail: "Played: from 18:02 to 18:50 · launched through Steam.\nProfile: Off · nothing changed.", groupKey: "played|hades");
                    activity.Record(ActivityLevel.Change, "Played Overwatch · 2h 17m", subject: "Overwatch",
                        detail: "Played: from 20:14 to 22:31 · launched through Battle.net · Battle.net closed after.\n"
                              + "Profile: Aggressive · changed: Ultimate Performance power plan · HDR on · NVIDIA power management: Prefer maximum performance · Windows' multimedia scheduler settings.\n"
                              + "Skipped: Resizable BAR, off in the BIOS · speakers already unmuted.\n"
                              + "Put back: everything.\n"
                              + "Game: kept on the 8 performance cores (CPUs 0-15) · exempt from Windows power throttling · DLSS 310.2.1 from NVIDIA.\n"
                              + "Scripts: pre-launch Example-CloseBackgroundApps.ps1 ran · closed Dropbox and Google Drive.\n"
                              + "Tools: Discord closed, opened again after · MSI Afterburner started, closed after · OneDrive wasn't running, nothing to close.",
                        groupKey: "played|ow");
                    for (int n = 0; n < 7; n++)
                        activity.Record(ActivityLevel.Problem, "Overwatch: post-exit script failed (exit code 1)", subject: "Overwatch",
                            detail: "close-apps.ps1. Test it from Edit Game; what it printed is in the log.", groupKey: "script.postexit|ow");
                    activity.Record(ActivityLevel.Critical, "Overwatch: couldn't put back the power plan", detail: "Put Back on this page tries again.",
                        groupKey: PerformanceProfileService.UnrestoredActivityKey);
                    activity.SetState(new AttentionItem(PerformanceProfileService.UnrestoredActivityKey, "The power plan wasn't put back",
                        "A Performance Profile changed it for a game and couldn't change it back afterwards.", "Put Back", () => { }, IsCritical: true));
                }
                _mainViewModel.ActivityVM.Refresh();
                if (expanded && _mainViewModel.ActivityVM.Groups.FirstOrDefault(g => g.Count > 1) is { } repeated) repeated.IsExpanded = true;
                // And a Played row, for its launch record with the section labels in bold.
                if ((expanded || playedOnly) && _mainViewModel.ActivityVM.Groups.FirstOrDefault(g => g.Text.StartsWith("Played Overwatch", StringComparison.Ordinal)) is { } played) played.IsExpanded = true;
                // Not through CurrentSection's setter alone: opening the page marks everything seen,
                // and the capture is meant to show the dot as a user would find it.
                _mainViewModel.CurrentSection = NavSection.Activity;
                if (narrow) _mainWindow.Width = _mainWindow.MinWidth;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, narrow ? 720 : 960, 750, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-play-stats <out.png> [week|month|year|all] [empty] [scroll] [wide] [game|games] [filter]: Play Stats with sample sessions for the
            // library's first games (made-up names when the library is empty), recorded into the capture run's in-memory log.
            if ((e.Args[i].Equals("--screenshot-play-stats", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-play-stats", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                var rest = e.Args.Skip(i + 2).Select(a => a.ToLowerInvariant()).ToList();
                bool empty = rest.Contains("empty");
                bool scroll = rest.Contains("scroll");
                bool wide = rest.Contains("wide"); // a wide window, for the hero's banner past its own shape
                _skipSettingsSaveOnExit = true;
                if (!empty) SeedPlayStatsSamples();
                _mainViewModel.PlayStatsVM.Range = rest.FirstOrDefault(a => a is "week" or "year" or "all") switch
                {
                    "week" => PlayStatsRange.Week,
                    "year" => PlayStatsRange.Year,
                    "all" => PlayStatsRange.AllTime,
                    _ => PlayStatsRange.Month,
                };
                _mainViewModel.CurrentSection = NavSection.PlayStats;
                // "prev": the period before this one (last month, last week), a whole period for the site.
                if (rest.Contains("prev") && _mainViewModel.PlayStatsVM.PreviousCommand.CanExecute(null)) _mainViewModel.PlayStatsVM.PreviousCommand.Execute(null);
                // "game": only the period's second game; "games": its second and third, as ticked in the filter.
                var picks = _mainViewModel.PlayStatsVM.Filter.Groups.SelectMany(g => g.Options).Skip(1).Take(rest.Contains("games") ? 2 : 1).Select(o => o.Key).ToArray();
                if (rest.Contains("game") || rest.Contains("games")) _mainViewModel.PlayStatsVM.ShowGames(picks);
                // "filter": the filter flyout open, captured from the screen (a popup is a window of its own).
                bool openFilter = rest.Contains("filter");
                if (openFilter)
                {
                    _mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                    _mainWindow.Left = 0;
                    _mainWindow.Top = 0;
                    _mainWindow.Width = 1100;
                    _mainWindow.Height = 900;
                    _mainWindow.Topmost = true;
                }
                // Setting it saves settings.json, so it's put back after the capture, as --screenshot-sidebar-expanded does.
                bool wasExpanded = _mainViewModel.IsSidebarExpanded;
                _mainViewModel.IsSidebarExpanded = true;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                // The posters and icons load on another thread after startup; the page binds them live.
                PumpDispatcher(TimeSpan.FromSeconds(3));
                if (scroll) FindVisualChild<ScrollViewer>(_mainWindow.PlayStatsPage, s => s.ScrollableHeight > 0)?.ScrollToBottom();
                _mainWindow.UpdateLayout();
                if (openFilter)
                {
                    _mainViewModel.PlayStatsVM.Filter.IsOpen = true;
                    PumpDispatcher(TimeSpan.FromSeconds(1));
                    CaptureScreen(_mainWindow, targetPng);
                }
                else CaptureVisual(_mainWindow, wide ? 1800 : 1100, 900, targetPng);
                _mainViewModel.IsSidebarExpanded = wasExpanded;
                ExitApplication();
                return;
            }

            // --screenshot-settings-performance <out.png> [offset]: the Launching tab,
            // scrolled to its end (where the default scripts block sits) or to a given offset.
            if ((e.Args[i].Equals("--screenshot-settings-performance", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings-performance", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                double? settingsScrollOffset = i + 2 < e.Args.Length && double.TryParse(e.Args[i + 2], out double parsedSettingsOffset) ? parsedSettingsOffset : null;
                _mainViewModel.SettingsVM.SelectedTab = SettingsCategoryTab.PerformanceTweaks;
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                var sv = FindVisualChild<ScrollViewer>(_mainWindow, s => s.ScrollableHeight > 0);
                if (settingsScrollOffset is double settingsOffset) sv?.ScrollToVerticalOffset(settingsOffset); else sv?.ScrollToBottom();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            // --test-settings-search-bench <out.txt> <query>: types the query into Settings' card search one
            // letter at a time and clears it, twice (the first round pays for JIT and templates), and
            // writes how long each keystroke took to settle - layout and highlight pass included.
            if ((e.Args[i].Equals("--test-settings-search-bench", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-test-settings-search-bench", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string targetTxt = e.Args[i + 1];
                string query = e.Args[i + 2];
                _mainViewModel.SettingsVM.SelectedTab = SettingsCategoryTab.General;
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();

                var report = new System.Text.StringBuilder();
                void Step(string text)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    _mainViewModel.SettingsVM.SettingsSearchText = text;
                    _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    _mainWindow.UpdateLayout();
                    report.AppendLine($"'{text}': {watch.Elapsed.TotalMilliseconds:0} ms");
                }
                for (int round = 1; round <= 2; round++)
                {
                    report.AppendLine($"-- round {round}");
                    for (int n = 1; n <= query.Length; n++) Step(query[..n]);
                    Step(string.Empty);
                }
                System.IO.File.WriteAllText(targetTxt, report.ToString());
                ExitApplication();
                return;
            }

            // --screenshot-about-search <out.png> <query>: About's card search, from its Overview tab.
            if ((e.Args[i].Equals("--screenshot-about-search", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-about-search", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.About;
                _mainViewModel.CurrentAboutSection = AboutSubSection.Overview;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                // Search once the page has been laid out, so the help topic rows it reads exist.
                _mainWindow.ChooseFirstSearchResult(e.Args[i + 2]);
                _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-settings-search <out.png> <query> [tab]: the card search typed on the General tab
            // (or the named one, e.g. Library), with its best match chosen: the page shows that card
            // on its own tab, outlined, with the words marked.
            if ((e.Args[i].Equals("--screenshot-settings-search", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings-search", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                // CaptureVisual resizes the window; an exit save would make that the user's placement.
                _skipSettingsSaveOnExit = true;
                _mainViewModel.SettingsVM.SelectedTab = i + 3 < e.Args.Length && Enum.TryParse<SettingsCategoryTab>(e.Args[i + 3], ignoreCase: true, out var searchTab)
                    ? searchTab
                    : SettingsCategoryTab.General;
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                // Chosen once the page is on screen, as from the window's search.
                _mainWindow.ChooseFirstSearchResult(e.Args[i + 2]);
                // Let the deferred pass (the jump, the outline and the marked words) run first.
                _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }


            // --test-global-search <out.txt> <query>: what the window's search lists for the query, and where
            // choosing the first result of each group goes (a game's details dialog is not opened here).
            // --test-search-coverage truth <out.tsv> | find <truth.tsv> <out.tsv> | land <truth.tsv> <out.tsv> <tabKey> <mechanism> <smart|everything>:
            // every setting and card through every search from a fresh start (tools/Test-SearchInventory.ps1 runs its inventory).
            if (e.Args[i].Equals("--test-search-coverage", StringComparison.OrdinalIgnoreCase) && i + 2 < e.Args.Length)
            {
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                PumpDispatcher(TimeSpan.FromMilliseconds(300));
                Action<TimeSpan, Func<bool>?> pump = (t, until) => PumpDispatcher(t, until);
                switch (e.Args[i + 1].ToLowerInvariant())
                {
                    case "truth": _mainWindow.WriteSearchCoverageTruth(e.Args[i + 2], pump); break;
                    case "find" when i + 3 < e.Args.Length: _mainWindow.WriteSearchCoverageFind(e.Args[i + 2], e.Args[i + 3], pump); break;
                    case "inventory": _mainWindow.WriteSearchInventory(e.Args[i + 2], pump); break;
                    case "land" when i + 6 < e.Args.Length: _mainWindow.WriteSearchCoverageLand(e.Args[i + 2], e.Args[i + 3], e.Args[i + 4], e.Args[i + 5], e.Args[i + 6], pump); break;
                }
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--test-global-search", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-test-global-search", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                _skipSettingsSaveOnExit = true;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                File.WriteAllLines(e.Args[i + 1], _mainWindow.DescribeGlobalSearch(e.Args[i + 2]));
                ExitApplication();
                return;
            }

            // --screenshot-tools-filter <out.png> [option keys...]: the Tools page with sample tools, the given filter
            // ticks on (a key such as status:favorite, or !status:hotkey for its opposite) and the flyout open.
            // A real screen grab, since a popup doesn't render into a RenderTargetBitmap.
            if ((e.Args[i].Equals("--screenshot-tools-filter", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-tools-filter", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _skipSettingsSaveOnExit = true;
                string system = Environment.SystemDirectory;
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                _mainViewModel.Tools.ReplaceToolsForCapture(new[]
                {
                    new ToolEntry { Name = "DLSS Swapper", TargetPath = System.IO.Path.Combine(system, "notepad.exe"), Category = "Graphics", IsFavorite = true, Hotkey = "Ctrl+Alt+D" },
                    new ToolEntry { Name = "MSI Afterburner", TargetPath = System.IO.Path.Combine(system, "calc.exe"), Category = "Graphics", RunAsAdmin = true, StartWithGames = true, CloseAfterGames = true },
                    new ToolEntry { Name = "Vortex", TargetPath = System.IO.Path.Combine(windows, "explorer.exe"), Category = "Mods", IsFavorite = true },
                    new ToolEntry { Name = "Discord", TargetPath = System.IO.Path.Combine(system, "cmd.exe"), Category = "Chat", CloseForGames = true, ReopenAfterGames = true },
                    new ToolEntry { Name = "Cleanup", TargetPath = System.IO.Path.Combine(system, "cleanup.ps1"), Category = "Chat" },
                    new ToolEntry { Name = "Xbox", AppId = "Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App", Category = "Chat" },
                    new ToolEntry { Name = "Old Trainer", TargetPath = @"C:\Missing\trainer.exe", Category = "Mods" },
                });
                // From a clean filter, so a capture never inherits ticks an earlier one left in the settings file.
                _mainViewModel.Tools.Filter.ClearAll();
                var wanted = e.Args.Skip(i + 2).ToHashSet(StringComparer.Ordinal);
                foreach (var option in _mainViewModel.Tools.Filter.Groups.SelectMany(g => g.Options))
                {
                    if (wanted.Contains(option.Key)) option.IsChecked = true;
                    else if (wanted.Contains("!" + option.Key)) option.IsExcluded = true;
                }
                _mainViewModel.CurrentSection = NavSection.Tools;
                _mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                _mainWindow.Left = 0;
                _mainWindow.Top = 0;
                _mainWindow.Width = 1020;
                _mainWindow.Height = 760;
                _mainWindow.Topmost = true;
                _mainWindow.Show();
                WindowThemeService.WhenContentRendered(_mainWindow, () =>
                {
                    var open = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                    open.Tick += (s1, a1) =>
                    {
                        open.Stop();
                        _mainViewModel.Tools.Filter.IsOpen = true;
                        var grab = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                        grab.Tick += (s2, a2) =>
                        {
                            grab.Stop();
                            CaptureScreen(_mainWindow, targetPng);
                            ExitApplication();
                        };
                        grab.Start();
                    };
                    open.Start();
                });
                return;
            }

            // --screenshot-library-filter <out.png> [typed words] [option keys...]: the Library with this PC's games, the
            // filter box holding the words (or nothing, for "-"), the given ticks on (rating:m, feature:coop, !feature:hdr)
            // and the Filters flyout open. A real screen grab, as --screenshot-tools-filter.
            if ((e.Args[i].Equals("--screenshot-library-filter", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-library-filter", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string typed = i + 2 < e.Args.Length && e.Args[i + 2] != "-" ? e.Args[i + 2] : string.Empty;
                var wanted = e.Args.Skip(i + 3).ToHashSet(StringComparer.Ordinal);
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                _mainWindow.Left = 0;
                _mainWindow.Top = 0;
                _mainWindow.Width = 1280;
                _mainWindow.Height = 900;
                _mainWindow.Topmost = true;
                _mainWindow.Show();
                WindowThemeService.WhenContentRendered(_mainWindow, () =>
                {
                    var open = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
                    open.Tick += (s1, a1) =>
                    {
                        open.Stop();
                        var filter = _mainViewModel.Library.Filter;
                        filter.ClearAll();
                        foreach (var option in filter.Groups.SelectMany(g => g.Options))
                        {
                            if (wanted.Contains(option.Key)) option.IsChecked = true;
                            else if (wanted.Contains("!" + option.Key)) option.IsExcluded = true;
                        }
                        _mainViewModel.Library.SearchText = typed;
                        filter.IsOpen = wanted.Count > 0 || typed.Length == 0;
                        var grab = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                        grab.Tick += (s2, a2) =>
                        {
                            grab.Stop();
                            // "end" scrolls the open flyout to its last groups.
                            if (wanted.Contains("end"))
                            {
                                foreach (var source in PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>())
                                    if (source.RootVisual is DependencyObject root)
                                        foreach (var scroller in FindVisualChildren<System.Windows.Controls.ScrollViewer>(root))
                                            if (scroller.ScrollableHeight > 0) scroller.ScrollToVerticalOffset(scroller.ScrollableHeight - 160);
                                _mainWindow.UpdateLayout();
                            }
                            var shot = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                            shot.Tick += (s3, a3) =>
                            {
                                shot.Stop();
                                CaptureScreen(_mainWindow, targetPng);
                                ExitApplication();
                            };
                            shot.Start();
                        };
                        grab.Start();
                    };
                    open.Start();
                });
                return;
            }

            // --screenshot-whatsnew <out.png> [after] [small]: the What's new window for this version, as it shows after an
            // update ("after") or from About; "small" is as it fits a 1366 x 768 screen.
            if ((e.Args[i].Equals("--screenshot-whatsnew", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-whatsnew", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                bool afterUpdate = e.Args.Any(a => a.Equals("after", StringComparison.OrdinalIgnoreCase));
                _skipSettingsSaveOnExit = true;
                var dialog = WhatsNewDialog.CreateForCapture(afterUpdate);
                if (dialog == null)
                {
                    _logger("[screenshot-whatsnew] WhatsNew.md has no section for the running version.");
                    ExitApplication();
                    return;
                }
                dialog.WindowStartupLocation = WindowStartupLocation.Manual;
                dialog.Left = 0;
                dialog.Top = 0;
                if (e.Args.Any(a => a.Equals("small", StringComparison.OrdinalIgnoreCase))) dialog.MaxHeight = 688;
                dialog.Show();
                PumpDispatcher(TimeSpan.FromMilliseconds(800));
                CaptureVisual(dialog, (int)Math.Max(dialog.ActualWidth, 400), (int)Math.Max(dialog.ActualHeight, 300), targetPng);
                dialog.Close();
                ExitApplication();
                return;
            }

            // --test-leave-clears <out.txt>: types a filter or search on each page, leaves it by the sidebar's
            // route (CurrentSection), and writes what each box holds afterwards.
            if ((e.Args[i].Equals("--test-leave-clears", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-test-leave-clears", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                _skipSettingsSaveOnExit = true;
                _mainWindow.Show();
                PumpDispatcher(TimeSpan.FromSeconds(1));
                var report = new System.Text.StringBuilder();
                void Leave(NavSection page, Action type, Func<string> read)
                {
                    _mainViewModel.CurrentSection = page;
                    PumpDispatcher(TimeSpan.FromMilliseconds(200));
                    type();
                    string typed = read();
                    _mainViewModel.CurrentSection = page == NavSection.About ? NavSection.Library : NavSection.About;
                    PumpDispatcher(TimeSpan.FromMilliseconds(200));
                    report.AppendLine($"{page}: typed '{typed}', after leaving '{read()}'");
                }
                Leave(NavSection.Library, () => _mainViewModel.SearchText = "star", () => _mainViewModel.SearchText);
                Leave(NavSection.Tools, () => _mainViewModel.Tools.SearchText = "epic", () => _mainViewModel.Tools.SearchText);
                Leave(NavSection.Activity, () => _mainViewModel.ActivityVM.SearchText = "launch", () => _mainViewModel.ActivityVM.SearchText);
                Leave(NavSection.Settings, () => _mainViewModel.SettingsVM.SettingsSearchText = "tray", () => _mainViewModel.SettingsVM.SettingsSearchText);
                Leave(NavSection.System, () => _mainViewModel.SystemVM.SystemSearchText = "gpu", () => _mainViewModel.SystemVM.SystemSearchText);
                Leave(NavSection.About, () => _mainViewModel.AboutSearchText = "hotkey", () => _mainViewModel.AboutSearchText);
                File.WriteAllText(e.Args[i + 1], report.ToString());
                ExitApplication();
                return;
            }

            // --test-global-search-keys <out.txt> [Library|Tools|Settings|About|System|Activity]: presses Ctrl+K, Esc and
            // Ctrl+K again as real key events on the page and writes whether the search was open after each.
            if ((e.Args[i].Equals("--test-global-search-keys", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-test-global-search-keys", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetTxt = e.Args[i + 1];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = i + 2 < e.Args.Length && Enum.TryParse<NavSection>(e.Args[i + 2], ignoreCase: true, out var keysPage)
                    ? keysPage
                    : NavSection.Library;
                // Search everything's keys: with Smart Search on, Ctrl+K would open that instead. Each pick below saves the
                // settings (its recent searches), so the switch is put back, and saved, when the check ends.
                bool askWas = _mainViewModel.Settings.AskEnabled;
                _mainViewModel.Settings.AskEnabled = false;
                _mainWindow.Topmost = true;
                _mainWindow.Show();
                _mainWindow.Activate();
                PumpDispatcher(TimeSpan.FromSeconds(2));
                var report = new System.Text.StringBuilder();
                string Focused() => System.Windows.Input.Keyboard.FocusedElement?.GetType().Name ?? "null";
                void Tap(string label, params byte[] keys)
                {
                    foreach (byte key in keys) keybd_event(key, 0, 0, UIntPtr.Zero);
                    foreach (byte key in keys.Reverse()) keybd_event(key, 0, 2, UIntPtr.Zero);
                    PumpDispatcher(TimeSpan.FromMilliseconds(600));
                    report.AppendLine($"{label}: open={_mainWindow.GlobalSearchIsOpen}, focus={Focused()}, active={_mainWindow.IsActive}");
                }
                report.AppendLine($"start: open={_mainWindow.GlobalSearchIsOpen}, focus={Focused()}, active={_mainWindow.IsActive}");
                Tap("Ctrl+K", 0x11, 0x4B);
                Tap("Esc", 0x1B);
                Tap("Ctrl+K again", 0x11, 0x4B);
                Tap("Esc", 0x1B);
                Tap("Ctrl+K third", 0x11, 0x4B);
                Tap("Ctrl+K while open", 0x11, 0x4B);
                Tap("Esc", 0x1B);
                // Choosing a result with Enter, then asking again from where it took us.
                foreach (string query in new[] { "epic", "launch", "about" })
                {
                    Tap("Ctrl+K", 0x11, 0x4B);
                    _mainWindow.SetGlobalSearchText(query);
                    Tap($"Enter on '{query}'", 0x0D);
                    report.AppendLine($"   section={_mainViewModel.CurrentSection}");
                    Tap("Ctrl+K after choosing", 0x11, 0x4B);
                    Tap("Esc", 0x1B);
                    _mainViewModel.CurrentSection = NavSection.Library;
                    PumpDispatcher(TimeSpan.FromMilliseconds(300));
                }
                // A game opens its Game Details (a dialog); closing it, the search must still answer.
                _mainViewModel.CurrentSection = NavSection.Library;
                Tap("Ctrl+K", 0x11, 0x4B);
                _mainWindow.SetGlobalSearchText("star");
                var closeDialog = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                closeDialog.Tick += (_, _) =>
                {
                    closeDialog.Stop();
                    var dialog = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w != _mainWindow && w.IsVisible);
                    report.AppendLine($"   dialog={dialog?.GetType().Name ?? "none"}");
                    dialog?.Close();
                };
                closeDialog.Start();
                Tap("Enter on game 'star'", 0x0D);
                PumpDispatcher(TimeSpan.FromSeconds(4));
                report.AppendLine($"   after dialog: open={_mainWindow.GlobalSearchIsOpen}, focus={Focused()}, active={_mainWindow.IsActive}");
                Tap("Ctrl+K after the dialog", 0x11, 0x4B);
                if (askWas)
                {
                    _mainViewModel.Settings.AskEnabled = true;
                    _mainViewModel.SettingsVM.AutoSaveSettings();
                }
                File.WriteAllText(targetTxt, report.ToString());
                ExitApplication();
                return;
            }

            // --screenshot-ask-vectors <out.bin>: Help's passages and the phrasings read by the larger model the matching model is
            // aligned to (snowflake-arctic-embed-m-v1.5, from the repo's .ask-model\arctic-m-v15), written as the stored
            // numbers TrayTrigger ships (Services\Ask\AskStoredVectors.bin). Run it after Help or a setting's label changes.
            if ((e.Args[i].Equals("--screenshot-ask-vectors", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-ask-vectors", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string target = e.Args[i + 1];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.Settings.AskEnabled = true;
                _mainViewModel.CurrentSection = NavSection.Library;
                // The model reads on this thread for about a minute: a window on screen would show "Not Responding" beside
                // the user's own TrayTrigger. Laid out off screen and out of the taskbar instead; nothing here needs it seen.
                _mainWindow.ShowInTaskbar = false;
                _mainWindow.ShowActivated = false;
                _mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                _mainWindow.Left = -32000;
                _mainWindow.Top = -32000;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                var tweaks = _mainViewModel.SystemVM.LoadTweaksAsync();
                for (int wait = 0; wait < 100 && !tweaks.IsCompleted; wait++) PumpDispatcher(TimeSpan.FromMilliseconds(100));
                string root = AppContext.BaseDirectory;
                while (root.Length > 3 && !File.Exists(Path.Combine(root, "TrayTrigger.csproj"))) root = Path.GetDirectoryName(root)!;
                string big = Path.Combine(root, ".ask-model", "arctic-m-v15");
                var texts = _mainWindow.AskStoredTexts().Distinct().ToList();
                var timer = System.Diagnostics.Stopwatch.StartNew();
                using (var model = TrayTrigger.Services.Ask.AskModel.LoadStoredSide(Path.Combine(big, "model.onnx"), Path.Combine(big, "vocab.txt")))
                    TrayTrigger.Services.Ask.AskStoredVectors.Write(target, texts.Select(t => (t, model.Embed(t))).ToList());
                LoggingService.Info("Ask", $"Stored numbers for {texts.Count} texts written to {target} in {timer.Elapsed.TotalSeconds:0} s.");
                ExitApplication();
                return;
            }

            // --test-spelling <in.txt> <out.tsv>: each line of in.txt as typed, and what the typo fix makes of it with this PC's
            // own words (games, tools, settings, Help), so a word fixed that shouldn't be is seen before a release.
            if (e.Args[i].Equals("--test-spelling", StringComparison.OrdinalIgnoreCase) && i + 2 < e.Args.Length)
            {
                string input = e.Args[i + 1], output = e.Args[i + 2];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.Settings.AskEnabled = true;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainWindow.ShowInTaskbar = false;
                _mainWindow.ShowActivated = false;
                _mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                _mainWindow.Left = -32000;
                _mainWindow.Top = -32000;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                var tweaks = _mainViewModel.SystemVM.LoadTweaksAsync();
                for (int wait = 0; wait < 100 && !tweaks.IsCompleted; wait++) PumpDispatcher(TimeSpan.FromMilliseconds(100));
                var lines = File.ReadAllLines(input).Where(l => l.Trim().Length > 0)
                    .Select(l => l + "\t" + (_mainWindow.SpellSearch(l) ?? "-"));
                File.WriteAllLines(output, lines);
                ExitApplication();
                return;
            }

            // --test-idle-cost <out.txt> [memory|pages|steps|game]: what TrayTrigger costs with nothing going on: its processor time with the window
            // on screen, hidden, and hidden in efficiency mode as during a game. With "memory": what it holds before, during and after
            // Smart Search, whose models are let go of when its panel closes. With "pages": after each round of every page and Game
            // Details for eight games, then with the pictures let go of as a game start does.
            // With "steps": what each page and Smart Search leaves behind, then a game's start and end. With "game": Smart Search once, then the same.
            if (e.Args[i].Equals("--test-idle-cost", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string targetTxt = e.Args[i + 1];
                bool memory = e.Args.Contains("memory");
                _skipSettingsSaveOnExit = true;
                TrayTrigger.Views.GamepadNavigator.IgnoreRealControllers = true;
                using var self = System.Diagnostics.Process.GetCurrentProcess();
                void Line(string text) => File.AppendAllText(targetTxt, text + Environment.NewLine);
                void Cpu(string what, double seconds)
                {
                    PumpDispatcher(TimeSpan.FromSeconds(3));
                    self.Refresh();
                    var from = self.TotalProcessorTime;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    PumpDispatcher(TimeSpan.FromSeconds(seconds));
                    self.Refresh();
                    Line($"{what}: {(self.TotalProcessorTime - from).TotalSeconds / clock.Elapsed.TotalSeconds * 100:0.00}% of one core");
                }
                void Memory(string what)
                {
                    self.Refresh();
                    Line($"{what}: committed {self.PrivateMemorySize64 / 1048576} MB, in RAM {self.WorkingSet64 / 1048576} MB, .NET heap {GC.GetTotalMemory(false) / 1048576} MB");
                }
                File.WriteAllText(targetTxt, "");
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainWindow.Show();
                PumpDispatcher(TimeSpan.FromSeconds(8));
                if (e.Args.Contains("steps") || e.Args.Contains("game"))
                {
                    long last = 0;
                    void Step(string what)
                    {
                        PumpDispatcher(TimeSpan.FromMilliseconds(300));
                        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                        PumpDispatcher(TimeSpan.FromMilliseconds(700));
                        Ram(what);
                    }
                    void Ram(string what)
                    {
                        self.Refresh();
                        long own = OwnMemoryInRam();
                        Line($"{what,-34} own {own / 1048576,4} MB ({(own - last) / 1048576:+0;-0;0}), in RAM {self.WorkingSet64 / 1048576,4} MB, .NET {GC.GetTotalMemory(false) / 1048576} MB");
                        last = own;
                    }
                    Step("started");
                    foreach (var section in Enum.GetValues<NavSection>().Where(x => x != NavSection.Library && !e.Args.Contains("game")))
                    {
                        _mainViewModel.CurrentSection = section;
                        PumpDispatcher(TimeSpan.FromSeconds(1.5));
                        _mainViewModel.CurrentSection = NavSection.Library;
                        Step(section.ToString());
                    }
                    _mainViewModel.Settings.AskEnabled = true;
                    for (int round = 1; round <= (e.Args.Contains("game") ? 1 : 3); round++)
                    {
                        _mainWindow.OpenAskOrSearch();
                        PumpDispatcher(TimeSpan.FromSeconds(60), () => _mainWindow.AskModelsReadyForCapture);
                        PumpDispatcher(TimeSpan.FromSeconds(1));
                        if (round == 1) Ram("Smart Search, open");
                        _mainWindow.AskPanel.Close();
                        PumpDispatcher(TimeSpan.FromSeconds(1));
                        Step($"Smart Search {round}, closed");
                    }
                    _mainWindow.Hide();
                    PumpDispatcher(TimeSpan.FromSeconds(1));
                    Ram("hidden");
                    // This runs before the app makes its own.
                    _whilePlaying ??= new WhilePlaying(ReleasePictures, RestorePicturesAsync, WhilePlaying.SetEfficiencyMode, WindowInFront, LibraryInView);
                    // As a game does it: the pictures go, and five seconds on the memory is handed back.
                    _whilePlaying.GameStarted(self);
                    PumpDispatcher(TimeSpan.FromSeconds(4));
                    Ram("a game runs, 4 s");
                    PumpDispatcher(TimeSpan.FromSeconds(3));
                    Ram("7 s");
                    PumpDispatcher(TimeSpan.FromSeconds(20));
                    Ram("27 s");
                    var pictures = System.Diagnostics.Stopwatch.StartNew();
                    _whilePlaying.SessionEnded(self);
                    PumpDispatcher(TimeSpan.FromSeconds(20), () => _whilePlaying.Restored.IsCompleted);
                    Ram($"game ended, pictures in {pictures.ElapsedMilliseconds} ms");
                    var back = System.Diagnostics.Stopwatch.StartNew();
                    _mainWindow.Show();
                    _mainWindow.UpdateLayout();
                    Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    Ram($"window back after {back.ElapsedMilliseconds} ms");
                }
                else if (e.Args.Contains("pages"))
                {
                    Memory("started");
                    for (int round = 1; round <= 4; round++)
                    {
                        foreach (var section in Enum.GetValues<NavSection>())
                        {
                            _mainViewModel.CurrentSection = section;
                            PumpDispatcher(TimeSpan.FromMilliseconds(500));
                        }
                        _mainViewModel.CurrentSection = NavSection.Library;
                        Memory($"pages {round}");
                        foreach (var card in _mainViewModel.Games.Take(8).ToList())
                        {
                            var details = new GameDetailsDialog(new GameDetailsViewModel(card.Game, new SteamMetadataService(), new SteamSearchService(), editHost: DiagnosticEditHost()));
                            details.Show();
                            PumpDispatcher(TimeSpan.FromMilliseconds(700));
                            details.Close();
                        }
                        PumpDispatcher(TimeSpan.FromMilliseconds(500));
                        Memory($"Game Details {round}");
                    }
                    _mainWindow.Hide();
                    var (pictures, bytes) = ReleasePictures();
                    PumpDispatcher(TimeSpan.FromSeconds(1));
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                    PumpDispatcher(TimeSpan.FromSeconds(2));
                    Memory($"hidden, {pictures} pictures let go of ({bytes / 1048576} MB), as when a game starts");
                    WhilePlaying.SetEfficiencyMode(true);
                    Cpu("hidden, efficiency mode, after all that", 8);
                    Memory("then");
                    // "hold": stays open for a look at what is still in memory (dotnet-gcdump).
                    if (e.Args.Contains("hold")) { Line("holding " + Environment.ProcessId); PumpDispatcher(TimeSpan.FromSeconds(40)); }
                }
                else if (!memory)
                {
                    Cpu("on screen", 8);
                    _mainWindow.Hide();
                    Cpu("hidden", 10);
                    WhilePlaying.SetEfficiencyMode(true);
                    Cpu("hidden, efficiency mode", 10);
                }
                else
                {
                    _mainViewModel.Settings.AskEnabled = true;
                    Memory("before Smart Search");
                    for (int round = 1; round <= 4; round++)
                    {
                        _mainWindow.OpenAskOrSearch();
                        PumpDispatcher(TimeSpan.FromSeconds(60), () => _mainWindow.AskModelsReadyForCapture);
                        PumpDispatcher(TimeSpan.FromSeconds(1));
                        Memory($"open {round}");
                        _mainWindow.AskPanel.Close();
                        PumpDispatcher(TimeSpan.FromSeconds(2));
                        Memory($"closed {round}");
                    }
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                    PumpDispatcher(TimeSpan.FromSeconds(1));
                    Memory("after a full collection, as when a game starts");
                    if (e.Args.Contains("hold")) { Line("holding " + Environment.ProcessId); PumpDispatcher(TimeSpan.FromSeconds(40)); }
                }
                ExitApplication();
                return;
            }

            // --screenshot-ask <out-prefix> <text> [text...]: Ask TrayTrigger open over the Library (turned on for this run
            // only) with each text typed; <prefix>-N.png for each, and <prefix>.txt listing every line offered. A text ending
            // in "!" also presses Enter - only when the top line is an answer or a confirm card, which change nothing.
            if ((e.Args[i].Equals("--screenshot-ask", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-ask", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string prefix = e.Args[i + 1];
                var texts = e.Args.Skip(i + 2).TakeWhile(a => !a.StartsWith('-')).ToList();
                _skipSettingsSaveOnExit = true;
                _mainViewModel.Settings.AskEnabled = true;
                // "+model" first: the models on too (both, when both are on this PC), waited for before the texts.
                bool withModel = texts.Remove("+model");
                bool checkKeys = texts.Remove("+keys");
                bool checkShows = texts.Remove("+show");
                // "+lines": only the .txt, for a long list of questions (docs/ask/real-questions.txt).
                bool linesOnly = texts.Remove("+lines");
                // "+game": one game selected in the Library, so the panel shows its "this game" chip.
                if (texts.Remove("+game") && _mainViewModel.Games.Count > 0) _mainViewModel.Games[0].IsSelected = true;
                _mainWindow.AskModelsOffForCapture = !withModel;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                // System's tweaks, read now as the panel would on its first open, waited for here.
                var tweaks = _mainViewModel.SystemVM.LoadTweaksAsync();
                for (int wait = 0; wait < 100 && !tweaks.IsCompleted; wait++) PumpDispatcher(TimeSpan.FromMilliseconds(100));
                var report = new System.Text.StringBuilder();
                for (int n = 0; n < texts.Count; n++)
                {
                    if (n == 0 && withModel)
                    {
                        _mainWindow.OpenAskOrSearch();
                        PumpDispatcher(TimeSpan.FromSeconds(240), () => _mainWindow.AskModelsReadyForCapture); // Help vectors may be worked out again first
                        report.AppendLine("model: " + (_mainWindow.AskModelsReadyForCapture ? "ready" : "not ready after 240 s"));
                        report.AppendLine($"model load (first): {_mainWindow.AskModelLoadMs} ms");
                        // Closed and opened again, as each Ctrl+K does: how long "Getting ready" shows.
                        for (int again = 0; again < 3; again++)
                        {
                            _mainWindow.AskPanel.Close();
                            PumpDispatcher(TimeSpan.FromMilliseconds(500));
                            _mainWindow.OpenAskOrSearch();
                            PumpDispatcher(TimeSpan.FromSeconds(60), () => _mainWindow.AskModelsReadyForCapture);
                            report.AppendLine($"model load (reopen {again + 1}): {_mainWindow.AskModelLoadMs} ms");
                        }
                    }
                    // "@Show More": press that button on the newest reply, then capture.
                    if (texts[n].StartsWith('@'))
                    {
                        _mainWindow.AskPanel.PressReplyButton(texts[n][1..]);
                        PumpDispatcher(TimeSpan.FromSeconds(1));
                        _mainWindow.UpdateLayout();
                        CaptureVisual(_mainWindow, 1100, 800, $"{prefix}-{n + 1}.png");
                        continue;
                    }
                    bool enter = texts[n].EndsWith('!');
                    string text = enter ? texts[n][..^1] : texts[n];
                    _mainWindow.OpenAskOrSearch();
                    _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    var lines = _mainWindow.DescribeAsk(text);
                    report.AppendLine($"[{text}] {timer.ElapsedMilliseconds} ms");
                    foreach (string line in lines) report.AppendLine("  " + line);
                    if (linesOnly) continue;
                    _mainWindow.AskPanel.SetQuery(text);
                    if (enter && _mainWindow.AskTopIsSafe(text))
                    {
                        _mainWindow.AskPanel.PressEnter();
                        // A reply that comes later (hardware read for the driver) gets a moment to arrive.
                        PumpDispatcher(TimeSpan.FromSeconds(4));
                    }
                    _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    _mainWindow.UpdateLayout();
                    if (checkKeys) report.AppendLine("  keys: " + _mainWindow.AskPanel.DescribeLinkKeys());
                    CaptureVisual(_mainWindow, 1100, 800, $"{prefix}-{n + 1}.png");
                }
                // "+show": every setting's Show it, pressed from the Library, and whether it outlined that setting.
                if (checkShows) report.AppendLine(_mainWindow.CheckAskShows(t => PumpDispatcher(t)));
                report.AppendLine(_mainWindow.DescribeAskHost());
                File.WriteAllText(prefix + ".txt", report.ToString());
                ExitApplication();
                return;
            }

            // --screenshot-global-search <out.png> <query> [Library|Tools|Settings|About|System|Activity]: the
            // window's search (Ctrl+K) open over the given page with the query typed.
            if ((e.Args[i].Equals("--screenshot-global-search", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-global-search", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string query = e.Args[i + 2];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = i + 3 < e.Args.Length && Enum.TryParse<NavSection>(e.Args[i + 3], ignoreCase: true, out var searchPage)
                    ? searchPage
                    : NavSection.Library;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                _mainWindow.OpenGlobalSearch(query);
                // The drawer slides in over 340 ms: captured once it has stopped.
                PumpDispatcher(TimeSpan.FromMilliseconds(600));
                _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 1100, 800, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-settings-general", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings-general", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.SettingsVM.SelectedTab = SettingsCategoryTab.General;
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-settings-tray", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings-tray", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.SettingsVM.SelectedTab = SettingsCategoryTab.TrayMenu;
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-about", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-about", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.About;
                _mainViewModel.CurrentAboutSection = AboutSubSection.Overview;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-about-overview", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-about-overview", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.About;
                _mainViewModel.CurrentAboutSection = AboutSubSection.Overview;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-about-all-scroll", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-about-all-scroll", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.About;
                _mainViewModel.CurrentAboutSection = AboutSubSection.Overview;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                var sv = FindVisualChild<ScrollViewer>(_mainWindow, s => s.ScrollableHeight > 0);
                sv?.ScrollToVerticalOffset(500);
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-about-features", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-about-features", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.About;
                _mainViewModel.CurrentAboutSection = AboutSubSection.KeyFeatures;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                // [width] [height]: a tall one shows every group.
                int width = i + 2 < e.Args.Length && int.TryParse(e.Args[i + 2], out int w) ? w : 960;
                int height = i + 3 < e.Args.Length && int.TryParse(e.Args[i + 3], out int h) ? h : 750;
                CaptureVisual(_mainWindow, width, height, targetPng);
                ExitApplication();
                return;
            }

            // The jump to Settings > Controls' Hotkeys card (and two other card jumps), outlined.
            if (e.Args[i].Equals("--screenshot-app-hotkeys", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.About;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                string which = i + 2 < e.Args.Length ? e.Args[i + 2] : string.Empty;
                var jump = which.Equals("diagnostics", StringComparison.OrdinalIgnoreCase) ? _mainViewModel.OpenDiagnosticsSettingsCommand
                    : which.Equals("keys", StringComparison.OrdinalIgnoreCase) ? _mainViewModel.OpenLibrarySettingsCommand
                    : _mainViewModel.ShowHotkeySettingsCommand;
                jump.Execute(null);
                _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            // Settings > Controls: the hotkeys, the controller and the keys and clicks.
            if (e.Args[i].Equals("--screenshot-settings-controls", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainViewModel.SettingsVM.SelectedTab = SettingsCategoryTab.Controls;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-about-feedback", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-about-feedback", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("--screenshot-about-diagnostics", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-about-diagnostics", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.About;
                _mainViewModel.CurrentAboutSection = AboutSubSection.Feedback;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-stutter <out.png>: the PC Checks tab after Stutter Check and Gaming Check have run
            // on this PC, so the cards are captured with real rows. --screenshot-stutter-off turns the first
            // row and three fine checks off first, on screen only: nothing is saved.
            if ((e.Args[i].Equals("--screenshot-stutter", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("--screenshot-stutter-off", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-stutter", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = NavSection.System;
                _mainViewModel.SystemVM.CurrentSubSection = SystemSubSection.Checks;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                // Selecting the System section starts the run itself when one is due, and then this
                // call is a no-op that completes at once: wait for the result, not for the task.
                var systemVm = _mainViewModel.SystemVM;
                _ = systemVm.RunStutterCheckAsync();
                PumpDispatcher(TimeSpan.FromSeconds(30), () => systemVm.HasCheckResults && !systemVm.IsRunningChecks);
                var off = _mainViewModel.Settings.ChecksTurnedOff;
                var before = off.ToList();
                if (e.Args[i].EndsWith("-off", StringComparison.OrdinalIgnoreCase))
                {
                    off.AddRange(systemVm.StutterCard.Rows.Take(1).Select(r => r.Item.Id).Append("game_mode").Concat(["drive_health", "gsync"]));
                    systemVm.RefreshCheckCards();
                }
                _mainWindow.UpdateLayout();
                PumpDispatcher(TimeSpan.FromMilliseconds(400));
                CaptureVisual(_mainWindow, 960, 1500, targetPng);
                off.Clear();
                off.AddRange(before);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-system-all", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-system-all", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.System;
                _mainViewModel.SystemVM.CurrentSubSection = SystemSubSection.HardwareSpecs;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-system-all-scroll", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-system-all-scroll", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.System;
                _mainViewModel.SystemVM.CurrentSubSection = SystemSubSection.PerformanceTweaks;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                var sv = FindVisualChild<ScrollViewer>(_mainWindow, s => s.ScrollableHeight > 0);
                sv?.ScrollToVerticalOffset(650);
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-full-page <out.png> <system|settings> <tab> [window width]: the whole of one page tab, top to bottom, in
            // one image (the page's scrolled content rendered at its full height), for reviewing a page's layout as a
            // reader meets it. System waits for hardware detection first, as the other System captures do.
            if (e.Args[i].Equals("--screenshot-full-page", StringComparison.OrdinalIgnoreCase) && i + 3 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                bool system = e.Args[i + 2].Equals("system", StringComparison.OrdinalIgnoreCase);
                string tab = e.Args[i + 3];
                _skipSettingsSaveOnExit = true;
                if (system)
                {
                    _mainViewModel.SystemVM.CurrentSubSection = Enum.Parse<SystemSubSection>(tab, true);
                    _mainViewModel.CurrentSection = NavSection.System;
                }
                else
                {
                    _mainViewModel.SettingsVM.SelectedTab = Enum.Parse<SettingsCategoryTab>(tab, true);
                    _mainViewModel.CurrentSection = NavSection.Settings;
                }
                _mainWindow.WindowState = WindowState.Normal;
                _mainWindow.Width = i + 4 < e.Args.Length && double.TryParse(e.Args[i + 4], out double fullPageWidth) ? fullPageWidth : 1040;
                _mainWindow.Height = 800;
                _mainWindow.Show();
                var started = DateTime.Now;
                var poll = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                poll.Tick += (s, args) =>
                {
                    if (system && !_mainViewModel.SystemVM.IsSpecsLoaded && DateTime.Now - started < TimeSpan.FromSeconds(15)) return;
                    if (DateTime.Now - started < TimeSpan.FromSeconds(1.5)) return;
                    poll.Stop();
                    _mainWindow.UpdateLayout();
                    var sv = FindVisualChild<ScrollViewer>(_mainWindow, v => v.IsVisible && v.ScrollableHeight > 0 && v.ActualWidth > 600);
                    if (sv?.Content is FrameworkElement page)
                    {
                        var visual = new DrawingVisual();
                        using (var dc = visual.RenderOpen())
                        {
                            var size = new Rect(0, 0, page.ActualWidth + 32, page.ActualHeight + 32);
                            dc.DrawRectangle((Brush)FindResource("BrushBackground"), null, size);
                            dc.DrawRectangle(new VisualBrush(page)
                            {
                                // The page's own box, not the bounds of everything under it (which can reach past it).
                                Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute,
                                Viewbox = new Rect(0, 0, page.ActualWidth, page.ActualHeight),
                            }, null, new Rect(16, 16, page.ActualWidth, page.ActualHeight));
                        }
                        var rtb = new RenderTargetBitmap((int)(page.ActualWidth + 32), (int)(page.ActualHeight + 32), 96, 96, PixelFormats.Pbgra32);
                        rtb.Render(visual);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(rtb));
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(targetPng))!);
                        using var file = File.Create(targetPng);
                        encoder.Save(file);
                        _logger($"[FullPage] {targetPng}: {page.ActualWidth:0}x{page.ActualHeight:0}");
                    }
                    else _logger("[FullPage] no scrolling page found");
                    ExitApplication();
                };
                poll.Start();
                return;
            }

            // --screenshot-system-search <out.png> <query>: System's card search from its first tab, typed
            // once hardware detection has finished (up to 15 s) so the spec cards are there to search.
            if ((e.Args[i].Equals("--screenshot-system-search", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-system-search", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string query = e.Args[i + 2];
                CaptureSystemOnceSpecsLoad(targetPng, () =>
                {
                    _mainWindow.ChooseFirstSearchResult(query);
                });
                return;
            }

            // --screenshot-system-ready <out.png> [bottom] [sample]: the System page (Hardware Specs) captured only once hardware
            // detection has finished (up to 15 s), so the README shot shows real specs rather than
            // "Detecting hardware...". "bottom" scrolls to the end; "sample" shows a made-up laptop with every warning.
            if ((e.Args[i].Equals("--screenshot-system-ready", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-system-ready", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                bool bottom = e.Args.Contains("bottom"), sample = e.Args.Contains("sample");
                CaptureSystemOnceSpecsLoad(targetPng, !bottom && !sample ? null : () =>
                {
                    if (sample) _mainViewModel.SystemVM.Report = SampleLaptop();
                    _mainWindow.UpdateLayout();
                    if (bottom) _mainWindow.SystemPage.ContentScroll.ScrollToEnd();
                });
                return;
            }

            if ((e.Args[i].Equals("--screenshot-system-specs", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-system-specs", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                // Waits for detection, so the README shot shows real specs, not "Detecting hardware...".
                CaptureSystemOnceSpecsLoad(targetPng, tab: SystemSubSection.HardwareSpecs);
                return;
            }

            if ((e.Args[i].Equals("--screenshot-system-tweaks", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-system-tweaks", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.System;
                _mainViewModel.SystemVM.CurrentSubSection = SystemSubSection.PerformanceTweaks;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-dialog-fit <editgame|theme|themepreview> <out.png> <workWidth> <workHeight>: a dialog at the size it
            // opens at on a screen with that work area (WPF cannot pretend the screen is smaller, so the sizes the dialogs work
            // out from SystemParameters.WorkArea are reproduced here). Edit Game keeps its fixed size; the theme editor is
            // never taller than the work area less 40, and the preview widens it up to the work width.
            if (e.Args[i].Equals("--screenshot-dialog-fit", StringComparison.OrdinalIgnoreCase) && i + 4 < e.Args.Length
                && double.TryParse(e.Args[i + 3], out double fitWidth) && double.TryParse(e.Args[i + 4], out double fitHeight))
            {
                _skipSettingsSaveOnExit = true;
                string kind = e.Args[i + 1].ToLowerInvariant(), targetPng = e.Args[i + 2];
                _mainWindow.Show();
                Window dialog;
                if (kind == "editgame")
                {
                    var game = _mainViewModel.Games.FirstOrDefault()?.Game ?? new GameEntry { Name = "Audit Game" };
                    dialog = NewEditGameWindow(game);
                    dialog.Width = 960;
                    dialog.Height = 760;
                }
                else
                {
                    var editor = new ThemeEditorViewModel(TrayTrigger.Services.Theming.ThemeService.Instance.Active, TrayTrigger.Services.Theming.ThemeService.Instance);
                    ThemeEditDialog.WorkWidthOverride = fitWidth;
                    var themeDialog = new ThemeEditDialog(editor);
                    themeDialog.Width = 940;
                    editor.IsPreviewOpen = kind == "themepreview";
                    themeDialog.Height = Math.Min(792, fitHeight - 40);
                    dialog = themeDialog;
                }
                dialog.Owner = null;
                dialog.Show();
                PumpDispatcher(TimeSpan.FromMilliseconds(600));
                CaptureVisual(dialog, (int)dialog.Width, (int)dialog.Height, targetPng);
                dialog.Close();
                ExitApplication();
                return;
            }

            // --screenshot-nomatch <out.png>: the library's "No games match" state (a search
            // that hits nothing).
            if ((e.Args[i].Equals("--screenshot-nomatch", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-nomatch", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                // CaptureVisual resizes the window; an exit save would make that the user's placement.
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SearchText = "zzzz-no-such-game";
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                _mainViewModel.SearchText = string.Empty;
                ExitApplication();
                return;
            }

            // --screenshot-welcome <out.png> [games]: the first-run Welcome dialog, on its keys step,
            // or on its second step with "games". Built with no settings behind it, so the key
            // boxes show their placeholders and never this PC's real keys.
            if ((e.Args[i].Equals("--screenshot-welcome", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-welcome", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                var dlg = new WelcomeDialog();
                if (i + 2 < e.Args.Length && e.Args[i + 2].Equals("games", StringComparison.OrdinalIgnoreCase))
                    dlg.ShowGamesStep();
                CaptureVisual(dlg, 560, 720, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-sources-reminder <out.png> [steamgriddb|rawg]: the one-time SteamGridDB /
            // RAWG reminder, worded for both sources missing unless one is named as the only gap.
            if ((e.Args[i].Equals("--screenshot-sources-reminder", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-sources-reminder", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string only = i + 2 < e.Args.Length ? e.Args[i + 2] : string.Empty;
                bool needsSteamGridDb = !only.Equals("rawg", StringComparison.OrdinalIgnoreCase);
                bool needsRawg = !only.Equals("steamgriddb", StringComparison.OrdinalIgnoreCase);
                var dlg = ModernDialog.CreateMetadataSourcesReminder(needsSteamGridDb, needsRawg);
                CaptureVisual(dlg, 470, 240, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-system-profiles <out.png>: the Performance Profiles sub-tab.
            if ((e.Args[i].Equals("--screenshot-system-profiles", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-system-profiles", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.System;
                _mainViewModel.SystemVM.CurrentSubSection = SystemSubSection.GameProfiles;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 820, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-edit-bottom <out.png> [offset]: the Edit Game dialog scrolled to its end
            // (scripts card and privileges card), or to a given vertical offset when one is passed.
            if ((e.Args[i].Equals("--screenshot-edit-bottom", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-edit-bottom", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                double? scrollOffset = i + 2 < e.Args.Length && double.TryParse(e.Args[i + 2], out double parsedOffset) ? parsedOffset : null;
                var sampleGame = _mainViewModel.Games.FirstOrDefault()?.Game ?? new GameEntry
                {
                    Name = "DOOM Eternal",
                    Category = "Action",
                    ExecutablePath = @"C:\Games\DOOM Eternal\DOOMEternalx64tk.exe",
                    WorkingDirectory = @"C:\Games\DOOM Eternal"
                };
                // A fourth argument "display" opens it with a display mode already chosen (the second-largest mode), to see both lists.
                if (e.Args.Skip(i + 3).FirstOrDefault() == "display" && DisplayModeService.Shared.AvailableModes() is { Count: > 1 } shown)
                {
                    sampleGame = new GameEntry { Name = sampleGame.Name, Category = sampleGame.Category, ExecutablePath = sampleGame.ExecutablePath, DisplayWidth = shown[1].Width, DisplayHeight = shown[1].Height, DisplayRefreshHz = shown[1].RefreshHz, KeepMouseOnGameScreen = true, DimOtherScreens = true, DisplayMonitorId = DisplayModeService.Shared.AvailableMonitors().Select(m => m.Id).FirstOrDefault() ?? string.Empty, AudioOutputDeviceId = AudioOutputService.Shared.AvailableDevices().Select(d => d.Id).FirstOrDefault() ?? string.Empty };
                }
                // With "display" it opens on the Display & Sound tab, where those lists are.
                var dlg = NewEditGameWindow(sampleGame, e.Args.Skip(i + 3).FirstOrDefault() == "display" ? GameEditSection.Display : GameEditSection.Identity);
                dlg.Show();
                dlg.UpdateLayout();
                var sv = FindVisualChild<ScrollViewer>(dlg, s => s.Name == "EditScroll");
                if (scrollOffset is double offset) sv?.ScrollToVerticalOffset(offset); else sv?.ScrollToBottom();
                dlg.UpdateLayout();
                CaptureVisual(dlg, 960, 760, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-launch-popup <out.png> [script] ["Game name"]: the launch popup by the tray clock
            // for the first game (or one named, as the Activity capture's sample names it), launching
            // through Steam on the Aggressive profile; with "script", showing what its pre-launch script
            // said instead. Nothing is launched.
            if ((e.Args[i].Equals("--screenshot-launch-popup", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-launch-popup", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                var extra = e.Args.Skip(i + 2).ToList();
                bool scriptSaid = extra.Remove("script");
                string? named = extra.FirstOrDefault();
                _skipSettingsSaveOnExit = true;
                var game = (named == null ? _mainViewModel.Games.FirstOrDefault()?.Game
                        : _mainViewModel.Games.FirstOrDefault(g => g.Game.Name.Equals(named, StringComparison.OrdinalIgnoreCase))?.Game)
                    ?? new GameEntry { Name = named ?? "DOOM Eternal", IsSteamGame = true };
                string store = game.IsBattleNetGame ? "Battle.net" : "Steam";
                var target = LaunchTarget.ForGame(game) with { PerformanceProfile = PerformanceProfileMode.Aggressive };
                string? detail = scriptSaid ? "closed Dropbox and Google Drive" : LaunchPopupCoordinator.LaunchingDetail(target, store);
                var popup = new LaunchPopupWindow();
                popup.Render(new LaunchPopupContent(LaunchPopupKind.Launching, target.Name, "Launching", detail, GetLaunchTargetIcon(target), null));
                popup.Show();
                popup.Opacity = 1;
                popup.UpdateLayout();
                CaptureVisual(popup, (int)popup.ActualWidth, (int)popup.ActualHeight, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-edit-tab <Identity|Artwork|Launch|Performance|Display|Scripts> <out.png> [invalid|nodlss]: Edit Game
            // (scripts on) on one tab. With "invalid", a bad Steam App ID is typed on the Identity
            // tab, the dialog is switched to the given tab and Save is pressed, so the capture shows
            // where a refused value lands. With "nodlss", a game that ships no DLSS is picked, so
            // the capture shows the DLSS card's one-line state.
            if ((e.Args[i].Equals("--screenshot-edit-tab", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-edit-tab", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                var section = Enum.Parse<GameEditSection>(e.Args[i + 1], ignoreCase: true);
                string targetPng = e.Args[i + 2];
                bool invalid = i + 3 < e.Args.Length && e.Args[i + 3].Equals("invalid", StringComparison.OrdinalIgnoreCase);
                bool noDlss = i + 3 < e.Args.Length && e.Args[i + 3].Equals("nodlss", StringComparison.OrdinalIgnoreCase);
                // "autocores": CPU Cores on Auto, so the wait-before-applying box is in the capture.
                bool autoCores = i + 3 < e.Args.Length && e.Args[i + 3].Equals("autocores", StringComparison.OrdinalIgnoreCase);
                // "script": Close Background Apps set for both phases with "recommended", as the site shows it.
                bool withScript = i + 3 < e.Args.Length && e.Args[i + 3].Equals("script", StringComparison.OrdinalIgnoreCase);
                // "site": HDR On, CPU Cores on Auto and the launcher closed after, as the landing page's close-ups show them.
                bool forSite = i + 3 < e.Args.Length && e.Args[i + 3].Equals("site", StringComparison.OrdinalIgnoreCase);
                _skipSettingsSaveOnExit = true;
                // A copy, so pressing Save for the "invalid" capture can never touch the library.
                // Prefer a game that actually ships DLSS, so the Performance tab's DLSS card is in
                // the capture. Falls back to the first entry when no game in the library has it.
                // Looked for the way the card looks: in the game's folder, not the executable's.
                var source = (section is GameEditSection.Performance
                        ? _mainViewModel.Games.FirstOrDefault(g =>
                            !string.IsNullOrEmpty(g.Game.ExecutablePath) &&
                            DlssProbeService.Locate(g.Game.ExecutablePath, g.Game.WorkingDirectory).Root is { Length: > 0 } root &&
                            DlssProbeService.FindShippedRuntimes(root).Count > 0 != noDlss)
                        : null)?.Game
                    // The site's Launch close-up shows a Steam game, so the Steam launch option reads as it does for most players.
                    ?? (forSite && section == GameEditSection.Launch ? _mainViewModel.Games.FirstOrDefault(g => g.Game.IsSteamGame)?.Game : null)
                    ?? _mainViewModel.Games.FirstOrDefault()?.Game;
                var sampleGame = source == null
                    ? new GameEntry { Name = "DOOM Eternal", Category = "Action", ExecutablePath = @"C:\Games\DOOM Eternal\DOOMEternalx64tk.exe" }
                    : new GameEntry { Name = source.Name, Category = source.Category, ExecutablePath = source.ExecutablePath, WorkingDirectory = source.WorkingDirectory, Arguments = source.Arguments, IconPath = source.IconPath, CoverImagePath = source.CoverImagePath, SteamAppId = source.SteamAppId, IsSteamGame = source.IsSteamGame };
                var dlg = NewEditGameWindow(sampleGame, section, withHero: true);
                var editVm = dlg.EditViewModel!;
                if (invalid) editVm.SteamAppId = "not-a-number";
                // The Performance tab shows the tier summary; Aggressive lists the most.
                if (section == GameEditSection.Performance) editVm.PerformanceProfile = PerformanceProfileMode.Aggressive;
                if (e.Args.Contains("anticheat")) editVm.SourceGame.DetectedAntiCheat = "RICOCHET Anti-Cheat";
                if (autoCores || forSite || e.Args.Contains("anticheat")) editVm.CpuAffinity = CpuAffinityMode.Auto;
                if (forSite)
                {
                    editVm.Hdr = HdrMode.On;
                    editVm.CloseLauncherOnExit = true;
                }
                if (withScript)
                {
                    editVm.PreLaunchScriptPath = Path.Combine(new ScriptLibraryService(_storageService.BaseDirectory).ScriptsDirectory, "Example-CloseBackgroundApps.ps1");
                    editVm.UseSameScriptForBoth = true;
                    editVm.ScriptArguments = "recommended";
                }
                dlg.Show();
                // The DLSS card loads asynchronously, so a capture taken straight after Show()
                // would omit it and quietly misrepresent the tab. Pump the dispatcher until the
                // probe Loaded started has finished; LoadAsync hands back that same task.
                var dlssLoad = editVm.Dlss.LoadAsync();
                if (!dlssLoad.IsCompleted)
                {
                    var frame = new System.Windows.Threading.DispatcherFrame();
                    _ = dlssLoad.ContinueWith(_ => frame.Continue = false,
                        System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
                    System.Windows.Threading.Dispatcher.PushFrame(frame);
                }
                dlg.UpdateLayout();
                if (invalid)
                {
                    editVm.SaveCommand.Execute(null);
                    Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    dlg.UpdateLayout();
                }
                // "anticheat": CPU Cores on Auto for a game an anti-cheat was seen with, scrolled to its note.
                if (e.Args.Contains("anticheat"))
                {
                    FindVisualChild<ScrollViewer>(dlg, s => s.Name == "EditScroll")?.ScrollToVerticalOffset(290);
                    dlg.UpdateLayout();
                }
                CaptureVisual(dlg, 960, 760, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-settings-undo <out.png>: the Settings undo toast over the Library &
            // Art tab, as after removing a scan location. Nothing is removed: the toast is offered
            // with a no-op undo.
            if ((e.Args[i].Equals("--screenshot-settings-undo", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings-undo", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _skipSettingsSaveOnExit = true;
                _mainViewModel.SettingsVM.SelectedTab = SettingsCategoryTab.Launchers;
                _mainViewModel.CurrentSection = NavSection.Settings;
                typeof(SettingsViewModel).GetMethod("OfferUndo", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                    .Invoke(_mainViewModel.SettingsVM, new object[] { @"Removed scan location D:\Games", new Action(() => { }) });
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-help <topicId> <out.png>: renders the HelpDialog for one topic.
            if ((e.Args[i].Equals("--screenshot-help", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-help", StringComparison.OrdinalIgnoreCase)) &&
                i + 2 < e.Args.Length)
            {
                string topicId = e.Args[i + 1];
                string targetPng = e.Args[i + 2];
                _mainViewModel.CurrentSection = NavSection.System;
                _mainViewModel.SystemVM.CurrentSubSection = SystemSubSection.PerformanceTweaks;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                Views.HelpDialog.ShowTopic(_mainWindow, topicId);
                var helpWindow = Current.Windows.OfType<Views.HelpDialog>().First();
                helpWindow.UpdateLayout();
                // A "topic#section" scrolls once the page is laid out; let that run before the picture is taken.
                helpWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                CaptureVisual(helpWindow, (int)helpWindow.Width, (int)helpWindow.Height, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-collapsed", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-collapsed", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.IsSidebarExpanded = false;
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-expanded", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-expanded", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.IsSidebarExpanded = true;
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-steam", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-steam", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                var dlg = new ScanForGamesDialog(_mainViewModel, new List<DiscoveredSteamGame>(), new List<DiscoveredGogGame>(), new List<DiscoveredEaGame>(), new List<DiscoveredEpicGame>(), new List<DiscoveredUbisoftGame>(), new List<DiscoveredXboxGame>(), new List<DiscoveredBattleNetGame>(), new List<DiscoveredRockstarGame>(), new List<DiscoveredAmazonGame>(), new List<DiscoveredItchGame>(), new List<GameCandidate>());
                CaptureVisual(dlg, 680, 580, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-exit-dialog", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-exit-dialog", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                var dialog = new ModernDialog(
                    "Exit TrayTrigger",
                    "Exit or Minimize to Tray?",
                    "Minimized, your hotkeys and the tray menu keep working.",
                    "Exit App",
                    "Cancel",
                    DialogIconType.Power);
                dialog.SecondaryBtn.Content = "Minimize to Tray";
                dialog.SecondaryBtn.Visibility = Visibility.Visible;
                if (Application.Current?.TryFindResource("ModernAccentButton") is Style accentStyle)
                {
                    dialog.SecondaryBtn.Style = accentStyle;
                }
                CaptureVisual(dialog, 490, 220, targetPng);
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-steam-exit-behavior", StringComparison.OrdinalIgnoreCase))
            {
                var steamGameDefaultCat = new GameEntry { Name = "Portal 2", Category = "Steam", IsSteamGame = true };
                var card1 = new GameCardViewModel(steamGameDefaultCat, _ => {}, _ => {}, _ => {});
                if (!card1.IsSteamGame || card1.ShowCategoryBadge)
                    throw new Exception("Test 1 failed: steamGameDefaultCat should have IsSteamGame=true and ShowCategoryBadge=false");

                var steamGameCustomCat = new GameEntry { Name = "Cyberpunk 2077", Category = "Favorites", IsSteamGame = true };
                var card2 = new GameCardViewModel(steamGameCustomCat, _ => {}, _ => {}, _ => {});
                if (!card2.IsSteamGame || !card2.ShowCategoryBadge)
                    throw new Exception("Test 2 failed: steamGameCustomCat should have IsSteamGame=true and ShowCategoryBadge=true");

                var nonSteamGame = new GameEntry { Name = "Notepad", Category = "Utilities", IsSteamGame = false };
                var card3 = new GameCardViewModel(nonSteamGame, _ => {}, _ => {}, _ => {});
                if (card3.IsSteamGame || !card3.ShowCategoryBadge)
                    throw new Exception("Test 3 failed: nonSteamGame should have IsSteamGame=false and ShowCategoryBadge=true");

                if (!_mainViewModel.SettingsVM.MinimizeOnGameLaunch)
                    throw new Exception("Test 4 failed: MinimizeOnGameLaunch should default to true");

                Console.WriteLine($"[TEST_STEAM_EXIT_PASSED] card1 ShowCategoryBadge={card1.ShowCategoryBadge}, card2 ShowCategoryBadge={card2.ShowCategoryBadge}, MinimizeOnGameLaunch={_mainViewModel.SettingsVM.MinimizeOnGameLaunch}");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-force-steam-overlay", StringComparison.OrdinalIgnoreCase))
            {
                var nonSteamGame = new GameEntry { Name = "GOG Witcher 3", Category = "RPG", IsSteamGame = false, ForceSteamOverlayTag = false };
                var card1 = new GameCardViewModel(nonSteamGame, _ => {}, _ => {}, _ => {});
                if (card1.HasSteamOverlay)
                    throw new Exception("Test failed: nonSteamGame should have HasSteamOverlay=false");

                var forcedGame = new GameEntry { Name = "GOG Witcher 3", Category = "RPG", IsSteamGame = false, ForceSteamOverlayTag = true };
                var card2 = new GameCardViewModel(forcedGame, _ => {}, _ => {}, _ => {});
                if (!card2.HasSteamOverlay || !card2.ShowCategoryBadge)
                    throw new Exception("Test failed: forcedGame should have HasSteamOverlay=true and ShowCategoryBadge=true");

                var forcedSteamCatGame = new GameEntry { Name = "GOG Witcher 3", Category = "Steam", IsSteamGame = false, ForceSteamOverlayTag = true };
                var card3 = new GameCardViewModel(forcedSteamCatGame, _ => {}, _ => {}, _ => {});
                if (!card3.HasSteamOverlay || card3.ShowCategoryBadge)
                    throw new Exception("Test failed: forcedSteamCatGame with Category=Steam should have HasSteamOverlay=true and ShowCategoryBadge=false");

                // Test GameEditViewModel mapping and saving
                var editVm = new GameEditViewModel(nonSteamGame, _mainViewModel.Categories, _iconExtractorService);
                if (editVm.ForceSteamOverlayTag)
                    throw new Exception("Test failed: editVm.ForceSteamOverlayTag should initially be false");

                editVm.ForceSteamOverlayTag = true;
                var saveMethod = typeof(GameEditViewModel).GetMethod("Save", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                saveMethod?.Invoke(editVm, null);

                if (!nonSteamGame.ForceSteamOverlayTag || !nonSteamGame.HasSteamOverlay)
                    throw new Exception("Test failed: saving editVm should set SourceGame.ForceSteamOverlayTag to true");

                // Test card RefreshProperties reflects saved state
                card1.RefreshProperties();
                if (!card1.HasSteamOverlay)
                    throw new Exception("Test failed: card1 should have HasSteamOverlay=true after RefreshProperties");

                Console.WriteLine("[TEST_FORCE_STEAM_OVERLAY_PASSED] All tests passed for ForceSteamOverlayTag!");
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-edit", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-edit", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string sysDir = Environment.SystemDirectory;
                var sampleGame = _mainViewModel.Games.FirstOrDefault()?.Game ?? new GameEntry
                {
                    Name = "DOOM Eternal",
                    Category = "Action",
                    Hotkey = "Ctrl+Alt+D",
                    RunAsAdmin = true,
                    ExecutablePath = @"C:\Games\DOOM Eternal\DOOMEternalx64tk.exe",
                    WorkingDirectory = @"C:\Games\DOOM Eternal"
                };
                if (string.IsNullOrEmpty(sampleGame.IconPath) || !File.Exists(sampleGame.IconPath))
                {
                    string fallbackExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                    sampleGame.IconPath = _iconExtractorService.ExtractAndCacheIcon(sampleGame.Id, fallbackExe, sampleGame.Name);
                }

                var dlg = NewEditGameWindow(sampleGame);
                CaptureVisual(dlg, 960, 760, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-edit-overlap", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-edit-overlap", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                if (_mainViewModel.Games.Count == 0)
                {
                    string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    var sample = new GameEntry
                    {
                        Name = "Cyberpunk 2077",
                        ExecutablePath = Path.Combine(winDir, "notepad.exe"),
                        Category = "RPG"
                    };
                    sample.IconPath = _iconExtractorService.ExtractAndCacheIcon(sample.Id, sample.ExecutablePath, sample.Name);
                    _mainViewModel.Games.Add(new GameCardViewModel(sample, _mainViewModel.LaunchGame, _ => { }, _mainViewModel.DeleteGame));
                    _mainViewModel.RebuildCategories();
                }

                using var mainBmp = CaptureVisualBitmap(_mainWindow, 960, 700);
                var sampleGame = _mainViewModel.Games.First().Game;
                var dlg = NewEditGameWindow(sampleGame);
                using var dlgBmp = CaptureVisualBitmap(dlg, 960, 760);

                using var composite = new System.Drawing.Bitmap(mainBmp.Width, mainBmp.Height);
                using (var g = System.Drawing.Graphics.FromImage(composite))
                {
                    g.DrawImage(mainBmp, 0, 0);
                    int dx = (mainBmp.Width - dlgBmp.Width) / 2;
                    int dy = (mainBmp.Height - dlgBmp.Height) / 2;
                    using var shadowBrush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(160, 0, 0, 0));
                    g.FillRectangle(shadowBrush, dx - 12, dy - 8, dlgBmp.Width + 24, dlgBmp.Height + 20);
                    g.DrawImage(dlgBmp, dx, dy);
                }

                string? pDir = Path.GetDirectoryName(targetPng);
                if (!string.IsNullOrEmpty(pDir) && !Directory.Exists(pDir)) Directory.CreateDirectory(pDir);
                composite.Save(targetPng, System.Drawing.Imaging.ImageFormat.Png);
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--screenshot-forced-card", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.Games.Clear();
                var forcedSample = new GameEntry
                {
                    Name = "GOG Baldur's Gate 3",
                    ExecutablePath = @"C:\Games\BG3\bin\bg3.exe",
                    Category = "RPG",
                    IsSteamGame = false,
                    ForceSteamOverlayTag = true
                };
                string fallbackExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                forcedSample.IconPath = _iconExtractorService.ExtractAndCacheIcon(forcedSample.Id, fallbackExe, forcedSample.Name);
                _mainViewModel.Games.Add(new GameCardViewModel(forcedSample, _mainViewModel.LaunchGame, _ => { }, _mainViewModel.DeleteGame));
                _mainViewModel.RebuildCategories();

                CaptureVisual(_mainWindow, 960, 600, targetPng);
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-details-vm", StringComparison.OrdinalIgnoreCase))
            {
                var testGame = new GameEntry { Name = "Cyberpunk 2077", Category = "RPG", CumulativePlaytimeMinutes = 90 };
                var meta = new SteamMetadataService();
                var search = new SteamSearchService();

                bool launched = false;
                bool deleted = false;
                int closeCount = 0;

                var testVm = new GameDetailsViewModel(
                    testGame,
                    meta,
                    search,
                    launchAction: g => launched = true,
                    deleteAction: g => deleted = true,
                    editHost: DiagnosticEditHost()
                );

                testVm.RequestClose += () => closeCount++;

                // Test Launch
                testVm.LaunchGameCommand.Execute(null);
                if (!launched || closeCount != 1) throw new Exception("Launch failed or didn't request close!");

                // Test Edit: the page stays open and shows its Settings tab
                testVm.EditGameCommand.Execute(null);
                if (!testVm.IsSettingsTab || testVm.EditViewModel == null || closeCount != 1) throw new Exception("Edit didn't open the Settings tab in place!");

                // Test Delete
                testVm.RemoveGameCommand.Execute(null);
                if (!deleted || closeCount != 2) throw new Exception("Delete failed or didn't request close!");

                // Test Properties
                if (testVm.PlaytimeDisplay != "1.5h played") throw new Exception($"Playtime mismatch: {testVm.PlaytimeDisplay}");
                if (testVm.Category != "RPG") throw new Exception($"Category mismatch: {testVm.Category}");

                Console.WriteLine("TEST_DETAILS_VM_PASSED");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-tray-tooltip", StringComparison.OrdinalIgnoreCase))
            {
                if (_trayIcon == null) InitializeTrayIcon();

                // Regression guard for the 1.4.0 bug: SessionStarted/SessionEnded are raised on
                // the launcher's monitor thread, and touching TaskbarIcon.ToolTipText from there
                // threw a cross-thread exception that UpdateTrayToolTip swallowed into a Verbose
                // log - so the tooltip silently never left its default. Drive it from a
                // background thread, the way the launcher does, and check the text really moved.
                _trayIcon.ToolTipText = "sentinel-value-that-must-be-replaced";

                Exception? escaped = null;
                var worker = new System.Threading.Thread(() =>
                {
                    try { UpdateTrayToolTip(); } catch (Exception ex) { escaped = ex; }
                });
                worker.Start();

                // The update is marshalled to this thread, so blocking on Join alone would
                // deadlock: pump the dispatcher while waiting for the callback to land.
                var deadline = DateTime.UtcNow.AddSeconds(10);
                while (DateTime.UtcNow < deadline && _trayIcon.ToolTipText != DefaultTrayToolTip)
                {
                    Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                    System.Threading.Thread.Sleep(25);
                }
                worker.Join(TimeSpan.FromSeconds(5));

                if (escaped != null)
                    throw new Exception($"UpdateTrayToolTip threw on a background thread: {escaped.Message}");

                string actual = _trayIcon.ToolTipText;
                if (actual != DefaultTrayToolTip)
                    throw new Exception($"Tooltip was not updated from a background thread. Expected '{DefaultTrayToolTip}', got '{actual}'.");

                // Also to the log: this app is a WinExe, so Console output is unreliable when the
                // harness is driven from a script rather than a console.
                LoggingService.Info("TrayTooltipTest", $"[TEST_TRAY_TOOLTIP_PASSED] background-thread update produced '{actual}'");
                Console.WriteLine($"[TEST_TRAY_TOOLTIP_PASSED] background-thread update produced '{actual}'");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-tray-menu", StringComparison.OrdinalIgnoreCase))
            {
                if (_trayIcon == null) InitializeTrayIcon();
                // Test 1: ShowRecentInTray = true, with 0 played games
                _mainViewModel.Settings.ShowRecentInTray = true;
                _mainViewModel.Settings.GroupTrayMenuByCategory = true;
                foreach (var g in _mainViewModel.Games) g.Game.LastPlayed = null;
                UpdateTrayContextMenu();

                var menu = _trayIcon?.ContextMenu;
                if (menu == null) throw new Exception("ContextMenu was null!");

                // With 0 played games, placeholder MenuItem should be in the root menu items
                var placeholder = menu.Items.OfType<MenuItem>().FirstOrDefault(m => (m.Header as string)?.Contains("No recently played games") == true);
                if (placeholder == null || placeholder.IsEnabled)
                    throw new Exception("Expected disabled placeholder item for Recent when 0 games played!");

                // Test 2: ShowRecentInTray = true, with 1 played game
                var firstGame = _mainViewModel.Games.First();
                firstGame.Game.LastPlayed = DateTime.Now;
                UpdateTrayContextMenu();
                menu = _trayIcon?.ContextMenu;

                // Recent game should now appear directly as a MenuItem in the root menu!
                var recentGameItem = menu?.Items.OfType<MenuItem>().FirstOrDefault(m => (string)m.Header == firstGame.Name);
                if (recentGameItem == null) throw new Exception($"Expected root game item '{firstGame.Name}', but none found!");

                // Test 3: ShowRecentInTray = false
                _mainViewModel.Settings.ShowRecentInTray = false;
                UpdateTrayContextMenu();
                menu = _trayIcon?.ContextMenu;
                placeholder = menu?.Items.OfType<MenuItem>().FirstOrDefault(m => (m.Header as string)?.Contains("No recently played games") == true);
                if (placeholder != null) throw new Exception("Recent placeholder should not exist when ShowRecentInTray is false!");

                var recentHeader = menu?.Items.OfType<MenuItem>().FirstOrDefault(m => (m.Header as string) == "RECENT");
                if (recentHeader != null) throw new Exception("Recent header should not exist when ShowRecentInTray is false!");

                // Reset game LastPlayed back to null so we don't alter user data
                firstGame.Game.LastPlayed = null;
                _mainViewModel.Settings.ShowRecentInTray = false;
                UpdateTrayContextMenu();

                Console.WriteLine("TEST_TRAY_MENU_PASSED");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-startup-reconcile", StringComparison.OrdinalIgnoreCase))
            {
                // The Run key is the truth for "Start with Windows"; settings.json only mirrors
                // it. Reconciling used to happen solely when the Settings page opened, so a fresh
                // install that ticked the installer's startup task carried StartWithWindows=false
                // in settings.json until the user wandered into Settings. Drive this with the two
                // deliberately out of step (registry on, stored value off) and the assert only
                // passes if startup reconciled them.
                bool registry = _startupManager.IsStartupEnabled();
                bool setting = _mainViewModel.SettingsVM.StartWithWindows;
                if (registry != setting)
                    throw new Exception($"Startup state not reconciled: Run key says {registry}, setting says {setting}.");

                LoggingService.Info("StartupReconcileTest", $"[TEST_STARTUP_RECONCILE_PASSED] Run key and setting agree ({registry})");
                Console.WriteLine($"[TEST_STARTUP_RECONCILE_PASSED] Run key and setting agree ({registry})");
                ExitApplication();
                return;
            }

            // --test-hover-zoom: puts the real pointer on the first poster card (nothing else first)
            // and reports how far the hover trigger scaled it. With Windows' Animation effects off
            // (or TRAYTRIGGER_MOTION=off) it must stay at 1.000. The pointer is put back after.
            if (e.Args[i].Equals("--test-hover-zoom", StringComparison.OrdinalIgnoreCase))
            {
                _skipSettingsSaveOnExit = true;
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SettingsVM.LibraryViewMode = "Poster Grid";
                _mainWindow.Show();
                _mainWindow.Activate();
                _mainWindow.Topmost = true;
                var hoverWorker = new System.Threading.Thread(() =>
                {
                    GetCursorPos(out POINT restore);
                    string outcome;
                    try
                    {
                        System.Threading.Thread.Sleep(900);
                        var card = Dispatcher.Invoke(() => FindVisualChild<Border>(_mainWindow, b => b.Name == "CardBorder" && b.IsVisible))
                                   ?? throw new Exception("No visible poster card.");
                        var mid = Dispatcher.Invoke(() => card.PointToScreen(new Point(card.ActualWidth / 2, card.ActualHeight / 2)));
                        SetCursorPos((int)mid.X - 3, (int)mid.Y);
                        System.Threading.Thread.Sleep(60);
                        SetCursorPos((int)mid.X, (int)mid.Y);
                        double peak = 1.0;
                        for (int t = 0; t < 40; t++)
                        {
                            System.Threading.Thread.Sleep(25);
                            peak = Math.Max(peak, Dispatcher.Invoke(() => ScaleOf(card).ScaleX));
                        }
                        bool hovered = Dispatcher.Invoke(() => card.IsMouseOver);
                        outcome = $"[TEST_HOVER_ZOOM] motion={Views.Motion.IsEnabled} hovered={hovered} peakScale={peak:F3}";
                    }
                    catch (Exception ex) { outcome = "[TEST_HOVER_ZOOM_FAILED] " + ex.Message; }
                    finally { SetCursorPos(restore.X, restore.Y); }
                    LoggingService.Info("HoverZoomTest", outcome);
                    Dispatcher.Invoke(ExitApplication);
                }) { IsBackground = true };
                hoverWorker.Start();
                return;
            }

            if (e.Args[i].Equals("--test-poster-zoom", StringComparison.OrdinalIgnoreCase))
            {
                // The hover zoom is driven by a Storyboard declared in App.xaml but
                // targeting "CardBorder", a name that only exists inside each card DataTemplate.
                // That resolves at trigger time, not compile time, so a build succeeding proves
                // nothing - a bad target name throws the moment the pointer touches a card. This
                // moves the real cursor onto a real card and reads the transform back.
                if (_mainViewModel.Games.Count == 0)
                {
                    string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    var sample = new GameEntry
                    {
                        Name = "Zoom Test",
                        Category = "Action",
                        ExecutablePath = Path.Combine(winDir, "explorer.exe"),
                    };
                    sample.IconPath = _iconExtractorService.ExtractAndCacheIcon(sample.Id, sample.ExecutablePath, sample.Name);
                    _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(sample));
                    _mainViewModel.RebuildCategories();
                }

                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.SettingsVM.LibraryViewMode = "Poster Grid";
                _mainWindow.Show();
                _mainWindow.Activate();
                // A process started in the background may be denied foreground activation, and
                // hover goes to whatever window is actually under the pointer - so pin it on top
                // for the duration or the test measures some other window.
                _mainWindow.Topmost = true;

                // The assertions run on a worker so the UI thread can return to its own message
                // loop: hover state and animation ticks both need it running, and nothing
                // driveable from inside OnStartup gives us that.
                var zoomWorker = new System.Threading.Thread(() =>
                {
                    string outcome;
                    GetCursorPos(out POINT restore);
                    try
                    {
                        System.Threading.Thread.Sleep(700); // let the grid lay out

                        var card = Dispatcher.Invoke(() =>
                            FindVisualChild<Border>(_mainWindow, b => b.Name == "CardBorder" && b.IsVisible));
                        if (card == null) throw new Exception("No visible poster CardBorder found to hover.");

                        // Re-read on every poll via ScaleOf: animating a sub-property path like
                        // RenderTransform.ScaleX can leave a different (unfrozen) transform instance
                        // on the element, so a cached reference goes on reporting the resting value.
                        var scale = Dispatcher.Invoke(() => card.RenderTransform as System.Windows.Media.ScaleTransform);
                        if (scale == null) throw new Exception("CardBorder.RenderTransform is not a ScaleTransform.");

                        // The part that can actually fail at runtime: the storyboards live in
                        // App.xaml but target "CardBorder", a name that only exists inside each
                        // card DataTemplate. That lookup happens when the animation starts,
                        // so the compiler proves nothing - a wrong name throws on first hover.
                        // Begin() resolves names against the element's own namescope, exactly as
                        // the trigger's BeginStoryboard does.
                        var zoomIn = Dispatcher.Invoke(() => (System.Windows.Media.Animation.Storyboard)_mainWindow.LibraryPage.FindResource("PosterCardZoomIn"));
                        var zoomOut = Dispatcher.Invoke(() => (System.Windows.Media.Animation.Storyboard)_mainWindow.LibraryPage.FindResource("PosterCardZoomOut"));

                        Dispatcher.Invoke(() => zoomIn.Begin(card, isControllable: true));
                        double peak = 1.0;
                        for (int t = 0; t < 80 && peak < 1.04; t++)
                        {
                            System.Threading.Thread.Sleep(25);
                            peak = Math.Max(peak, Dispatcher.Invoke(() => ScaleOf(card).ScaleX));
                        }
                        if (peak < 1.04) throw new Exception($"Zoom-in did not scale the card: ScaleX peaked at {peak:F3}, expected ~1.05.");

                        double sy = Dispatcher.Invoke(() => ScaleOf(card).ScaleY);
                        double sx = Dispatcher.Invoke(() => ScaleOf(card).ScaleX);
                        if (Math.Abs(sy - sx) > 0.001) throw new Exception($"Non-uniform zoom: ScaleX={sx:F3} ScaleY={sy:F3}.");

                        // Proof for the eye, captured while the card is still enlarged.
                        string shot = Path.Combine(Path.GetTempPath(), "traytrigger-poster-zoom.png");
                        Dispatcher.Invoke(() => CaptureVisual(_mainWindow, 1020, 760, shot));
                        LoggingService.Info("PosterZoomTest", $"captured zoomed card to {shot}");

                        // And it must come back down, or cards stay permanently enlarged.
                        Dispatcher.Invoke(() => zoomOut.Begin(card, isControllable: true));
                        double settled = 2.0;
                        for (int t = 0; t < 80 && settled > 1.001; t++)
                        {
                            System.Threading.Thread.Sleep(25);
                            settled = Dispatcher.Invoke(() => ScaleOf(card).ScaleX);
                        }
                        if (settled > 1.001) throw new Exception($"Card did not return to its resting size: ScaleX={settled:F3}.");

                        // Best effort on top of that: drive the real pointer and see whether the
                        // trigger fires by itself. Synthetic input does not reliably reach a
                        // background-launched window, so this reports but never fails the run.
                        var mid = Dispatcher.Invoke(() => card.PointToScreen(new Point(card.ActualWidth / 2, card.ActualHeight / 2)));
                        SetCursorPos((int)mid.X, (int)mid.Y);
                        double hoverPeak = 1.0;
                        for (int t = 0; t < 40 && hoverPeak < 1.04; t++)
                        {
                            System.Threading.Thread.Sleep(25);
                            hoverPeak = Math.Max(hoverPeak, Dispatcher.Invoke(() => ScaleOf(card).ScaleX));
                        }
                        bool hovered = Dispatcher.Invoke(() => card.IsMouseOver);
                        SetCursorPos(restore.X, restore.Y);
                        string hoverNote = hovered
                            ? $"live hover fired the trigger, ScaleX {hoverPeak:F3}"
                            : "live hover not reproducible here (synthetic input never reached the window)";

                        outcome = $"[TEST_POSTER_ZOOM_PASSED] storyboard zoomed to {peak:F3} and released to {settled:F3}; {hoverNote}";
                    }
                    catch (Exception ex)
                    {
                        outcome = "[TEST_POSTER_ZOOM_FAILED] " + ex.Message;
                    }
                    finally
                    {
                        SetCursorPos(restore.X, restore.Y);
                    }

                    LoggingService.Info("PosterZoomTest", outcome);
                    Console.WriteLine(outcome);
                    Dispatcher.Invoke(ExitApplication);
                }) { IsBackground = true };
                zoomWorker.Start();
                return;
            }

            if (e.Args[i].Equals("--test-context-menus", StringComparison.OrdinalIgnoreCase))
            {
                // Both menus live in Window.Resources and are parsed the first time one is shown,
                // not at build time - so a wrong x:Static enum member, a missing converter, or a
                // binding to a property that does not exist all survive a green build and throw
                // (or silently render an empty submenu) on the first right-click. This opens each
                // menu for real and reads back what it rendered.
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                _mainViewModel.Games.Clear();
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(new GameEntry
                {
                    Name = "Menu Test Steam", Category = "Action", ExecutablePath = "steam://rungameid/220",
                    IsSteamGame = true, ImportedFrom = LauncherPlatform.Steam, SteamAppId = "220"
                }));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(new GameEntry
                {
                    Name = "Menu Test Local", Category = "Action",
                    ExecutablePath = Path.Combine(winDir, "explorer.exe")
                }));
                _mainViewModel.RebuildCategories();

                _mainViewModel.CurrentSection = NavSection.Library;
                _mainWindow.Show();
                _mainWindow.Activate();

                var menuWorker = new System.Threading.Thread(() =>
                {
                    string outcome;
                    try
                    {
                        System.Threading.Thread.Sleep(600);

                        var singleHeaders = Dispatcher.Invoke(() =>
                            OpenMenuAndReadHeaders("GameItemContextMenu", _mainViewModel.Games[0]));
                        System.Threading.Thread.Sleep(200);

                        foreach (string required in new[] { "Play", "Performance Profile", "CPU Cores", "Launch Options", "Change", "Steam", "Remove from Library" })
                        {
                            if (!singleHeaders.Contains(required))
                                throw new Exception($"Single-game menu is missing '{required}'. Rendered: {string.Join(" | ", singleHeaders)}");
                        }
                        // The submenus are the new part; an empty one means its items failed to build.
                        foreach (string child in new[] { "Optimized", "Aggressive", "Run as Administrator", "Close Launcher After Game Exits", "Match...", "Poster Artwork...", "Verify Game Files" })
                        {
                            if (!singleHeaders.Contains(child))
                                throw new Exception($"Single-game submenu item '{child}' did not render. Rendered: {string.Join(" | ", singleHeaders)}");
                        }

                        // Two selected: the batch menu is shown instead, and must offer the same
                        // three quick-setting submenus under the same names.
                        var batchHeaders = Dispatcher.Invoke(() =>
                        {
                            foreach (var card in _mainViewModel.Games) card.IsSelected = true;
                            _mainViewModel.Library.SelectAllCommand.Execute(null);
                            return OpenMenuAndReadHeaders("GameBatchContextMenu", _mainViewModel);
                        });
                        System.Threading.Thread.Sleep(200);

                        foreach (string required in new[] { "Performance Profile", "CPU Cores", "Launch Options", "Change Category...", "Remove from Library" })
                        {
                            if (!batchHeaders.Contains(required))
                                throw new Exception($"Batch menu is missing '{required}'. Rendered: {string.Join(" | ", batchHeaders)}");
                        }
                        if (!batchHeaders.Any(h => h.Contains("games selected", StringComparison.Ordinal)))
                            throw new Exception($"Batch menu lost its selection-count header. Rendered: {string.Join(" | ", batchHeaders)}");

                        outcome = $"[TEST_CONTEXT_MENUS_PASSED] single-game menu rendered {singleHeaders.Count} items, batch menu {batchHeaders.Count}";
                    }
                    catch (Exception ex)
                    {
                        outcome = "[TEST_CONTEXT_MENUS_FAILED] " + ex.Message;
                    }

                    LoggingService.Info("ContextMenuTest", outcome);
                    Console.WriteLine(outcome);
                    Dispatcher.Invoke(ExitApplication);
                }) { IsBackground = true };
                menuWorker.Start();
                return;
            }

            if (e.Args[i].Equals("--test-library-filter", StringComparison.OrdinalIgnoreCase))
            {
                // LibraryFilterTests covers the filtering rules. What it cannot cover is the
                // flyout: a Popup whose ItemsControl nests a second ItemsControl over two view
                // model types, bound through a converter to a property on a nested view model.
                // All of that resolves at render time, so a green build and a green unit suite
                // both prove nothing about whether a tick box ever appears on screen.
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string exe = Path.Combine(winDir, "explorer.exe");
                _mainViewModel.Games.Clear();
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(new GameEntry
                {
                    Name = "Filter Test Steam", Category = "Action", ExecutablePath = "steam://rungameid/220",
                    IsSteamGame = true, ImportedFrom = LauncherPlatform.Steam
                }));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(new GameEntry
                {
                    Name = "Filter Test Local", Category = "Action", ExecutablePath = exe
                }));
                _mainViewModel.RebuildCategories();

                _mainViewModel.CurrentSection = NavSection.Library;
                _mainWindow.Show();
                _mainWindow.Activate();

                var filterWorker = new System.Threading.Thread(() =>
                {
                    string outcome;
                    try
                    {
                        System.Threading.Thread.Sleep(600); // let the toolbar lay out

                        var filter = _mainViewModel.Library.Filter;

                        // Filters persist to settings, so a run that threw before reaching Clear
                        // leaves a tick behind and the next run starts with games already hidden -
                        // which shows up as a baffling "expected 2 games, saw 1" that has nothing
                        // to do with the change under test. Start from a known-clear state.
                        Dispatcher.Invoke(filter.ClearAll);
                        System.Threading.Thread.Sleep(150);

                        // The popup is closed at rest, so its contents are not in the tree yet -
                        // opening it is what forces the templates to expand.
                        Dispatcher.Invoke(() => filter.IsOpen = true);
                        System.Threading.Thread.Sleep(500);

                        // Every touch of a DependencyObject stays inside a Dispatcher.Invoke: this
                        // thread does not own them, and popup.Child read from out here throws.
                        const string steamKey = "launcher:steam";
                        var (boxCount, renderedKeys, steamBox) = Dispatcher.Invoke(() =>
                        {
                            var popup = FindVisualChild<System.Windows.Controls.Primitives.Popup>(_mainWindow, p => p.IsOpen);
                            if (popup?.Child == null) return (0, new List<string>(), (System.Windows.Controls.Primitives.ToggleButton?)null);
                            var found = FindVisualChildren<System.Windows.Controls.Primitives.ToggleButton>(popup.Child).ToList();
                            var keys = found.Select(b => (b.DataContext as FilterOption)?.Key ?? "?").ToList();
                            return (found.Count, keys, found.FirstOrDefault(b => (b.DataContext as FilterOption)?.Key == steamKey));
                        });

                        if (boxCount == 0) throw new Exception("The filter popup did not open, or opened and rendered no option rows - a template or converter failed to resolve.");
                        if (steamBox == null) throw new Exception($"No '{steamKey}' option row rendered. Rendered: {string.Join(", ", renderedKeys)}");

                        int before = Dispatcher.Invoke(() => _mainViewModel.Library.FilteredGames.Cast<object>().Count());

                        // Tick it the way a user does, through the control, not the view model -
                        // that is what exercises the two-way binding.
                        Dispatcher.Invoke(() => steamBox.IsChecked = true);
                        System.Threading.Thread.Sleep(250);

                        int after = Dispatcher.Invoke(() => _mainViewModel.Library.FilteredGames.Cast<object>().Count());
                        if (before != 2) throw new Exception($"Expected 2 games visible before filtering, saw {before}.");
                        if (after != 1) throw new Exception($"Ticking '{steamKey}' should leave 1 game visible, saw {after}.");
                        if (!Dispatcher.Invoke(() => filter.HasActiveFilters)) throw new Exception("HasActiveFilters stayed false - the count badge would never appear.");

                        // Selection is shown by a blue check in the row's gutter, and nothing is
                        // drawn while it is off - the row never fills. If that trigger stops firing
                        // there is nothing at all on screen saying which filters are on.
                        var (tickShown, tickColor) = Dispatcher.Invoke(() =>
                        {
                            var tick = steamBox!.Template.FindName("Tick", steamBox) as System.Windows.Shapes.Path;
                            return (tick?.Visibility == Visibility.Visible, (tick?.Stroke as SolidColorBrush)?.Color.ToString() ?? "<none>");
                        });
                        if (!tickShown) throw new Exception("A ticked filter option shows no check.");
                        string accentText = ((SolidColorBrush)Current.Resources["BrushAccentText"]).Color.ToString();
                        if (!string.Equals(tickColor, accentText, StringComparison.OrdinalIgnoreCase))
                            throw new Exception($"The check is '{tickColor}', expected the accent text blue '{accentText}'.");

                        // And the row has to span its list, not hug the label, so the whole line
                        // is the target and the hover wash is a full-width band.
                        double rowGap = Dispatcher.Invoke(() =>
                        {
                            DependencyObject? parent = steamBox!;
                            while (parent != null && parent is not ItemsControl) parent = VisualTreeHelper.GetParent(parent);
                            return parent is ItemsControl list ? list.ActualWidth - steamBox!.ActualWidth : double.NaN;
                        });
                        if (double.IsNaN(rowGap) || rowGap > 2)
                            throw new Exception($"Option rows do not span their list - {rowGap:0.#}px narrower, so only the label is a target.");

                        // The badge is a Border+TextBlock bound to ActiveFilterCount inside the
                        // button's content Grid. Nothing above proves it rendered, or that the
                        // number in it is the count rather than, say, an unresolved binding.
                        string badge = Dispatcher.Invoke(() =>
                            !_mainWindow.LibraryPage.LibraryFilterBadge.IsVisible
                                ? "<hidden>"
                                : (_mainWindow.LibraryPage.LibraryFilterBadge.Child as TextBlock)?.Text ?? "<no text>");
                        if (badge != "1") throw new Exception($"The count badge did not render '1' for one active filter. Saw: '{badge}'.");

                        // The badge overlays the button's top-right corner, so it has to be square
                        // in that corner and it must not eat the clicks underneath it.
                        var badgeGeometry = Dispatcher.Invoke(() =>
                        {
                            var b = _mainWindow.LibraryPage.LibraryFilterBadge;
                            var btn = _mainWindow.LibraryPage.LibraryFilterButton;
                            var badgeTopRight = b.PointToScreen(new Point(b.ActualWidth, 0));
                            var buttonTopRight = btn.PointToScreen(new Point(btn.ActualWidth, 0));
                            var glyph = FindVisualChildren<TextBlock>(btn).FirstOrDefault();
                            var glyphMid = glyph == null ? new Point(double.NaN, double.NaN)
                                : glyph.PointToScreen(new Point(glyph.ActualWidth / 2, glyph.ActualHeight / 2));
                            return (Dx: badgeTopRight.X - buttonTopRight.X, Dy: badgeTopRight.Y - buttonTopRight.Y,
                                    CoversGlyphCentre: !double.IsNaN(glyphMid.X)
                                        && glyphMid.X >= badgeTopRight.X - b.ActualWidth && glyphMid.X <= badgeTopRight.X
                                        && glyphMid.Y >= badgeTopRight.Y && glyphMid.Y <= badgeTopRight.Y + b.ActualHeight,
                                    HitTestable: b.IsHitTestVisible);
                        });
                        if (Math.Abs(badgeGeometry.Dx) > 6 || Math.Abs(badgeGeometry.Dy) > 6)
                            throw new Exception($"The badge is not in the button's top-right corner (off by {badgeGeometry.Dx:0.#},{badgeGeometry.Dy:0.#}px) - the button template centres its content, which parks the badge on the glyph.");
                        if (badgeGeometry.CoversGlyphCentre)
                            throw new Exception("The badge is sitting on top of the filter glyph.");
                        if (badgeGeometry.HitTestable)
                            throw new Exception("The badge is hit-testable and will swallow clicks meant for the button.");

                        // Right edges should line up. A fixed HorizontalOffset only matched at one
                        // popup width; the placement callback has to hold at whatever width the
                        // content lands on.
                        double drift = Dispatcher.Invoke(() =>
                        {
                            var popup = FindVisualChild<System.Windows.Controls.Primitives.Popup>(_mainWindow, p => p.IsOpen);
                            if (popup?.Child is not FrameworkElement panel) return double.NaN;
                            double panelRight = panel.PointToScreen(new Point(panel.ActualWidth, 0)).X;
                            double buttonRight = _mainWindow.LibraryPage.LibraryFilterButton.PointToScreen(new Point(_mainWindow.LibraryPage.LibraryFilterButton.ActualWidth, 0)).X;
                            return Math.Abs(panelRight - buttonRight);
                        });
                        if (double.IsNaN(drift)) throw new Exception("Could not measure the flyout - it was not open when placement was checked.");
                        if (drift > 2) throw new Exception($"The flyout is not right-aligned with its button: {drift:0.#}px of drift.");

                        // Captured with the flyout shut, because that is the only state where the
                        // blue dot is the sole indication that games are being hidden. (A Popup is
                        // its own HWND and never appears in a PrintWindow capture anyway.)
                        Dispatcher.Invoke(() => filter.IsOpen = false);
                        System.Threading.Thread.Sleep(400);
                        string shot = Path.Combine(Path.GetTempPath(), "traytrigger-library-filter.png");
                        Dispatcher.Invoke(() => CaptureVisual(_mainWindow, 1020, 760, shot));

                        // Clear from inside the flyout, which is the only place it exists: it must
                        // empty the filter and untick the box on screen. It is a reset, not a close,
                        // so the flyout stays open for the next tick.
                        Dispatcher.Invoke(() => filter.IsOpen = true);
                        System.Threading.Thread.Sleep(300);
                        Dispatcher.Invoke(() => filter.ClearCommand.Execute(null));
                        System.Threading.Thread.Sleep(250);
                        int cleared = Dispatcher.Invoke(() => _mainViewModel.Library.FilteredGames.Cast<object>().Count());
                        if (cleared != 2) throw new Exception($"Clear should restore all 2 games, saw {cleared}.");
                        if (Dispatcher.Invoke(() => steamBox.IsChecked == true)) throw new Exception("Clear emptied the filter but left the tick box checked on screen.");
                        if (!Dispatcher.Invoke(() => filter.IsOpen)) throw new Exception("Clear closed the flyout - it is a reset, and the next tick should not need the flyout opened again.");

                        if (Dispatcher.Invoke(() => _mainWindow.LibraryPage.LibraryFilterBadge.IsVisible))
                            throw new Exception("The badge survived Clear - it should disappear at zero, not show a 0.");

                        outcome = $"[TEST_LIBRARY_FILTER_PASSED] {boxCount} option rows rendered; ticking Steam went {before} -> {after} games, badge read 1, flyout right-aligned within {drift:0.#}px, Clear restored {cleared} and left the flyout open; screenshot {shot}";
                    }
                    catch (Exception ex)
                    {
                        outcome = "[TEST_LIBRARY_FILTER_FAILED] " + ex.Message;
                    }

                    LoggingService.Info("LibraryFilterTest", outcome);
                    Console.WriteLine(outcome);
                    Dispatcher.Invoke(ExitApplication);
                }) { IsBackground = true };
                filterWorker.Start();
                return;
            }

            if (e.Args[i].Equals("--test-live-settings", StringComparison.OrdinalIgnoreCase))
            {
                // PerformanceProfileService used to be built with its convenience constructor,
                // whose provider is () => storageService.LoadSettings(): a disk read plus key
                // decryption on every profile apply and restore, returning a detached copy of
                // settings rather than the object the UI is editing. Reference equality is the
                // whole point of the fix, so assert exactly that.
                var live = _mainViewModel.Settings;
                var seen = _performanceProfileService.CurrentSettingsForTests;
                if (!ReferenceEquals(live, seen))
                    throw new Exception("PerformanceProfileService is not reading the live AppSettings instance - it is re-loading a detached copy from disk.");

                // And prove it follows unsaved edits, which a disk-reading provider cannot.
                bool original = live.CreateRestorePointBeforeTweaks;
                try
                {
                    live.CreateRestorePointBeforeTweaks = !original;
                    if (_performanceProfileService.CurrentSettingsForTests.CreateRestorePointBeforeTweaks != !original)
                        throw new Exception("PerformanceProfileService did not observe an unsaved in-memory settings change.");
                }
                finally
                {
                    live.CreateRestorePointBeforeTweaks = original;
                }

                LoggingService.Info("LiveSettingsTest", "[TEST_LIVE_SETTINGS_PASSED] profile service reads the live AppSettings instance");
                Console.WriteLine("[TEST_LIVE_SETTINGS_PASSED] profile service reads the live AppSettings instance");
                ExitApplication();
                return;
            }

            // --screenshot-tray-search / --test-tray-search (App.TraySearchDiagnostics.cs).
            if (TryHandleTraySearchDevArgs(e, i)) return;
            if (TryHandleCloseGameDevArgs(e, i)) return;
            if (TryHandleSuspendDevArgs(e, i)) return;
            if (TryHandleRestoreDevArgs(e, i)) return;

            // --test-automation-names <out.txt>: controls a screen reader can't name (App.AutomationNameAudit.cs).
            if (e.Args[i].Equals("--test-automation-names", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunAutomationNameAudit(e.Args[i + 1]);
                return;
            }

            // --test-column-drag <out.txt>: the Details List column handles dragged step by step (App.ColumnDragCheck.cs).
            if (e.Args[i].Equals("--test-column-drag", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunColumnDragCheck(e.Args[i + 1]);
                return;
            }

            // --test-card-keys <out.txt>: arrow keys, Home, End and Page Down in each card view (App.CardKeysCheck.cs).
            if (e.Args[i].Equals("--test-card-keys", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunCardKeysCheck(e.Args[i + 1]);
                return;
            }

            // --test-gamepad <out.txt>: the controller navigation driven by made-up readings (App.GamepadCheck.cs).
            if (e.Args[i].Equals("--test-gamepad", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunGamepadCheck(e.Args[i + 1]);
                return;
            }

            // --test-controllers <out.txt> [seconds]: what the real controllers report, XInput and PlayStation (App.GamepadCheck.cs).
            if (e.Args[i].Equals("--test-controllers", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunControllersCheck(e.Args[i + 1], i + 2 < e.Args.Length && int.TryParse(e.Args[i + 2], out int seconds) ? seconds : 5);
                return;
            }

            // --test-fullscreen <out.txt>: the full-screen Library on and off, and that everything goes back (App.FullScreenCheck.cs).
            if (e.Args[i].Equals("--test-fullscreen", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunFullScreenCheck(e.Args[i + 1]);
                return;
            }

            // --screenshot-beta <out-dir> [WxH]: the 2.2.0 features, Desktop and Fullscreen mode side by side (App.BetaShots.cs).
            if (e.Args[i].Equals("--screenshot-beta", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunBetaShots(e.Args[i + 1], i + 2 < e.Args.Length ? e.Args[i + 2] : null);
                return;
            }

            // --screenshot-walkthrough <out-dir> [scene...]: the site's moving walkthrough, a clip a scene (App.WalkthroughRecorder.cs).
            if (e.Args[i].Equals("--screenshot-walkthrough", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunWalkthroughRecorder(e.Args[i + 1], e.Args.Skip(i + 2).ToArray());
                return;
            }

            // --test-panel-corners <out-dir>: the side panel as it is on screen, games and tools, Desktop and Fullscreen mode (App.PanelCornersCheck.cs).
            if (e.Args[i].Equals("--test-panel-corners", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunPanelCornersCheck(e.Args[i + 1]);
                return;
            }

            // --screenshot-fullscreen <out-dir> ["game name"] [WxH]: the full-screen Library at a TV's size, and Game Details over it (App.FullScreenShots.cs).
            if (e.Args[i].Equals("--screenshot-fullscreen", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunFullScreenShots(e.Args[i + 1], i + 2 < e.Args.Length ? e.Args[i + 2] : null, i + 3 < e.Args.Length ? e.Args[i + 3] : null);
                return;
            }

            // --test-tab-order <out.txt>: every Tab stop in the Library's views and Game Details (App.TabOrderCheck.cs).
            if (e.Args[i].Equals("--test-tab-order", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunTabOrderCheck(e.Args[i + 1]);
                return;
            }

            // --test-layout-audit <out.txt>: text cut off and elements clipped on each page and dialog (App.LayoutAudit.cs).
            if (e.Args[i].Equals("--test-layout-audit", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunLayoutAudit(e.Args[i + 1]);
                return;
            }

            // --test-theme-picker <out.txt>: the color picker driven by keys and typing (App.ThemePickerTest.cs).
            if (e.Args[i].Equals("--test-theme-picker", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunThemePickerTest(e.Args[i + 1]);
                return;
            }

            // --test-dialog-keys <out.txt>: Esc and Enter in each dialog (App.DialogKeyTests.cs).
            if (e.Args[i].Equals("--test-dialog-keys", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                RunDialogKeyTests(e.Args[i + 1]);
                return;
            }

            if (e.Args[i].Equals("--test-dialog-cloak", StringComparison.OrdinalIgnoreCase))
            {
                // Regression guard for the 1.4.1-beta.2 bug: FileDialogCloak polled for a
                // *direct child* named DirectUIHWND to decide the shell view had painted. The
                // folder picker nests its view deeper, so that never matched and every "Add
                // Folder" dialog stayed cloaked until the 450 ms fail-safe - visible in the log
                // only as "fail-safe at 739 ms" where a working detection says "painted".
                // Both dialog types are driven here because only the folder one regressed, and
                // nothing would have caught it: the fail-safe makes a broken detector look fine.
                var cloakFailures = new List<string>();
                foreach (var (label, dialog) in new (string, Microsoft.Win32.CommonDialog)[]
                {
                    ("OpenFolderDialog", new Microsoft.Win32.OpenFolderDialog { Title = "Cloak test (closes itself)" }),
                    ("OpenFileDialog", new Microsoft.Win32.OpenFileDialog { Title = "Cloak test (closes itself)", Filter = "All files (*.*)|*.*" }),
                })
                {
                    // ShowDialog blocks this thread, so the auto-close has to come from another
                    // one. It waits out the full fail-safe window before closing, otherwise the
                    // dialog could vanish before the detector had a chance either way.
                    var closer = new System.Threading.Thread(() =>
                    {
                        var deadline = DateTime.UtcNow.AddSeconds(10);
                        while (DateTime.UtcNow < deadline)
                        {
                            System.Threading.Thread.Sleep(50);
                            IntPtr h = FileDialogCloak.LastDialogHandle;
                            if (h == IntPtr.Zero || FileDialogCloak.LastRevealReason == null) continue;
                            System.Threading.Thread.Sleep(150);
                            PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                            return;
                        }
                    }) { IsBackground = true };
                    closer.Start();

                    FileDialogCloak.Show(dialog);
                    closer.Join(TimeSpan.FromSeconds(12));

                    string reason = FileDialogCloak.LastRevealReason ?? "<never revealed>";
                    LoggingService.Info("DialogCloakTest", $"{label}: revealed via '{reason}'");
                    if (!reason.Contains("painted", StringComparison.Ordinal))
                    {
                        cloakFailures.Add($"{label} revealed via '{reason}' - shell view was never detected.");
                    }
                }

                if (cloakFailures.Count > 0)
                    throw new Exception("Dialog cloak detection failed: " + string.Join(" | ", cloakFailures));

                LoggingService.Info("DialogCloakTest", "[TEST_DIALOG_CLOAK_PASSED] both dialog types revealed on shell-view detection, not the fail-safe");
                Console.WriteLine("[TEST_DIALOG_CLOAK_PASSED] both dialog types revealed on shell-view detection, not the fail-safe");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-reset-settings", StringComparison.OrdinalIgnoreCase))
            {
                // Mutate some settings
                _mainViewModel.SettingsVM.ShowRecentInTray = false;
                _mainViewModel.SettingsVM.MaxRecentInTray = 15;
                _mainViewModel.SettingsVM.GroupTrayMenuByCategory = false;
                _mainViewModel.SettingsVM.TrayMenuSortOption = "Cumulative Playtime";
                _mainViewModel.SettingsVM.VerboseLoggingEnabled = true;

                // Reset to defaults without prompt
                _mainViewModel.SettingsVM.ResetSettingsToDefaults(promptConfirm: false);

                // Assert expected defaults
                if (!_mainViewModel.SettingsVM.ShowRecentInTray) throw new Exception("Expected ShowRecentInTray=true after reset");
                if (_mainViewModel.SettingsVM.MaxRecentInTray != 5) throw new Exception($"Expected MaxRecentInTray=5 after reset, got {_mainViewModel.SettingsVM.MaxRecentInTray}");
                if (!_mainViewModel.SettingsVM.GroupTrayMenuByCategory) throw new Exception("Expected GroupTrayMenuByCategory=true after reset");
                if (_mainViewModel.SettingsVM.TrayMenuSortOption != "Alphabetical (A - Z)") throw new Exception($"Expected TrayMenuSortOption='Alphabetical (A - Z)' after reset, got {_mainViewModel.SettingsVM.TrayMenuSortOption}");
                if (_mainViewModel.SettingsVM.VerboseLoggingEnabled) throw new Exception("Expected VerboseLoggingEnabled=false after reset");
                if (!_mainViewModel.SettingsVM.AlwaysShowTrayIcon) throw new Exception("Expected AlwaysShowTrayIcon=true after reset");
                if (!_mainViewModel.SettingsVM.AutoCategorizeFromSteam) throw new Exception("Expected AutoCategorizeFromSteam=true after reset");
                if (!_mainViewModel.SettingsVM.SearchOfficialTitleOnline) throw new Exception("Expected SearchOfficialTitleOnline=true after reset");
                if (!_mainViewModel.SettingsVM.UseVerticalPosterArt) throw new Exception("Expected UseVerticalPosterArt=true after reset");
                if (_mainViewModel.SettingsVM.UseRawgMetadata) throw new Exception("Expected UseRawgMetadata=false after reset");
                if (_mainViewModel.SettingsVM.UseSteamGridDbArt) throw new Exception("Expected UseSteamGridDbArt=false after reset");
                if (_mainViewModel.SettingsVM.StartWithWindows) throw new Exception("Expected StartWithWindows=false after reset");
                if (!_mainViewModel.SettingsVM.StartMinimizedToTray) throw new Exception("Expected StartMinimizedToTray=true after reset");

                Console.WriteLine("TEST_RESET_SETTINGS_PASSED");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-settings-navigation", StringComparison.OrdinalIgnoreCase))
            {
                _mainViewModel.CurrentSection = NavSection.About;
                if (_mainViewModel.CurrentSection != NavSection.About) throw new Exception("Expected About section");

                _mainViewModel.OpenDiagnosticsSettingsCommand.Execute(null);
                if (_mainViewModel.CurrentSection != NavSection.Settings) throw new Exception("Expected Settings section after OpenDiagnosticsSettings");
                if (_mainViewModel.SettingsVM.SelectedTab != SettingsCategoryTab.Diagnostics) throw new Exception("Expected Diagnostics tab");
                if (!_mainViewModel.SettingsVM.ShowDiagnosticsSection) throw new Exception("Expected ShowDiagnosticsSection to be true");
                if (_mainViewModel.SettingsVM.ShowGeneralSection) throw new Exception("Expected ShowGeneralSection to be false on Diagnostics tab");
                if (_mainViewModel.SettingsVM.ShowLibrarySection) throw new Exception("Expected ShowLibrarySection to be false on Diagnostics tab");
                if (_mainViewModel.SettingsVM.ShowTrayMenuSection) throw new Exception("Expected ShowTrayMenuSection to be false on Diagnostics tab");

                _mainViewModel.SettingsVM.SelectGeneralTabCommand.Execute(null);
                if (!_mainViewModel.SettingsVM.ShowGeneralSection) throw new Exception("Expected ShowGeneralSection to be true on General tab");
                if (_mainViewModel.SettingsVM.ShowDiagnosticsSection) throw new Exception("Expected ShowDiagnosticsSection to be false on General tab");

                _mainViewModel.SettingsVM.SelectTrayMenuTabCommand.Execute(null);
                if (!_mainViewModel.SettingsVM.ShowTrayMenuSection) throw new Exception("Expected ShowTrayMenuSection to be true on Tray Menu tab");
                if (_mainViewModel.SettingsVM.ShowGeneralSection || _mainViewModel.SettingsVM.ShowLaunchersSection || _mainViewModel.SettingsVM.ShowLibrarySection || _mainViewModel.SettingsVM.ShowDiagnosticsSection)
                    throw new Exception("Expected only the Tray Menu section on Tray Menu tab");

                _mainViewModel.SettingsVM.SelectControlsTabCommand.Execute(null);
                if (!_mainViewModel.SettingsVM.ShowControlsSection || _mainViewModel.SettingsVM.ShowGeneralSection || _mainViewModel.SettingsVM.ShowLibrarySection)
                    throw new Exception("Expected only the Controls section on Controls tab");

                Console.WriteLine("TEST_SETTINGS_NAVIGATION_PASSED");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-system-navigation", StringComparison.OrdinalIgnoreCase))
            {
                _mainViewModel.CurrentSection = NavSection.System;
                if (_mainViewModel.CurrentSection != NavSection.System) throw new Exception("Expected System section");

                _mainViewModel.SystemVM.SelectSpecsTabCommand.Execute(null);
                if (_mainViewModel.SystemVM.CurrentSubSection != SystemSubSection.HardwareSpecs) throw new Exception("Expected HardwareSpecs sub-section");
                if (!_mainViewModel.SystemVM.IsSpecsTab) throw new Exception("Expected IsSpecsTab=true");
                if (_mainViewModel.SystemVM.IsTweaksTab) throw new Exception("Expected IsTweaksTab=false");
                if (!_mainViewModel.SystemVM.ShowSpecsSection) throw new Exception("Expected ShowSpecsSection=true on Specs tab");
                if (_mainViewModel.SystemVM.ShowTweaksSection) throw new Exception("Expected ShowTweaksSection=false on Specs tab");

                _mainViewModel.SystemVM.SelectTweaksTabCommand.Execute(null);
                if (_mainViewModel.SystemVM.CurrentSubSection != SystemSubSection.PerformanceTweaks) throw new Exception("Expected PerformanceTweaks sub-section");
                if (!_mainViewModel.SystemVM.IsTweaksTab) throw new Exception("Expected IsTweaksTab=true");
                if (_mainViewModel.SystemVM.IsSpecsTab) throw new Exception("Expected IsSpecsTab=false");
                if (!_mainViewModel.SystemVM.ShowTweaksSection) throw new Exception("Expected ShowTweaksSection=true on Tweaks tab");
                if (_mainViewModel.SystemVM.ShowSpecsSection) throw new Exception("Expected ShowSpecsSection=false on Tweaks tab");

                _mainViewModel.SystemVM.SelectGameProfilesTabCommand.Execute(null);
                if (_mainViewModel.SystemVM.CurrentSubSection != SystemSubSection.GameProfiles) throw new Exception("Expected GameProfiles sub-section");
                if (!_mainViewModel.SystemVM.ShowGameProfilesSection) throw new Exception("Expected ShowGameProfilesSection=true on Profiles tab");
                if (_mainViewModel.SystemVM.ShowSpecsSection || _mainViewModel.SystemVM.ShowTweaksSection) throw new Exception("Expected only the Profiles section on Profiles tab");

                Console.WriteLine("TEST_SYSTEM_NAVIGATION_PASSED");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-about-navigation", StringComparison.OrdinalIgnoreCase))
            {
                _mainViewModel.CurrentSection = NavSection.About;
                if (_mainViewModel.CurrentSection != NavSection.About) throw new Exception("Expected About section");
                if (!_mainViewModel.IsAboutView) throw new Exception("Expected IsAboutView=true");

                _mainViewModel.SelectAboutOverviewTabCommand.Execute(null);
                if (_mainViewModel.CurrentAboutSection != AboutSubSection.Overview) throw new Exception("Expected Overview sub-section");
                if (!_mainViewModel.IsAboutOverviewTab) throw new Exception("Expected IsAboutOverviewTab=true");
                if (!_mainViewModel.ShowAboutOverviewSection) throw new Exception("Expected ShowAboutOverviewSection=true on Overview tab");
                if (_mainViewModel.ShowAboutKeyFeaturesSection) throw new Exception("Expected ShowAboutKeyFeaturesSection=false on Overview tab");

                _mainViewModel.SelectAboutKeyFeaturesTabCommand.Execute(null);
                if (_mainViewModel.CurrentAboutSection != AboutSubSection.KeyFeatures) throw new Exception("Expected Key Features sub-section");
                if (!_mainViewModel.IsAboutKeyFeaturesTab) throw new Exception("Expected IsAboutKeyFeaturesTab=true");
                if (!_mainViewModel.ShowAboutKeyFeaturesSection) throw new Exception("Expected ShowAboutKeyFeaturesSection=true on Key Features tab");
                if (_mainViewModel.ShowAboutOverviewSection) throw new Exception("Expected ShowAboutOverviewSection=false on Key Features tab");


                _mainViewModel.SelectAboutFeedbackTabCommand.Execute(null);
                if (_mainViewModel.CurrentAboutSection != AboutSubSection.Feedback) throw new Exception("Expected Feedback sub-section");
                if (!_mainViewModel.IsAboutFeedbackTab) throw new Exception("Expected IsAboutFeedbackTab=true");
                if (!_mainViewModel.ShowAboutFeedbackSection) throw new Exception("Expected ShowAboutFeedbackSection=true on Feedback tab");

                _mainViewModel.SelectAboutHelpTopicsTabCommand.Execute(null);
                if (_mainViewModel.CurrentAboutSection != AboutSubSection.HelpTopics) throw new Exception("Expected HelpTopics sub-section");
                if (!_mainViewModel.IsAboutHelpTopicsTab) throw new Exception("Expected IsAboutHelpTopicsTab=true");
                if (!_mainViewModel.ShowAboutHelpTopicsSection || _mainViewModel.ShowAboutFeedbackSection) throw new Exception("Expected only Help Topics on the Help Topics tab");

                // No All tab: one tab at a time, so only the chosen one shows.
                if (_mainViewModel.ShowAboutOverviewSection || _mainViewModel.ShowAboutKeyFeaturesSection)
                    throw new Exception("Expected only the chosen section on the Help Topics tab");

                Console.WriteLine("TEST_ABOUT_NAVIGATION_PASSED");
                ExitApplication();
                return;
            }

            if (e.Args[i].Equals("--test-library-tabs", StringComparison.OrdinalIgnoreCase))
            {
                _mainViewModel.CurrentSection = NavSection.Library;
                _mainViewModel.Games.Clear();

                var g1 = new GameEntry { Name = "Cyberpunk 2077", Category = "RPG" };
                var g2 = new GameEntry { Name = "Elden Ring", Category = "Action" };
                var g3 = new GameEntry { Name = "Portal 2", Category = "Steam", IsSteamGame = true };
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g1));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g2));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g3));
                _mainViewModel.RebuildCategories();

                // By name, not by count: All and Favorites are always there, then one per category.
                // A count alone broke when Favorites became a tab, and said nothing about which was extra.
                string[] expectedTabs = [LibraryConstants.AllCategory, LibraryConstants.FavoritesCategory, "Action", "RPG", "Steam"];
                var actualTabs = _mainViewModel.CategoryTabs.Select(t => t.Name).ToList();
                if (!actualTabs.OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(expectedTabs.OrderBy(n => n, StringComparer.Ordinal)))
                    throw new Exception($"Expected category tabs {string.Join(", ", expectedTabs)}; got {string.Join(", ", actualTabs)}");

                var allTab = _mainViewModel.CategoryTabs.FirstOrDefault(t => t.Name == "All");
                var rpgTab = _mainViewModel.CategoryTabs.FirstOrDefault(t => t.Name == "RPG");
                var actTab = _mainViewModel.CategoryTabs.FirstOrDefault(t => t.Name == "Action");
                var steamTab = _mainViewModel.CategoryTabs.FirstOrDefault(t => t.Name == "Steam");

                if (allTab == null || rpgTab == null || actTab == null || steamTab == null)
                    throw new Exception("Missing expected category tabs");

                if (allTab.DisplayName != "All Games")
                    throw new Exception($"Expected allTab.DisplayName='All Games', got '{allTab.DisplayName}'");

                // Switch to RPG
                rpgTab.SelectCommand.Execute(null);
                if (_mainViewModel.SelectedCategory != "RPG")
                    throw new Exception($"Expected SelectedCategory='RPG', got '{_mainViewModel.SelectedCategory}'");
                if (!rpgTab.IsSelected || allTab.IsSelected || actTab.IsSelected || steamTab.IsSelected)
                    throw new Exception("Tab IsSelected flags incorrect after selecting RPG");

                // Switch back to All
                allTab.SelectCommand.Execute(null);
                if (_mainViewModel.SelectedCategory != "All")
                    throw new Exception($"Expected SelectedCategory='All', got '{_mainViewModel.SelectedCategory}'");
                if (!allTab.IsSelected || rpgTab.IsSelected)
                    throw new Exception("Tab IsSelected flags incorrect after selecting All");

                Console.WriteLine("TEST_LIBRARY_TABS_PASSED");
                ExitApplication();
                return;
            }



            if ((e.Args[i].Equals("--screenshot-confirm", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-confirm", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                var dlg = new ModernDialog(
                    "Remove from Library",
                    "Remove \"The Blood of Dawnwalker\" from the library?",
                    "Only the shortcut in TrayTrigger is removed. The game's files aren't touched. You can undo this for 10 seconds.",
                    "Remove",
                    "Cancel",
                    DialogIconType.Delete);
                CaptureVisual(dlg, 470, 200, targetPng);
                ExitApplication();
                return;
            }

            // --screenshot-campaign <out-dir> <steam app id> "<name>": the frames the site, the README and the walkthrough GIF use for
            // Game Details. The game's text, rating, news and hero banner are the real ones from Steam (the page loads them as it opens);
            // only the setup on the game and the Played row are a demonstration, and nothing is written to the library or the settings.
            if (e.Args[i].Equals("--screenshot-campaign", StringComparison.OrdinalIgnoreCase) && i + 3 < e.Args.Length)
            {
                _skipSettingsSaveOnExit = true;
                string outDir = e.Args[i + 1];
                string appId = e.Args[i + 2];
                string title = e.Args[i + 3];
                var game = new GameEntry
                {
                    Name = title,
                    Category = "RPG",
                    SteamAppId = appId,
                    IsSteamGame = true,
                    ExecutablePath = $@"C:\Program Files (x86)\Steam\steamapps\common\{title.Replace(":", "")}\{title.Replace(":", "")}.exe",
                    CumulativePlaytimeMinutes = 52 * 60,
                    LastPlayed = DateTime.Now.AddHours(-3).AddMinutes(72),
                    PerformanceProfile = PerformanceProfileMode.Aggressive,
                    Hdr = HdrMode.On,
                    DisplayWidth = 2560,
                    DisplayHeight = 1440,
                    DisplayRefreshHz = 165,
                    Hotkey = "Ctrl+Alt+W",
                };
                var demoLog = new ActivityService(Path.Combine(Path.GetTempPath(), "tt-campaign-activity"), readOnly: true);
                var sessionStart = DateTime.Now.AddHours(-3);
                demoLog.Record(ActivityLevel.Change, $"Played {title} · 1h 12m", subject: title,
                    detail: $"Played: from {sessionStart:HH:mm} to {sessionStart.AddMinutes(72):HH:mm} · launched through Steam.\n"
                        + "Profile: Aggressive · changed: Ultimate Performance power plan · HDR on · NVIDIA power management: Prefer maximum performance.\n"
                        + "Put back: everything.");
                // TRAYTRIGGER_CAMPAIGN_ICON_EXE=<an exe>: the game's own icon, taken from that file, so the Icon card is not empty.
                // Only the extracted icon is used; the file's path is never shown.
                if (Environment.GetEnvironmentVariable("TRAYTRIGGER_CAMPAIGN_ICON_EXE") is { Length: > 0 } iconExe && File.Exists(iconExe))
                {
                    string icon = _iconExtractorService.ExtractAndCacheIcon(game.Id, iconExe, title);
                    if (!string.IsNullOrEmpty(icon)) game.IconPath = icon;
                }
                var campaignVm = new GameDetailsViewModel(game, new SteamMetadataService(), new SteamSearchService(),
                    editHost: DiagnosticEditHost(), heroArt: new HeroArtService(), activity: demoLog);
                var campaign = new GameDetailsDialog(campaignVm);
                PumpDispatcher(TimeSpan.FromSeconds(40), () => campaignVm.HasDetails && !campaignVm.IsLoading);
                WaitForHero(campaign, 30);
                PumpDispatcher(TimeSpan.FromSeconds(2));
                // The poster the page found for the game, as a library card would already hold it.
                if (string.IsNullOrWhiteSpace(game.CoverImagePath) && campaignVm.Details?.CoverImagePath is { Length: > 0 } found) game.CoverImagePath = found;
                File.WriteAllText(Path.Combine(outDir, "campaign.txt"),
                    $"name={game.Name}\ncover={game.CoverImagePath} exists={(game.CoverImagePath != null && File.Exists(game.CoverImagePath))}\nicon={game.IconPath}\nloaded={campaignVm.HasDetails}\n");
                bool Frame(string file, int height = 700)
                {
                    PumpDispatcher(TimeSpan.FromMilliseconds(900));
                    return CaptureVisual(campaign, 960, height, Path.Combine(outDir, file));
                }
                Frame("details-overview.png");
                // Tall enough to hold the whole Overview: both columns, the setup and the last session.
                Frame("details-overview-full.png", 1200);
                campaign.ShowSettings(GameEditSection.Artwork);
                Frame("details-artwork.png", 860);
                campaign.ShowSettings(GameEditSection.Performance);
                PumpDispatcher(TimeSpan.FromSeconds(2));
                Frame("details-performance.png", 860);
                campaign.ShowSettings(GameEditSection.Identity);
                Frame("details-match.png", 860);
                // The Media tab: the game's Steam trailers and screenshots, once their thumbnails have loaded.
                campaignVm.SelectedTab = GameDetailsTab.Media;
                PumpDispatcher(TimeSpan.FromSeconds(30), () => campaignVm.HasMedia && !campaignVm.IsMediaLoading);
                PumpDispatcher(TimeSpan.FromSeconds(6));
                Frame("details-media.png", 860);
                campaignVm.SelectedTab = GameDetailsTab.Overview;

                // The launch popup, with what the pre-launch script said in it.
                var target = LaunchTarget.ForGame(game) with { PerformanceProfile = PerformanceProfileMode.Aggressive };
                var popup = new LaunchPopupWindow();
                popup.Render(new LaunchPopupContent(LaunchPopupKind.Launching, target.Name, "Launching", "closed Dropbox and Google Drive", GetLaunchTargetIcon(target), null));
                // Drawn 2.4 times as large, as sharp as the rest, for a walkthrough that shows it big.
                const double popupZoom = 2.4;
                popup.Width = 320 * popupZoom;
                if (popup.Content is FrameworkElement popupCard) popupCard.LayoutTransform = new ScaleTransform(popupZoom, popupZoom);
                popup.Show();
                popup.Opacity = 1;
                popup.UpdateLayout();
                CaptureVisual(popup, (int)popup.ActualWidth, (int)popup.ActualHeight, Path.Combine(outDir, "launch-popup.png"));
                popup.Close();

                // The game's Played row in Activity & History, open, in this run's in-memory history (a capture never writes activity.json).
                if (ActivityService.Current is { } history)
                {
                    var playedRow = history.Record(ActivityLevel.Change, $"Played {title} · 1h 12m", subject: title,
                        detail: $"Played: from {sessionStart:HH:mm} to {sessionStart.AddMinutes(72):HH:mm} · launched through Steam.\n"
                            + "Profile: Aggressive · changed: Ultimate Performance power plan · HDR on · NVIDIA power management: Prefer maximum performance · Windows' multimedia scheduler settings.\n"
                            + "Put back: everything.\n"
                            + "Game: exempt from Windows power throttling.\n"
                            + "Scripts: pre-launch Example-CloseBackgroundApps.ps1 ran · closed Dropbox and Google Drive.\n"
                            + "Tools: MSI Afterburner started, closed after.",
                        groupKey: "played|campaign");
                    // Written when the session ended, as the app writes it.
                    playedRow.TimeUtc = sessionStart.AddMinutes(72).ToUniversalTime();
                    _mainViewModel.ActivityVM.Refresh();
                    if (_mainViewModel.ActivityVM.Groups.FirstOrDefault(g => g.Text.StartsWith($"Played {title}", StringComparison.Ordinal)) is { } row) row.IsExpanded = true;
                    campaign.Close();
                    _mainViewModel.CurrentSection = NavSection.Activity;
                    _mainWindow.Show();
                    _mainWindow.UpdateLayout();
                    PumpDispatcher(TimeSpan.FromMilliseconds(900));
                    CaptureVisual(_mainWindow, 960, 750, Path.Combine(outDir, "activity-played.png"));
                }
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-details", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-details", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                // A capture only: nothing it touches is written back to settings.json.
                _skipSettingsSaveOnExit = true;
                string targetPng = e.Args[i + 1];
                var game = new GameEntry
                {
                    Name = "The Blood of Dawnwalker",
                    Category = "Action RPG",
                    SteamAppId = "3751260",
                    IsSteamGame = false,
                    CumulativePlaytimeMinutes = 145,
                    LastPlayed = DateTime.Now.AddHours(-3)
                };

                var metaService = new SteamMetadataService();
                var searchService = new SteamSearchService();
                // "--screenshot-details <out.png> playing": as while the game runs (Close Game, Force Close).
                bool detailsPlaying = e.Args.Any(a => a.Equals("playing", StringComparison.OrdinalIgnoreCase));
                // "rich": some setup on the game and a Played row for it, to see Your setup with several rows and the Last session card.
                bool detailsRich = e.Args.Any(a => a.Equals("rich", StringComparison.OrdinalIgnoreCase));
                ActivityService? detailsActivity = null;
                if (detailsRich)
                {
                    game.PerformanceProfile = PerformanceProfileMode.Aggressive;
                    game.DisplayWidth = 2560; game.DisplayHeight = 1440; game.DisplayRefreshHz = 165;
                    game.Hotkey = "Ctrl+Alt+H"; game.RunAsAdmin = true;
                    detailsActivity = new ActivityService(Path.Combine(Path.GetTempPath(), "tt-details-activity"), readOnly: true);
                    detailsActivity.Record(ActivityLevel.Change, $"Played {game.Name} · 48m", subject: game.Name,
                        detail: "Played: from 18:02 to 18:50 · launched through Steam.\nProfile: Aggressive applied.\nPut back: the power plan and 6 background apps.");
                }
                var vm = new GameDetailsViewModel(game, metaService, searchService, isPlaying: detailsPlaying, editHost: DiagnosticEditHost(), heroArt: new HeroArtService(), activity: detailsActivity);

                var sampleDetails = new SteamAppDetails
                {
                    AppId = "3751260",
                    Name = "The Blood of Dawnwalker",
                    CoverImagePath = Path.Combine(SteamMetadataService.CoversDirectory, "3751260.jpg"),
                    Developers = "Rebel Wolves",
                    Publishers = "Bandai Namco Entertainment",
                    ReleaseDate = "Coming Soon (2025)",
                    ShortDescription = "Dawnwalker is a dark fantasy narrative-action RPG set in medieval Europe. Unravel ancient curses and wage tactical war against monstrous adversaries across a dynamic, blood-drenched open world.",
                    MetacriticScore = 88,
                    ReviewScorePercent = 91,
                    ReviewSummary = "91% positive (14,280 reviews)",
                    PcRequirementsMin = "• OS: Windows 10/11 64-bit\n• Processor: Intel Core i5-8400 or AMD Ryzen 5 2600X\n• Memory: 16 GB RAM\n• Graphics: NVIDIA GeForce RTX 2060 (6GB) or AMD Radeon RX 5600 XT\n• DirectX: Version 12 (DirectX 12 Ultimate)\n• Storage: 85 GB available space (SSD required)",
                    PcRequirementsRec = "• OS: Windows 11 64-bit\n• Processor: Intel Core i7-12700K or AMD Ryzen 7 7800X3D\n• Memory: 32 GB RAM\n• Graphics: NVIDIA GeForce RTX 4070 (12GB) or AMD Radeon RX 7800 XT\n• DirectX: Version 12\n• Storage: 85 GB NVMe SSD"
                };
                sampleDetails.Genres.Add("Action");
                sampleDetails.Genres.Add("RPG");
                sampleDetails.Genres.Add("Dark Fantasy");
                sampleDetails.Genres.Add("Open World");
                sampleDetails.PlayModes.Add("Full controller support");
                sampleDetails.PlayModes.Add("Single-player");
                sampleDetails.PlayModes.Add("Steam Achievements");
                sampleDetails.PlayModes.Add("Steam Cloud");
                // Steam's player tags and age rating, as the store lookup gives them (the first four tags repeat the genres, so the row skips them).
                sampleDetails.Tags.AddRange(["Open World", "RPG", "Dark Fantasy", "Action", "Story Rich", "Vampire", "Atmospheric", "Medieval", "Singleplayer"]);
                sampleDetails.AgeRatingCode = "m";
                sampleDetails.ContentWarnings.AddRange(["Blood and Gore", "Intense Violence", "Strong Language", "Sexual Themes", "Use of Alcohol"]);
                sampleDetails.NewsItems.Add(new SteamNewsItem
                {
                    Title = "Developer Update #4: World Building & Combat Systems",
                    Date = DateTime.Now.AddDays(-6),
                    Author = "Rebel Wolves Team",
                    Snippet = "Take a deep dive into the combat philosophy behind Dawnwalker, showcasing dynamic swordplay, visceral animations, and dark magic combinations in our latest dev diary."
                });
                sampleDetails.NewsItems.Add(new SteamNewsItem
                {
                    Title = "Teaser Trailer Revealed at Summer Game Fest",
                    Date = DateTime.Now.AddDays(-28),
                    Author = "Bandai Namco",
                    Snippet = "Watch the premiere teaser trailer for The Blood of Dawnwalker and get your first glimpse of the cursed European frontier."
                });
                vm.Details = sampleDetails;
                vm.IsLoading = false;
                // "recommended": the requirements card on its Recommended list.
                if (e.Args.Any(a => a.Equals("recommended", StringComparison.OrdinalIgnoreCase))) vm.IsShowingRecommendedReqs = true;
                // The requirements card's "Yours" lines come from a background read; let it finish so the capture shows them.
                var pcRead = vm.LoadPcSummaryAsync();
                var pcFrame = new System.Windows.Threading.DispatcherFrame();
                pcRead.ContinueWith(_ => pcFrame.Continue = false, TaskScheduler.Default);
                System.Windows.Threading.Dispatcher.PushFrame(pcFrame);

                var dlg = new GameDetailsDialog(vm);
                WaitForHero(dlg);
                // "--screenshot-details <out.png> settings": the Settings tab.
                if (e.Args.Any(a => a.Equals("settings", StringComparison.OrdinalIgnoreCase))) dlg.ShowSettings();
                // "--screenshot-details <out.png> hotkey": the Settings tab at the launch hotkey, outlined (About's list of hotkeys).
                if (e.Args.Any(a => a.Equals("hotkey", StringComparison.OrdinalIgnoreCase))) vm.ShowSettings(field: GameEditViewModel.EditField.LaunchHotkey);
                // "--screenshot-details <out.png> field:<EditField>": the Settings tab at that field, outlined (Smart Search's buttons).
                if (e.Args.FirstOrDefault(a => a.StartsWith("field:", StringComparison.OrdinalIgnoreCase)) is { } fieldArg
                    && Enum.TryParse<GameEditViewModel.EditField>(fieldArg["field:".Length..], ignoreCase: true, out var askField))
                    vm.ShowSettings(field: askField);
                // "--screenshot-details <out.png> scripts-link": the Overview's "Edit Scripts" button, which lands on the Scripts card.
                if (e.Args.Any(a => a.Equals("scripts-link", StringComparison.OrdinalIgnoreCase))) vm.EditSectionCommand.Execute(GameEditViewModel.EditField.ScriptsCard);
                // "--screenshot-details <out.png> notes | notes-empty | notes-edit": the Notes tab with a note in sections and a journal,
                // with neither, or with the note's box open.
                if (e.Args.FirstOrDefault(a => a.StartsWith("notes", StringComparison.OrdinalIgnoreCase)) is { } notesArg)
                {
                    if (!notesArg.Equals("notes-empty", StringComparison.OrdinalIgnoreCase))
                    {
                        game.Notes = "## Mods\n- HD Reworked Project\n- Reshade preset\nhttps://www.nexusmods.com/witcher3/mods/1021\n\n"
                            + "## Saves and config\nSteam Cloud is off for these.\n%USERPROFILE%\\Documents\n\n"
                            + "## Settings that work\n- DLSS Quality (Balanced stutters in the city)\n- Aggressive profile, HAGS on";
                        game.Journal =
                        [
                            new() { Text = "Got to chapter 3. The bridge boss needs fire oil.", CreatedUtc = DateTime.UtcNow.AddDays(-1), PlayedMinutes = 3786, IsPinned = true },
                            new() { Text = "Tried DLSS Balanced: stutters in the city. Back to Quality, smooth now.", CreatedUtc = DateTime.UtcNow.AddDays(-6), PlayedMinutes = 3504 },
                            new() { Text = "Installed the HD Reworked mod, see https://www.nexusmods.com/witcher3/mods/1021", CreatedUtc = DateTime.UtcNow.AddDays(-18), PlayedMinutes = 2940 },
                        ];
                        game.NotesEditedUtc = DateTime.UtcNow.AddHours(-2);
                    }
                    vm.SelectedTab = GameDetailsTab.Notes;
                    if (notesArg.Equals("notes-edit", StringComparison.OrdinalIgnoreCase)) vm.StartEditingNotes();
                }
                // "--screenshot-details <out.png> yourpc | yourpc-fine | yourpc-notrun": the pill pressed, the Your PC card outlined,
                // after sample PC Checks found two things, nothing, or before they ran.
                if (e.Args.FirstOrDefault(a => a.StartsWith("yourpc", StringComparison.OrdinalIgnoreCase)) is { } yourPcArg)
                {
                    var at = DateTime.Today.AddHours(13).AddMinutes(19);
                    var issues = !yourPcArg.Equals("yourpc-fine", StringComparison.OrdinalIgnoreCase);
                    if (!yourPcArg.Equals("yourpc-notrun", StringComparison.OrdinalIgnoreCase))
                        PcChecksState.Publish(
                            new StutterCheckReport([new StutterCheckItem("a", "Game Mode is on", "", StutterVerdict.Fine),
                                .. issues ? new[] { new StutterCheckItem("b", "Chrome is using hardware acceleration", "", StutterVerdict.NeedsLook) } : []], at, TimeSpan.FromSeconds(2), "Stutter Check"),
                            new StutterCheckReport([new StutterCheckItem("c", "Graphics driver is recent", "", StutterVerdict.Fine),
                                .. issues ? new[] { new StutterCheckItem("d", "Monitor runs below its fastest rate", "", StutterVerdict.CanFix) } : []], at, TimeSpan.FromSeconds(3), "Gaming Check"),
                            null, []);
                    dlg.ContentRendered += (_, _) => vm.ShowYourPcCardCommand.Execute(null);
                }
                // "--screenshot-details <out.png> scroll": scrolled to the end of the details, to see the cards below the fold.
                if (e.Args.Any(a => a.Equals("scroll", StringComparison.OrdinalIgnoreCase)))
                {
                    dlg.ContentRendered += (_, _) => { (dlg.FindName("DetailsScroll") as ScrollViewer)?.ScrollToEnd(); (dlg.FindName("NotesScroll") as ScrollViewer)?.ScrollToEnd(); };
                }
                // "--screenshot-details <out.png> media [viewer] [all]": the Media tab, with the game's real trailers and
                // screenshots fetched from Steam; "viewer" opens the first screenshot, "all" presses Show All.
                if (e.Args.Any(a => a.Equals("media", StringComparison.OrdinalIgnoreCase)))
                {
                    var real = metaService.GetAppDetailsAsync(sampleDetails.AppId, forceRefresh: true).GetAwaiter().GetResult();
                    if (real != null)
                    {
                        sampleDetails.Trailers.AddRange(real.Trailers);
                        sampleDetails.Screenshots.AddRange(real.Screenshots);
                    }
                    vm.Details = null;
                    vm.Details = sampleDetails;
                    vm.SelectedTab = GameDetailsTab.Media;
                    if (e.Args.Any(a => a.Equals("all", StringComparison.OrdinalIgnoreCase))) vm.ShowAllScreenshotsCommand.Execute(null);
                    PumpDispatcher(TimeSpan.FromSeconds(15), () => vm.Screenshots.All(t => t.Thumbnail != null) && vm.Trailers.All(t => t.Thumbnail != null));
                    if (e.Args.Any(a => a.Equals("viewer", StringComparison.OrdinalIgnoreCase)) && vm.Screenshots.FirstOrDefault() is { } first)
                    {
                        vm.OpenScreenshotCommand.Execute(first);
                        PumpDispatcher(TimeSpan.FromSeconds(15), () => !vm.IsViewerLoading);
                    }
                    dlg.UpdateLayout();
                    // "trailer": the second trailer playing in the trailer viewer, muted, caught from the screen (WebView2
                    // draws in a window of its own, which a capture of WPF's visuals can't see).
                    if (e.Args.Any(a => a.Equals("trailer", StringComparison.OrdinalIgnoreCase)) && vm.Trailers.Skip(1).FirstOrDefault() is { } trailer)
                    {
                        GameDetailsDialog.MuteTrailers = true;
                        dlg.Show();
                        dlg.Activate();
                        var trailerHost = (Border)dlg.FindName("TrailerHost");
                        // "crash-start": its browser process ends as WebView2 starts, before the viewer can listen for that.
                        bool crashAtStart = e.Args.Any(a => a.Equals("crash-start", StringComparison.OrdinalIgnoreCase));
                        if (crashAtStart)
                        {
                            var watch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(5) };
                            watch.Tick += (_, _) =>
                            {
                                if (trailerHost.Child is not Microsoft.Web.WebView2.Wpf.WebView2 starting) return;
                                watch.Stop();
                                starting.CoreWebView2InitializationCompleted += (_, started) =>
                                {
                                    if (!started.IsSuccess) return;
                                    using (var browser = System.Diagnostics.Process.GetProcessById((int)starting.CoreWebView2.BrowserProcessId)) { browser.Kill(); browser.WaitForExit(5000); }
                                    PumpDispatcher(TimeSpan.FromSeconds(5), () => { try { return starting.CoreWebView2 == null; } catch (InvalidOperationException) { return true; /* it knows it crashed */ } });
                                };
                            };
                            watch.Start();
                        }
                        vm.PlayTrailerCommand.Execute(trailer);
                        PumpDispatcher(TimeSpan.FromSeconds(crashAtStart ? 16 : 12));
                        // "crash": its browser process is ended twice, as a crash ends it, with F pressed at once each time. The first
                        // is started again, the second goes to the browser (only noted here). The result is written beside the png.
                        // "crash-full": ended once, full screen, and then Esc as the keyboard sends it.
                        bool crashFull = e.Args.Any(a => a.Equals("crash-full", StringComparison.OrdinalIgnoreCase));
                        if (crashAtStart || crashFull || e.Args.Any(a => a.Equals("crash", StringComparison.OrdinalIgnoreCase)))
                        {
                            string Focus() => $"focus on {System.Windows.Input.Keyboard.FocusedElement?.GetType().Name ?? "nothing"}, window's keyboard {(GetFocus() is var focus && focus == IntPtr.Zero ? "nowhere" : focus == new System.Windows.Interop.WindowInteropHelper(dlg).Handle ? "here" : "in a child window")}";
                            string result = Path.ChangeExtension(targetPng, ".txt");
                            void Note(string text) => File.AppendAllText(result, text + Environment.NewLine);
                            string Playing()
                            {
                                var at = dlg.RunInTrailerAsync("(() => { const v = document.querySelector('video'); return v ? v.currentTime + (v.paused ? ' paused' : ' playing') : 'no video'; })()");
                                PumpDispatcher(TimeSpan.FromSeconds(5), () => at.IsCompleted);
                                return at.IsCompletedSuccessfully ? at.Result : "no answer";
                            }
                            File.WriteAllText(result, "");
                            vm.OpenInBrowserOverride = tile => Note($"to the browser: {tile.Label}");
                            if (crashFull) dlg.PressTrailerFullScreenKey();
                            for (int crash = 1; crash <= (crashFull ? 1 : 2); crash++)
                            {
                                int pid = dlg.TrailerBrowserProcess;
                                // The video has the keyboard, as after a click on it: the crash takes that window away.
                                trailerHost.Child?.Focus();
                                PumpDispatcher(TimeSpan.FromMilliseconds(400));
                                Note($"before crash {crash}: process {(pid > 0 ? "there" : "MISSING")}, viewer open {vm.IsTrailerViewerOpen}, video {Playing()}, {Focus()}");
                                if (pid <= 0) break;
                                using (var browser = System.Diagnostics.Process.GetProcessById(pid)) { browser.Kill(); browser.WaitForExit(5000); }
                                if (!crashFull) try
                                {
                                    dlg.PressTrailerFullScreenKey();
                                    PumpDispatcher(TimeSpan.FromMilliseconds(150));
                                    dlg.PressTrailerFullScreenKey();
                                    Note("F pressed, no error");
                                }
                                catch (Exception ex) { Note($"F FAILED: {ex.GetType().Name} {ex.Message}"); }
                                PumpDispatcher(TimeSpan.FromSeconds(8));
                                Note($"after crash {crash}: new process {dlg.TrailerBrowserProcess > 0 && dlg.TrailerBrowserProcess != pid}, viewer open {vm.IsTrailerViewerOpen}, {dlg.TrailerFullScreenState}, {Focus()}");
                                if (crash == 1) CaptureScreen(dlg, targetPng);
                                if (!crashFull) continue;
                                System.Windows.Input.InputManager.Current.ProcessInput(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                                    PresentationSource.FromVisual(dlg)!, Environment.TickCount, System.Windows.Input.Key.Escape) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                                PumpDispatcher(TimeSpan.FromSeconds(1));
                                Note($"after Esc: viewer open {vm.IsTrailerViewerOpen}, {dlg.TrailerFullScreenState}, video {Playing()}");
                            }
                            // Closing one that has just crashed logs nothing and leaves nothing.
                            string Left() => $"left behind: {(Directory.Exists(TrailerPage.PageDirectory) ? Directory.GetFiles(TrailerPage.PageDirectory, "viewer-*.html").Length : 0)} viewer pages, "
                                + $"{(Directory.Exists(TrailerPage.WebViewDataFolder) ? new DirectoryInfo(TrailerPage.WebViewDataFolder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / (1024.0 * 1024) : 0):0.0} MB of WebView2 files";
                            Note(Left());
                            dlg.Close();
                            PumpDispatcher(TimeSpan.FromSeconds(4));
                            Note($"closed, {Left()}");
                            ExitApplication();
                            return;
                        }
                        // "fullscreen": then F, as the keyboard or the controller's View sends it, and the state after.
                        if (e.Args.Any(a => a.Equals("fullscreen", StringComparison.OrdinalIgnoreCase)))
                        {
                            LoggingService.Info("SteamMedia", $"Before F: {dlg.TrailerFullScreenState}");
                            dlg.PressTrailerFullScreenKey();
                            PumpDispatcher(TimeSpan.FromSeconds(4));
                            LoggingService.Info("SteamMedia", $"After F: {dlg.TrailerFullScreenState}");
                        }
                        CaptureScreen(dlg, targetPng);
                        if (e.Args.Any(a => a.Equals("fullscreen", StringComparison.OrdinalIgnoreCase)))
                        {
                            dlg.PressTrailerFullScreenKey();
                            PumpDispatcher(TimeSpan.FromSeconds(2));
                            LoggingService.Info("SteamMedia", $"After F again: {dlg.TrailerFullScreenState}");
                        }
                        ExitApplication();
                        return;
                    }
                }
                // "--screenshot-details <out.png> play-focus": keyboard focus on Play's options half, to see its focus ring.
                if (e.Args.Any(a => a.Equals("play-focus", StringComparison.OrdinalIgnoreCase)) && dlg.FindName("PlayOptionsButton") is IInputElement options)
                {
                    System.Windows.Input.Keyboard.Focus(options);
                    dlg.UpdateLayout();
                }
                CaptureVisual(dlg, 960, 760, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-hover", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-hover", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];

                if (_mainViewModel.Games.Count == 0)
                {
                    string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    var sample = new GameEntry
                    {
                        Name = "Cyberpunk 2077",
                        Category = "Action",
                        ExecutablePath = Path.Combine(winDir, "explorer.exe"),
                        CumulativePlaytimeMinutes = 120,
                        LastPlayed = DateTime.Now.AddHours(-1)
                    };
                    sample.IconPath = _iconExtractorService.ExtractAndCacheIcon(sample.Id, sample.ExecutablePath, sample.Name);
                    _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(sample));
                    _mainViewModel.RebuildCategories();
                }

                _mainWindow.Show();
                _mainWindow.UpdateLayout();

                // A visible game card: the Tools page's cards and the Library's other views are named CardBorder too.
                var cardBorder = FindVisualChild<Border>(_mainWindow, b => b.Name == "CardBorder" && b.IsVisible && b.DataContext is GameCardViewModel);
                if (cardBorder != null)
                {
                    cardBorder.BorderBrush = (System.Windows.Media.Brush)_mainWindow.FindResource("BrushAccent");
                }
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-nav-settings", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-nav-settings", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-card-menu", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-card-menu", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];

                var testWin = new Window
                {
                    Title = "Card Context Menu Preview",
                    Width = 320,
                    Height = 360,
                    Background = AppPalette.Brush("BrushBackground"),
                    WindowStartupLocation = WindowStartupLocation.CenterScreen
                };

                var container = new Border
                {
                    Background = AppPalette.Brush("BrushSurface"),
                    BorderBrush = AppPalette.Brush("BrushBorder"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(5),
                    Margin = new Thickness(20),
                    VerticalAlignment = VerticalAlignment.Center
                };

                // Render the real GameItemContextMenu (not a hand-built mock) against the first
                // library card, so the preview tracks every later change to the menu. The
                // items are moved into a StackPanel because a ContextMenu can't be captured
                // without being opened; their visibility triggers bind to the panel's DataContext.
                var sampleCard = _mainViewModel.Games.FirstOrDefault();
                if (sampleCard == null)
                {
                    var sample = new GameEntry { Name = "Cyberpunk 2077", Category = "RPG", ExecutablePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") };
                    sampleCard = _mainViewModel.CreateCardViewModel(sample);
                }

                var realMenu = (ContextMenu)_mainWindow.LibraryPage.FindResource("GameItemContextMenu");
                var panel = new StackPanel { DataContext = sampleCard };
                // As the real ContextMenu does, so every item shares one icon column.
                Grid.SetIsSharedSizeScope(panel, true);
                var menuItems = realMenu.Items.OfType<UIElement>().ToList();
                realMenu.Items.Clear();
                foreach (var item in menuItems)
                {
                    panel.Children.Add(item);
                }

                container.Child = panel;
                testWin.Content = container;
                testWin.Height = 700;

                CaptureVisual(testWin, 320, 700, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-tray-menu", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-tray-menu", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];

                if (_trayIcon == null) InitializeTrayIcon();
                _mainViewModel.Settings.ShowRecentInTray = true;
                _mainViewModel.Settings.GroupTrayMenuByCategory = false;
                if (_mainViewModel.Games.Count > 0)
                {
                    _mainViewModel.Games[0].Game.LastPlayed = DateTime.Now.AddHours(-2);
                }
                UpdateTrayContextMenu();

                var trayMenu = _trayIcon?.ContextMenu;
                if (trayMenu == null) throw new Exception("ContextMenu was null!");

                var testWin = new Window
                {
                    Title = "Tray Menu Preview",
                    Width = 380,
                    Height = 640,
                    Background = AppPalette.Brush("BrushBackground"),
                    WindowStartupLocation = WindowStartupLocation.CenterScreen
                };

                var container = new Border
                {
                    Background = (Brush)FindResource("BrushBackground"),
                    Padding = new Thickness(25),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                var menuBorder = new Border
                {
                    Background = AppPalette.Brush("BrushSurface"),
                    BorderBrush = AppPalette.Brush("BrushBorder"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(6),
                    MinWidth = 275
                };
                menuBorder.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 24,
                    ShadowDepth = 6,
                    Opacity = 0.7,
                    Color = Colors.Black
                };

                var panel = new StackPanel();
                var items = trayMenu.Items.OfType<UIElement>().ToList();
                trayMenu.Items.Clear();
                foreach (var item in items)
                {
                    panel.Children.Add(item);
                }

                menuBorder.Child = panel;
                container.Child = menuBorder;
                testWin.Content = container;

                CaptureVisual(testWin, 420, 640, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-tray-menu-grouped", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-tray-menu-grouped", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];

                if (_trayIcon == null) InitializeTrayIcon();
                _mainViewModel.Settings.ShowRecentInTray = true;
                _mainViewModel.Settings.GroupTrayMenuByCategory = true;
                if (_mainViewModel.Games.Count > 0)
                {
                    _mainViewModel.Games[0].Game.LastPlayed = DateTime.Now.AddHours(-2);
                }
                UpdateTrayContextMenu();

                var trayMenu = _trayIcon?.ContextMenu;
                if (trayMenu == null) throw new Exception("ContextMenu was null!");

                var testWin = new Window
                {
                    Title = "Tray Menu Grouped Preview",
                    Width = 420,
                    Height = 640,
                    Background = AppPalette.Brush("BrushBackground"),
                    WindowStartupLocation = WindowStartupLocation.CenterScreen
                };

                var container = new Border
                {
                    Background = (Brush)FindResource("BrushBackground"),
                    Padding = new Thickness(25),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                var menuBorder = new Border
                {
                    Background = AppPalette.Brush("BrushSurface"),
                    BorderBrush = AppPalette.Brush("BrushBorder"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(6),
                    MinWidth = 275
                };
                menuBorder.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 24,
                    ShadowDepth = 6,
                    Opacity = 0.7,
                    Color = Colors.Black
                };

                var panel = new StackPanel();
                var items = trayMenu.Items.OfType<UIElement>().ToList();
                trayMenu.Items.Clear();
                foreach (var item in items)
                {
                    panel.Children.Add(item);
                }

                menuBorder.Child = panel;
                container.Child = menuBorder;
                testWin.Content = container;

                CaptureVisual(testWin, 420, 640, targetPng);
                ExitApplication();
                return;
            }

            // Copy Settings' box with sample games: a similar name picked, one played recently, one other.
            if (e.Args[i].Equals("--screenshot-copy-settings", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                // "all" after the path: the box with Show only what's different unticked.
                bool all = i + 2 < e.Args.Length && e.Args[i + 2].Equals("all", StringComparison.OrdinalIgnoreCase);
                GameEntry Sample(string name, Action<GameEntry> set)
                {
                    var g = new GameEntry { Name = name, SteamAppId = "1", IsSteamGame = true };
                    set(g);
                    return g;
                }
                var target = new GameEntry { Name = "Forza Horizon 5", SteamAppId = "1", IsSteamGame = true, PerformanceProfile = PerformanceProfileMode.Aggressive, AudioOutputDeviceId = "TV" };
                var games = new List<GameEntry>
                {
                    target,
                    Sample("Forza Horizon 4", g =>
                    {
                        g.PerformanceProfile = PerformanceProfileMode.Aggressive; g.CpuAffinity = CpuAffinityMode.PerformanceCoresOnly;
                        g.Hdr = HdrMode.On; g.AutoHdr = HdrMode.Off; g.DisplayWidth = 2560; g.DisplayHeight = 1440; g.DisplayRefreshHz = 144;
                        g.DimOtherScreens = true; g.KeepMouseOnGameScreen = true; g.RunAsAdmin = true; g.CloseLauncherOnExit = true;
                        g.PreLaunchScriptPath = @"C:\Scripts\racing-wheel.ps1"; g.LastPlayed = DateTime.Now.AddDays(-3);
                    }),
                    Sample("Cyberpunk 2077", g => { g.PerformanceProfile = PerformanceProfileMode.Optimized; g.Hdr = HdrMode.On; g.LastPlayed = DateTime.Now.AddDays(-1); }),
                    Sample("Alan Wake 2", g => { g.PerformanceProfile = PerformanceProfileMode.Optimized; g.RunAsAdmin = true; }),
                };
                // "many" after the path: the box for three selected games, one of them with no launcher.
                var vm = e.Args.Contains("many")
                    ? CopySettingsViewModel.ForMany([target, games[3], new GameEntry { Name = "Celeste" }], games, CopyNames.FromThisPc(), DateTime.UtcNow)
                    : new CopySettingsViewModel(target, games, CopyNames.FromThisPc(), DateTime.UtcNow, showOnlyDifferent: !all);
                var box = new CopySettingsDialog(vm);
                CaptureVisual(box, 800, 580, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-picker", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-picker", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                var sampleCandidates = new List<GameCandidate>
                {
                    new GameCandidate("DOOM Eternal", @"C:\Games\DOOM Eternal\DOOMEternalx64tk.exe", @"C:\Games\DOOM Eternal", 88400000, 140, @"DOOMEternalx64tk.exe"),
                    new GameCandidate("DOOM Benchmark", @"C:\Games\DOOM Eternal\tools\DOOM_Benchmark.exe", @"C:\Games\DOOM Eternal\tools", 12400000, 20, @"tools\DOOM_Benchmark.exe"),
                    new GameCandidate("DOOM Config Tool", @"C:\Games\DOOM Eternal\tools\DOOMConfig.exe", @"C:\Games\DOOM Eternal\tools", 4500000, 10, @"tools\DOOMConfig.exe")
                };
                var picker = new GameCandidatePickerDialog(@"C:\Games\DOOM Eternal", sampleCandidates);
                CaptureVisual(picker, 540, 460, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-batch", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-batch", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string sysDir = Environment.SystemDirectory;
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                var sampleCandidates = new List<GameCandidate>
                {
                    new GameCandidate("Baldur's Gate 3", Path.Combine(winDir, "explorer.exe"), @"D:\SteamLibrary\steamapps\common\Baldurs Gate 3\bin", 125000000, 160, @"bin\bg3.exe"),
                    new GameCandidate("Cyberpunk 2077", Path.Combine(sysDir, "cmd.exe"), @"D:\SteamLibrary\steamapps\common\Cyberpunk 2077\bin\x64", 78000000, 150, @"bin\x64\Cyberpunk2077.exe"),
                    new GameCandidate("Elden Ring", Path.Combine(sysDir, "notepad.exe"), @"D:\SteamLibrary\steamapps\common\ELDEN RING\Game", 65000000, 135, @"Game\eldenring.exe"),
                    new GameCandidate("Hades II", Path.Combine(sysDir, "taskmgr.exe"), @"D:\SteamLibrary\steamapps\common\Hades II\Ship", 35000000, 140, @"Ship\Hades2.exe"),
                    new GameCandidate("Silksong", Path.Combine(sysDir, "calc.exe"), @"D:\SteamLibrary\steamapps\common\Hollow Knight Silksong", 42000000, 140, @"Silksong.exe")
                };
                var existingPaths = new List<string>
                {
                    Path.Combine(sysDir, "cmd.exe")
                };
                var dlg = new FolderBatchImportDialog(@"D:\SteamLibrary\steamapps\common", sampleCandidates, c => existingPaths.Contains(c.ExePath, StringComparer.OrdinalIgnoreCase), isAlreadyScanLocation: false, onIgnoreCandidate: _ => { });
                CaptureVisual(dlg, 680, 560, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-batch-count", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-batch-count", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string sysDir = Environment.SystemDirectory;
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                var sampleCandidates = new List<GameCandidate>
                {
                    new GameCandidate("Alan Wake 2", Path.Combine(winDir, "explorer.exe"), @"C:\Games\Alan Wake 2", 85000000, 150, "AlanWake2.exe"),
                    new GameCandidate("Dragon Ball Z: Kakarot", Path.Combine(sysDir, "cmd.exe"), @"C:\Games\DBZ Kakarot", 42000000, 140, "DBZ.exe"),
                    new GameCandidate("The Blood of Dawnwalker", Path.Combine(sysDir, "notepad.exe"), @"C:\Games\Dawnwalker", 78000000, 160, "Dawnwalker.exe")
                };
                var dlg = new FolderBatchImportDialog(@"C:\Games", sampleCandidates, _ => false, isAlreadyScanLocation: false, onIgnoreCandidate: _ => { });
                if (dlg.DataContext is FolderBatchImportViewModel vm && vm.Games.Count >= 3)
                {
                    // Unselect the first game (Alan Wake 2)
                    vm.Games[0].IsSelected = false;
                }
                CaptureVisual(dlg, 680, 560, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-batch-snapped", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-batch-snapped", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string sysDir = Environment.SystemDirectory;
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

                using var mainBmp = CaptureVisualBitmap(_mainWindow, 960, 700);

                var sampleCandidates = new List<GameCandidate>
                {
                    new GameCandidate("Alan Wake 2", Path.Combine(winDir, "explorer.exe"), @"C:\Games\Alan Wake 2", 85000000, 150, "AlanWake2.exe"),
                    new GameCandidate("Dragon Ball Z: Kakarot", Path.Combine(sysDir, "cmd.exe"), @"C:\Games\DBZ Kakarot", 42000000, 140, "DBZ.exe"),
                    new GameCandidate("The Blood of Dawnwalker", Path.Combine(sysDir, "notepad.exe"), @"C:\Games\Dawnwalker", 78000000, 160, "Dawnwalker.exe")
                };
                var dlg = new FolderBatchImportDialog(@"C:\Games", sampleCandidates, _ => false, isAlreadyScanLocation: false, onIgnoreCandidate: _ => { });
                if (dlg.DataContext is FolderBatchImportViewModel vm && vm.Games.Count >= 3)
                {
                    vm.Games[0].IsSelected = false;
                }
                using var dlgBmp = CaptureVisualBitmap(dlg, 680, 540);

                using var composite = new System.Drawing.Bitmap(mainBmp.Width, mainBmp.Height);
                using (var g = System.Drawing.Graphics.FromImage(composite))
                {
                    g.DrawImage(mainBmp, 0, 0);
                    int dx = (mainBmp.Width - dlgBmp.Width) / 2;
                    int dy = (mainBmp.Height - dlgBmp.Height) / 2;
                    using var shadowBrush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(160, 0, 0, 0));
                    g.FillRectangle(shadowBrush, dx - 14, dy - 10, dlgBmp.Width + 28, dlgBmp.Height + 24);
                    g.DrawImage(dlgBmp, dx, dy);
                }

                string? pDir = Path.GetDirectoryName(targetPng);
                if (!string.IsNullOrEmpty(pDir) && !Directory.Exists(pDir)) Directory.CreateDirectory(pDir);
                composite.Save(targetPng, System.Drawing.Imaging.ImageFormat.Png);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-edit-poster", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-edit-poster", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                string sysDir = Environment.SystemDirectory;
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

                var sampleGame = _mainViewModel.Games.FirstOrDefault(g => g.Name.Contains("Dawnwalker", StringComparison.OrdinalIgnoreCase))?.Game
                    ?? new GameEntry
                    {
                        Name = "The Blood of Dawnwalker",
                        Category = "Action RPG",
                        SteamAppId = "3751260",
                        CoverImagePath = Path.Combine(SteamMetadataService.CoversDirectory, "3751260.jpg"),
                        ExecutablePath = @"C:\Games\Dawnwalker\Binaries\Win64\Dawnwalker.exe",
                        WorkingDirectory = @"C:\Games\Dawnwalker"
                    };

                if (string.IsNullOrEmpty(sampleGame.IconPath) || !File.Exists(sampleGame.IconPath))
                {
                    string fallbackExe = Path.Combine(winDir, "explorer.exe");
                    sampleGame.IconPath = _iconExtractorService.ExtractAndCacheIcon(sampleGame.Id, fallbackExe, sampleGame.Name);
                }

                var dlg = NewEditGameWindow(sampleGame);
                CaptureVisual(dlg, 960, 760, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-tray", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-tray", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];

                var testWin = new Window
                {
                    Title = "Tray Context Menu Preview",
                    Width = 280,
                    Height = 250,
                    Background = AppPalette.Brush("BrushBackground"),
                    WindowStartupLocation = WindowStartupLocation.CenterScreen
                };

                var container = new Border
                {
                    Background = AppPalette.Brush("BrushSurface"),
                    BorderBrush = AppPalette.Brush("BrushBorder"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(5),
                    Margin = new Thickness(20),
                    VerticalAlignment = VerticalAlignment.Center
                };

                var panel = new StackPanel();

                var catItem = new MenuItem 
                { 
                    Header = "New Games (1)",
                    FontWeight = FontWeights.Normal
                };
                var subGame = new MenuItem { Header = "The Blood of Dawnwalker" };
                catItem.Items.Add(subGame);

                var sep = new Separator();
                var exitItem = new MenuItem { Header = "Exit TrayTrigger" };

                panel.Children.Add(catItem);
                panel.Children.Add(sep);
                panel.Children.Add(exitItem);

                container.Child = panel;
                testWin.Content = container;

                CaptureVisual(testWin, 280, 220, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-tray-recent", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-tray-recent", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];

                var testWin = new Window
                {
                    Title = "Tray Context Menu Preview - Persistent Recent Category",
                    Width = 460,
                    Height = 260,
                    Background = AppPalette.Brush("BrushBackground"),
                    WindowStartupLocation = WindowStartupLocation.CenterScreen
                };

                var rootGrid = new Grid
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                // 1. Root Tray Context Menu (Categorized)
                var container1 = new Border
                {
                    Background = AppPalette.Brush("BrushSurface"),
                    BorderBrush = AppPalette.Brush("BrushBorder"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(5),
                    Margin = new Thickness(0, 0, 10, 0),
                    Width = 190
                };

                var panel1 = new StackPanel();

                var recentCatItem = new MenuItem 
                { 
                    Header = "Recent (2)",
                    IsSubmenuOpen = true
                };
                var sep1 = new Separator();
                var catAction = new MenuItem { Header = "Action (3)" };
                var catRpg = new MenuItem { Header = "RPG (2)" };
                var sep2 = new Separator();
                var exitItem = new MenuItem { Header = "Exit TrayTrigger" };

                panel1.Children.Add(recentCatItem);
                panel1.Children.Add(sep1);
                panel1.Children.Add(catAction);
                panel1.Children.Add(catRpg);
                panel1.Children.Add(sep2);
                panel1.Children.Add(exitItem);

                container1.Child = panel1;
                Grid.SetColumn(container1, 0);
                rootGrid.Children.Add(container1);

                // 2. Open Submenu Preview for Recent
                var containerSub = new Border
                {
                    Background = AppPalette.Brush("BrushSurface"),
                    BorderBrush = AppPalette.Brush("BrushBorder"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(5),
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 4, 0, 0),
                    Width = 180
                };

                var panelSub = new StackPanel();
                var sub1 = new MenuItem { Header = "Cyberpunk 2077" };
                var sub2 = new MenuItem { Header = "Hades II" };
                panelSub.Children.Add(sub1);
                panelSub.Children.Add(sub2);

                containerSub.Child = panelSub;
                Grid.SetColumn(containerSub, 1);
                rootGrid.Children.Add(containerSub);

                testWin.Content = rootGrid;

                CaptureVisual(testWin, 460, 260, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-tray-flat", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-tray-flat", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];

                var testWin = new Window
                {
                    Title = "Tray Context Menu Preview - Flat Mode with Persistent Recent",
                    Width = 460,
                    Height = 290,
                    Background = AppPalette.Brush("BrushBackground"),
                    WindowStartupLocation = WindowStartupLocation.CenterScreen
                };

                var rootGrid = new Grid
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                // 1. Root Tray Context Menu (Flat Mode)
                var container1 = new Border
                {
                    Background = AppPalette.Brush("BrushSurface"),
                    BorderBrush = AppPalette.Brush("BrushBorder"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(5),
                    Margin = new Thickness(0, 0, 10, 0),
                    Width = 190
                };

                var panel1 = new StackPanel();

                var recentCatItem = new MenuItem { Header = "Recent (2)" };
                var sep1 = new Separator();
                var g1 = new MenuItem { Header = "Cyberpunk 2077" };
                var g2 = new MenuItem { Header = "DOOM Eternal" };
                var g3 = new MenuItem { Header = "Hades II" };
                var sep2 = new Separator();
                var exitItem = new MenuItem { Header = "Exit TrayTrigger" };

                panel1.Children.Add(recentCatItem);
                panel1.Children.Add(sep1);
                panel1.Children.Add(g1);
                panel1.Children.Add(g2);
                panel1.Children.Add(g3);
                panel1.Children.Add(sep2);
                panel1.Children.Add(exitItem);

                container1.Child = panel1;
                Grid.SetColumn(container1, 0);
                rootGrid.Children.Add(container1);

                // 2. Open Submenu Preview for Recent
                var containerSub = new Border
                {
                    Background = AppPalette.Brush("BrushSurface"),
                    BorderBrush = AppPalette.Brush("BrushBorder"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(5),
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 4, 0, 0),
                    Width = 180
                };

                var panelSub = new StackPanel();
                var sub1 = new MenuItem { Header = "Cyberpunk 2077" };
                var sub2 = new MenuItem { Header = "Hades II" };
                panelSub.Children.Add(sub1);
                panelSub.Children.Add(sub2);

                containerSub.Child = panelSub;
                Grid.SetColumn(containerSub, 1);
                rootGrid.Children.Add(containerSub);

                testWin.Content = rootGrid;

                CaptureVisual(testWin, 460, 290, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-settings-tray", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-settings-tray", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.Settings;
                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                var sv = FindVisualChild<ScrollViewer>(_mainWindow, s => s.ScrollableHeight > 0);
                sv?.ScrollToVerticalOffset(180);
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }


            if ((e.Args[i].Equals("--screenshot-populated", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-populated", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];

                // Add sample games
                var validGame = new GameEntry
                {
                    Name = "Cyberpunk 2077",
                    Category = "RPG",
                    ExecutablePath = @"C:\Windows\explorer.exe", // valid file on system
                    CumulativePlaytimeMinutes = 145,
                    LastPlayed = DateTime.Now.AddHours(-3)
                };
                validGame.IconPath = _iconExtractorService.ExtractAndCacheIcon(validGame.Id, validGame.ExecutablePath, validGame.Name);
                var cpCover = Path.Combine(_storageService.BaseDirectory, "Covers", "1091500.jpg");
                if (File.Exists(cpCover))
                {
                    validGame.CoverImagePath = cpCover;
                }

                var missingGame = new GameEntry
                {
                    Name = "Elden Ring",
                    Category = "Action",
                    ExecutablePath = @"D:\Games\Elden Ring\eldenring.exe", // missing path
                    CumulativePlaytimeMinutes = 320,
                    LastPlayed = DateTime.Now.AddDays(-2)
                };
                missingGame.IconPath = _iconExtractorService.ExtractAndCacheIcon(missingGame.Id, missingGame.ExecutablePath, missingGame.Name);

                var dawnwalkerGame = new GameEntry
                {
                    Name = "The Blood of Dawnwalker",
                    Category = "Action RPG",
                    ExecutablePath = @"C:\Games\The Blood of Dawnwalker\Dawnwalker.exe",
                    IsSteamGame = false,
                    SteamAppId = "3751260",
                    CumulativePlaytimeMinutes = 95,
                    LastPlayed = DateTime.Now.AddHours(-1)
                };
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                dawnwalkerGame.IconPath = _iconExtractorService.ExtractAndCacheIcon(dawnwalkerGame.Id, Path.Combine(winDir, "explorer.exe"), dawnwalkerGame.Name);

                var existingCover = Path.Combine(SteamMetadataService.CoversDirectory, "3751260.jpg");
                if (File.Exists(existingCover))
                {
                    dawnwalkerGame.CoverImagePath = existingCover;
                }

                _mainViewModel.Games.Clear();
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(validGame));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(missingGame));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(dawnwalkerGame));

                _mainViewModel.RebuildCategories();

                // Show undo toast
                _mainViewModel.UndoToastMessage = "Removed \"The Witcher 3\"";
                _mainViewModel.IsUndoToastVisible = true;

                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 700, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-library-all", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-library-all", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.Library;

                var g1 = new GameEntry
                {
                    Name = "Cyberpunk 2077",
                    Category = "RPG",
                    ExecutablePath = @"C:\Windows\explorer.exe",
                    CumulativePlaytimeMinutes = 145,
                    LastPlayed = DateTime.Now.AddHours(-3)
                };
                g1.IconPath = _iconExtractorService.ExtractAndCacheIcon(g1.Id, g1.ExecutablePath, g1.Name);
                var cpCover = Path.Combine(_storageService.BaseDirectory, "Covers", "1091500.jpg");
                if (File.Exists(cpCover)) g1.CoverImagePath = cpCover;

                var g2 = new GameEntry
                {
                    Name = "Elden Ring",
                    Category = "Action",
                    ExecutablePath = @"D:\Games\Elden Ring\eldenring.exe",
                    CumulativePlaytimeMinutes = 320,
                    LastPlayed = DateTime.Now.AddDays(-2)
                };
                g2.IconPath = _iconExtractorService.ExtractAndCacheIcon(g2.Id, g2.ExecutablePath, g2.Name);

                var g3 = new GameEntry
                {
                    Name = "The Blood of Dawnwalker",
                    Category = "Action RPG",
                    ExecutablePath = @"C:\Games\Dawnwalker\Dawnwalker.exe",
                    CumulativePlaytimeMinutes = 95,
                    LastPlayed = DateTime.Now.AddHours(-1)
                };
                g3.IconPath = _iconExtractorService.ExtractAndCacheIcon(g3.Id, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), g3.Name);
                var dwCover = Path.Combine(SteamMetadataService.CoversDirectory, "3751260.jpg");
                if (File.Exists(dwCover)) g3.CoverImagePath = dwCover;

                var g4 = new GameEntry
                {
                    Name = "Portal 2",
                    Category = "Steam",
                    IsSteamGame = true,
                    CumulativePlaytimeMinutes = 240,
                    LastPlayed = DateTime.Now.AddDays(-5)
                };
                g4.IconPath = _iconExtractorService.ExtractAndCacheIcon(g4.Id, "", g4.Name);

                _mainViewModel.Games.Clear();
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g1));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g2));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g3));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g4));
                _mainViewModel.RebuildCategories();
                _mainViewModel.SelectedCategory = "All";

                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }

            if ((e.Args[i].Equals("--screenshot-library-category", StringComparison.OrdinalIgnoreCase) ||
                 e.Args[i].Equals("-screenshot-library-category", StringComparison.OrdinalIgnoreCase)) &&
                i + 1 < e.Args.Length)
            {
                string targetPng = e.Args[i + 1];
                _mainViewModel.CurrentSection = NavSection.Library;

                var g1 = new GameEntry
                {
                    Name = "Cyberpunk 2077",
                    Category = "RPG",
                    ExecutablePath = @"C:\Windows\explorer.exe",
                    CumulativePlaytimeMinutes = 145,
                    LastPlayed = DateTime.Now.AddHours(-3)
                };
                g1.IconPath = _iconExtractorService.ExtractAndCacheIcon(g1.Id, g1.ExecutablePath, g1.Name);
                var cpCover = Path.Combine(_storageService.BaseDirectory, "Covers", "1091500.jpg");
                if (File.Exists(cpCover)) g1.CoverImagePath = cpCover;

                var g2 = new GameEntry
                {
                    Name = "Elden Ring",
                    Category = "Action",
                    ExecutablePath = @"D:\Games\Elden Ring\eldenring.exe",
                    CumulativePlaytimeMinutes = 320,
                    LastPlayed = DateTime.Now.AddDays(-2)
                };
                g2.IconPath = _iconExtractorService.ExtractAndCacheIcon(g2.Id, g2.ExecutablePath, g2.Name);

                var g3 = new GameEntry
                {
                    Name = "The Blood of Dawnwalker",
                    Category = "Action RPG",
                    ExecutablePath = @"C:\Games\Dawnwalker\Dawnwalker.exe",
                    CumulativePlaytimeMinutes = 95,
                    LastPlayed = DateTime.Now.AddHours(-1)
                };
                g3.IconPath = _iconExtractorService.ExtractAndCacheIcon(g3.Id, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), g3.Name);
                var dwCover = Path.Combine(SteamMetadataService.CoversDirectory, "3751260.jpg");
                if (File.Exists(dwCover)) g3.CoverImagePath = dwCover;

                var g4 = new GameEntry
                {
                    Name = "Portal 2",
                    Category = "Steam",
                    IsSteamGame = true,
                    CumulativePlaytimeMinutes = 240,
                    LastPlayed = DateTime.Now.AddDays(-5)
                };
                g4.IconPath = _iconExtractorService.ExtractAndCacheIcon(g4.Id, "", g4.Name);

                _mainViewModel.Games.Clear();
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g1));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g2));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g3));
                _mainViewModel.Games.Add(_mainViewModel.CreateCardViewModel(g4));
                _mainViewModel.RebuildCategories();
                _mainViewModel.SelectCategoryTab("RPG");

                _mainWindow.Show();
                _mainWindow.UpdateLayout();
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
                return;
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("psapi.dll")]
    private static extern bool GetProcessMemoryInfo(IntPtr process, [System.Runtime.InteropServices.Out] long[] counters, int size);

    /// <summary>The memory in RAM that is TrayTrigger's alone, not files or code Windows shares: PROCESS_MEMORY_COUNTERS_EX2's PrivateWorkingSetSize.</summary>
    private static long OwnMemoryInRam()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        // Two 32-bit numbers, then eleven of pointer size: the first of them together are one entry here.
        var counters = new long[12];
        counters[0] = counters.Length * 8;
        return GetProcessMemoryInfo(self.Handle, counters, counters.Length * 8) ? counters[10] : 0;
    }

    /// <summary>What Game Details needs to edit a game on its Settings tab, as the library gives it: scripts on, the System page's tweaks, nothing persisted.</summary>
    private GameEditHost DiagnosticEditHost() => new(
        g => new GameEditViewModel(g, _mainViewModel.Categories, _iconExtractorService, scriptsEnabled: true, profileTweaks: _mainViewModel.SystemVM.EnabledTweaksFor),
        _ => { }, () => true, () => false);

    /// <summary>Game Details on its Settings tab, as Edit Properties opens it, showing one of the editor's tabs (Identity & Library by default).</summary>
    private GameDetailsDialog NewEditGameWindow(GameEntry game, GameEditSection section = GameEditSection.Identity, bool withHero = false)
    {
        var details = new GameDetailsViewModel(game, new SteamMetadataService(), new SteamSearchService(), editHost: DiagnosticEditHost(),
            heroArt: withHero ? new HeroArtService() : null) { IsLoading = false };
        var dialog = new GameDetailsDialog(details);
        dialog.ShowSettings(section);
        if (withHero) WaitForHero(dialog);
        return dialog;
    }

    /// <summary>Lets the banner finish arriving (the page asks for it as it opens), up to a limit, so a capture shows it.</summary>
    private void WaitForHero(GameDetailsDialog dialog, int seconds = 20)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (!dialog.HasHeroImage && DateTime.UtcNow < until) PumpDispatcher(TimeSpan.FromMilliseconds(250));
    }

    private static T? FindVisualChild<T>(DependencyObject parent, Func<T, bool> predicate) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typed && predicate(typed))
                return typed;

            var descendant = FindVisualChild(child, predicate);
            if (descendant != null)
                return descendant;
        }
        return null;
    }

    /// <summary>
    /// Opens one of MainWindow's context menus against a data context and returns every header it
    /// rendered, submenu items included. Submenu items are only built once their parent has been
    /// expanded, so each parent is opened explicitly rather than just walked.
    ///
    /// Collapsed items (the Steam block on a non-Steam game, "Close Launcher" on a local exe) are
    /// left out, so the result is what a user would actually see.
    /// </summary>
    private List<string> OpenMenuAndReadHeaders(string resourceKey, object dataContext)
    {
        var menu = (ContextMenu)_mainWindow!.LibraryPage.FindResource(resourceKey);
        menu.PlacementTarget = _mainWindow;
        menu.DataContext = dataContext;
        menu.IsOpen = true;

        var headers = new List<string>();
        CollectMenuHeaders(menu.Items, headers, depth: 0);

        menu.IsOpen = false;
        // The single-game menu binds its DataContext to PlacementTarget.DataContext; clearing the
        // local value here puts that binding back for the real cards.
        menu.ClearValue(FrameworkElement.DataContextProperty);
        return headers;
    }

    private static void CollectMenuHeaders(System.Collections.IEnumerable items, List<string> headers, int depth)
    {
        foreach (object item in items)
        {
            if (item is not MenuItem mi) continue;
            if (mi.Visibility != Visibility.Visible) continue;

            headers.Add(mi.Header?.ToString() ?? "");
            if (mi.Items.Count == 0 || depth >= 2) continue;

            // A submenu's items are realised on expansion; without this they read as empty.
            mi.IsSubmenuOpen = true;
            mi.UpdateLayout();
            CollectMenuHeaders(mi.Items, headers, depth + 1);
            mi.IsSubmenuOpen = false;
        }
    }

    /// <summary>Every descendant of <paramref name="parent"/> of type T, depth-first.</summary>
    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T typed) yield return typed;
            foreach (var descendant in FindVisualChildren<T>(child)) yield return descendant;
        }
    }

    /// <summary>
    /// Renders the window's content to a PNG as it stands. Unlike CaptureVisualBitmap it doesn't
    /// resize, activate or focus the window, so keyboard focus and hover state survive the capture.
    /// </summary>
    private static void SaveWindowContentPng(Window window, string targetPng)
    {
        var content = (FrameworkElement)window.Content;
        var dpi = VisualTreeHelper.GetDpi(content);
        var rtb = new RenderTargetBitmap((int)(content.ActualWidth * dpi.DpiScaleX), (int)(content.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        rtb.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var file = File.Create(targetPng);
        encoder.Save(file);
    }

    /// <summary>Copies the window's on-screen pixels (including any open popup over it) to a PNG.</summary>
    private void CaptureScreen(Window window, string targetPng)
    {
        try
        {
            var transform = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
            var origin = window.PointToScreen(new Point(0, 0));
            int width = (int)Math.Round(window.ActualWidth * transform.M11);
            int height = (int)Math.Round(window.ActualHeight * transform.M22);
            using var bmp = new System.Drawing.Bitmap(width, height);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.CopyFromScreen((int)origin.X, (int)origin.Y, 0, 0, new System.Drawing.Size(width, height));
            }
            string? parentDir = Path.GetDirectoryName(targetPng);
            if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir)) Directory.CreateDirectory(parentDir);
            bmp.Save(targetPng, System.Drawing.Imaging.ImageFormat.Png);
            _logger($"[CaptureScreen] Success: {targetPng}");
        }
        catch (Exception ex)
        {
            _logger($"[CaptureScreen] Error: {ex}");
        }
    }

    /// <summary>A made-up laptop with two graphics cards and every warning Hardware Specs has.</summary>
    private static Models.SystemHardwareReport SampleLaptop() => new()
    {
        Cpu = new() { ModelName = "AMD Ryzen 7 7840HS", PhysicalCores = 8, LogicalProcessors = 16, BaseSpeedGhz = 3.8 },
        Gpus =
        [
            new() { ModelName = "NVIDIA GeForce RTX 4060 Laptop GPU", Vendor = Models.GpuVendor.Nvidia, VramGigabytes = 8, DriverVersion = "610.10", PcieCurrentWidth = 4, PcieMaxWidth = 8, PcieCurrentGeneration = 4, PcieMaxGeneration = 4, LargestBarBytes = 256L << 20 },
            new() { ModelName = "AMD Radeon 780M Graphics", Vendor = Models.GpuVendor.Amd, IsDedicated = false, VramGigabytes = 0.5, DriverVersion = "26.9.1" },
        ],
        Ram = new() { TotalGigabytes = 15.2, InstalledGigabytes = 16, UsagePercent = 71, UsedGigabytes = 10.8, MemoryType = "DDR5", SpeedMhz = 4800, RatedSpeedMhz = 5600, InstalledModules = 1, MemorySlots = 2, ModulesAreSocketed = true, ModuleGigabytes = [16], PartNumbers = ["Samsung M425R2GA3BB0-CWMOD"] },
        Displays = [new() { DeviceName = "Primary display", Width = 1920, Height = 1080, RefreshRateHz = 60, MaxRefreshRateHz = 144 }, new() { DeviceName = "Display 2", MonitorName = "LG ULTRAGEAR", IsPrimary = false, Width = 2560, Height = 1440, RefreshRateHz = 144, MaxRefreshRateHz = 144, HdrSupported = true }],
        Drives = [new() { DriveLetter = "C:", VolumeLabel = "Windows", MediaTypeDisplay = "NVMe SSD", ModelName = "SAMSUNG MZVL2512HCJQ-00BL2", TotalGigabytes = 476.9, FreeGigabytes = 11.2, GameCount = 9, IsFailing = true }],
        Os = new() { WindowsEdition = "Windows 11 Home", DisplayVersion = "25H2", PcModel = "Lenovo Legion 5 15ARH05", MotherboardManufacturer = "LENOVO", MotherboardModel = "LNVNB161216", BiosVersion = "FSCN24WW", BiosDate = new DateTime(2024, 3, 4), SecureBootOn = false, Tpm2Present = true, DirectXLabel = "DirectX 12 Ultimate", LastBootTime = DateTime.Now.AddHours(-3) },
        Power = new() { HasBattery = true, BatteryPercent = 82 },
        Network = new() { AdapterName = "MediaTek Wi-Fi 6 MT7921", ConnectionType = "Wi-Fi", LinkBitsPerSecond = 866_000_000, PingMs = 24 },
    };

    /// <summary>
    /// Shows System on <paramref name="tab"/>, waits for hardware detection (up to 15 s) and a settle
    /// beat, runs <paramref name="beforeCapture"/> if given (and lets what it queued finish), then
    /// captures <paramref name="targetPng"/> and exits. Shared by --screenshot-system-ready, -specs
    /// and -search.
    /// </summary>
    private void CaptureSystemOnceSpecsLoad(string targetPng, Action? beforeCapture = null, SystemSubSection tab = SystemSubSection.HardwareSpecs)
    {
        _mainViewModel.CurrentSection = NavSection.System;
        _mainViewModel.SystemVM.CurrentSubSection = tab;
        _mainWindow.Show();
        _mainWindow.UpdateLayout();
        var started = DateTime.Now;
        var poll = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        poll.Tick += (s, args) =>
        {
            if (!_mainViewModel.SystemVM.IsSpecsLoaded && DateTime.Now - started < TimeSpan.FromSeconds(15)) return;
            poll.Stop();
            // One more beat so the bound cards have laid out with the detected values.
            var settle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            settle.Tick += (s2, args2) =>
            {
                settle.Stop();
                _mainWindow.UpdateLayout();
                if (beforeCapture != null)
                {
                    beforeCapture();
                    _mainWindow.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    _mainWindow.UpdateLayout();
                }
                CaptureVisual(_mainWindow, 960, 750, targetPng);
                ExitApplication();
            };
            settle.Start();
        };
        poll.Start();
    }

    /// <summary>The process that started <paramref name="pid"/>, or null (for the --test-cursor capture).</summary>
    private static int? ParentOf(int pid)
    {
        using var searcher = new System.Management.ManagementObjectSearcher($"SELECT ParentProcessId FROM Win32_Process WHERE ProcessId = {pid}");
        foreach (var o in searcher.Get()) return Convert.ToInt32(o["ParentProcessId"]);
        return null;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] private static extern int GetAwarenessFromDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

#endif
}
#endif
