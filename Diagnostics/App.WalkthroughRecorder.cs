#if DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

/// <summary>
/// --screenshot-walkthrough &lt;out-dir&gt; [scene...]: the website's moving walkthrough, one clip a scene, 1920x1080 at 60 frames a
/// second. TrayTrigger draws every frame from its own windows (off the screen, so nothing else is in the picture), and
/// WPF's animation clock is stepped one frame at a time: however long a frame takes to draw, the clip plays at the speed
/// the app runs at. Needs ffmpeg on the path, and a copy of a library (TRAYTRIGGER_CAPTURE_DATA). Nothing is saved and no
/// game is started. tools/Make-Walkthrough.py puts the clips together.
/// Named "stills", it takes the page's pictures instead, for tools/Make-SiteMedia.py.
/// </summary>
public partial class App
{
    private void RunWalkthroughRecorder(string outDir, string[] only)
    {
        _skipSettingsSaveOnExit = true;
        Directory.CreateDirectory(outDir);
        var frame = new DispatcherFrame();
        Dispatcher.BeginInvoke(async () =>
        {
            try { await new WalkthroughRecorder(this, outDir, only).RunAsync(); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(outDir, "record-error.txt"), ex.ToString()); }
            finally { frame.Continue = false; }
        });
        Dispatcher.PushFrame(frame);
        ExitApplication();
    }

    /// <summary>WPF's animation clock, held still and moved on by hand.</summary>
    public class SteppedClock : DispatchProxy
    {
        internal TimeSpan Now;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Now;

        internal static SteppedClock Install(Dispatcher dispatcher)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var contextType = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext", throwOnError: true)!;
            object context = contextType.GetMethod("From", any, [typeof(Dispatcher)])!.Invoke(null, [dispatcher])!;
            object time = contextType.GetProperty("TimeManager", any)!.GetValue(context)!;
            var field = time.GetType().GetField("_systemClock", any)!;
            object real = field.GetValue(time)!;
            object proxy = DispatchProxy.Create(field.FieldType, typeof(SteppedClock));
            var clock = (SteppedClock)proxy;
            clock.Now = (TimeSpan)field.FieldType.GetProperty("CurrentTime", any)!.GetValue(real)!;
            field.SetValue(time, proxy);
            return clock;
        }
    }

    private sealed class WalkthroughRecorder(App app, string outDir, string[] only)
    {
        private const int PxW = 1920, PxH = 1080, Fps = 60;

        private readonly MainWindow _window = app._mainWindow!;
        private readonly MainViewModel _main = app._mainViewModel!;
        private readonly RenderTargetBitmap[] _target = new RenderTargetBitmap[1];
        private readonly byte[] _pixels = new byte[PxW * PxH * 4];
        private SteppedClock _clock = null!;
        private Process? _ffmpeg;
        // How much larger than life the page is drawn (its window is that much smaller): the Desktop pages' text reads at the clip's size in a web page.
        private double _zoom = 1;

        [DllImport("user32.dll")]
        private static extern int GetWindowRgnBox(IntPtr hwnd, out System.Drawing.Rectangle box);

        internal async Task RunAsync()
        {
            _window.Show();
            _main.CurrentSection = NavSection.Library;
            _main.SettingsVM.LibraryViewMode = "Showcase";
            Place();
            await Wait(1500);
            // Games tagged as Steam's read as Steam's everywhere (in memory, after the check for what is installed).
            foreach (var card in _main.Library.Games.Where(c => c.Game.ForceSteamOverlayTag && !c.Game.IsEpicGame))
            {
                card.Game.IsSteamGame = true;
                card.RefreshProperties();
            }
            await UseSampleParts();
            _clock = SteppedClock.Install(_window.Dispatcher);
            foreach (var (name, scene) in new (string, Func<Task>)[]
                     {
                         ("couch", Couch), ("desktop", Desktop), ("search", Search), ("setup", Setup), ("smart", Smart), ("profiles", Profiles), ("system", Optimization), ("crop", Crop),
                         ("popup", Popup), ("tray", Tray), ("activity", Activity), ("stats", Stats), ("stills", Stills), ("checks", CheckStill),
                     })
            {
                // The page's pictures are asked for by name: they aren't part of the clips.
                if (only.Length == 0 && name is "stills" or "checks") continue;
                if (only.Length > 0 && !only.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                try { await scene(); }
                catch (Exception ex) { File.AppendAllText(Path.Combine(outDir, "record-error.txt"), name + ": " + ex + Environment.NewLine); }
                finally { EndClip(); }
            }
        }

        /// <summary>A sample PC's parts beside a game's requirements, not this PC's: the summary read once is changed in place.</summary>
        private static async Task UseSampleParts()
        {
            await SystemInfoService.GetPcSummaryAsync();
            var read = (Lazy<Task<PcSummary>>)typeof(SystemInfoService).GetField("HardwareOnce", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            var parts = await read.Value;
            foreach (var (name, value) in new (string, object)[]
                     {
                         (nameof(PcSummary.Cpu), "Intel Core i7-13700K"), (nameof(PcSummary.CpuCores), 16), (nameof(PcSummary.InstalledRamGb), 32.0),
                         (nameof(PcSummary.Gpu), "NVIDIA GeForce RTX 4070"), (nameof(PcSummary.GpuMemoryGb), 12.0), (nameof(PcSummary.Motherboard), ""), (nameof(PcSummary.Bios), ""),
                     })
                typeof(PcSummary).GetProperty(name)!.SetValue(parts, value);
        }

        // --- The scenes ---

        /// <summary>Fullscreen mode: along the strip and on to the Apps tab; then Game Details sliding in and its Media tab.</summary>
        private async Task Couch()
        {
            _main.Tools.ReplaceToolsForCapture(_main.Tools.Tools.Select(t => t.Tool).ToList());
            ChecksAllFine();
            _zoom = 1;
            _main.IsFullScreenLibrary = true;
            await Wait(900);
            Place();
            CouchBarViewModel.Instance.NoteController(PadKind.Xbox);
            _window.LibraryPage.FocusGames();
            await Wait(1500);
            var games = _main.Library.Showcase.Strip.OfType<GameCardViewModel>().ToList();
            // Each banner read once, so it is there at once when its game is picked, as after a first visit.
            foreach (var game in games.Take(7)) await Pick(game, 500);
            await Pick(games[0], 600);

            StartClip("couch-strip");
            await Hold(1.5);
            foreach (var game in games.Skip(1).Take(2)) { await Pick(game, 350); await Hold(1.5); }
            _main.Library.SelectCategoryTab(LibraryViewModel.AppsTab);
            await Wait(500);
            _window.LibraryPage.FocusGames();
            await Wait(400);
            await Hold(1.5);
            foreach (var tool in _main.FullScreenToolShowcase.Strip.Select(t => t.Card).Skip(1).Take(1).ToList())
            {
                _main.FullScreenToolShowcase.Current = tool;
                _window.LibraryPage.FocusGames();
                await Wait(400);
                await Hold(1.5);
            }
            EndClip();
            _main.Library.SelectCategoryTab(LibraryConstants.AllCategory);
            await Wait(700);

            StartClip("couch-details");
            await Pick(games[0], 600);
            await Hold(0.6);
            await WithDialog<GameDetailsDialog>(() => _main.OpenGameDetails(games[0]), async dialog =>
            {
                var vm = (GameDetailsViewModel)dialog.DataContext;
                await Film(1.2);
                await Hold(1.8);
                if (dialog.FindName("DetailsScroll") is ScrollViewer scroll) await Glide(scroll, 330, 0.9);
                await Hold(1.5);
                vm.SelectedTab = GameDetailsTab.Media;
                for (int n = 0; n < 60 && !(vm.HasMedia && !vm.IsMediaLoading); n++) await Wait(250);
                await Wait(5000);
                await Hold(2.0);
                vm.SelectedTab = GameDetailsTab.Notes;
                await Wait(700);
                await Hold(3.2);
            });
            await Hold(0.6);

            EndClip();
            CouchBarViewModel.Instance.NotePointer();
            _main.IsFullScreenLibrary = false;
            await Wait(1200);
        }

        /// <summary>Desktop mode: Showcase, then the poster grid, then a collection.</summary>
        private async Task Desktop()
        {
            _main.SettingsVM.LibraryViewMode = "Showcase";
            await Page(NavSection.Library, 1.25);
            var games = _main.Library.Showcase.Strip.OfType<GameCardViewModel>().ToList();
            await Pick(games[1], 500);
            await Pick(games[0], 800);
            StartClip("desktop");
            await Hold(1.8);
            await Pick(games[1], 400);
            await Hold(1.6);
            foreach (var (view, seconds) in new[] { ("Poster Grid", 2.0) })
            {
                _main.SettingsVM.LibraryViewMode = view;
                await Wait(1200);
                await Hold(seconds);
            }
            foreach (var tab in _main.Library.CollectionTabs.Skip(1).Take(1).ToList())
            {
                _main.Library.SelectCollectionTab(tab.Name);
                await Wait(600);
                await Hold(1.6);
            }
            _main.Library.SelectCollectionTab(_main.Library.CollectionTabs[0].Name);
            await Wait(400);
        }

        /// <summary>Search everything (Ctrl+K), typed a letter at a time.</summary>
        private async Task Search()
        {
            _main.Settings.RecentSearchChoices.Clear();
            await Page(NavSection.Library, 1.5);
            StartClip("search");
            await Hold(0.4);
            _window.OpenGlobalSearch();
            await Wait(500);
            await Hold(0.5);
            const string query = "controller";
            for (int n = 1; n <= query.Length; n++)
            {
                _window.OpenGlobalSearch(query[..n]);
                _window.SearchOverlay.Box.CaretIndex = n;
                await Wait(260);
                await Hold(0.11);
            }
            await Hold(1.6);
            EndClip();
            _window.SearchOverlay.Close(restoreFocus: false);
        }

        /// <summary>Smart Search: a question about a game answered from the records, then a setting changed, both in plain words.</summary>
        private async Task Smart()
        {
            _main.Settings.RecentSearchChoices.Clear();
            _main.SettingsVM.LibraryViewMode = "Showcase";
            await Page(NavSection.Library, 1.5);
            var first = _main.Library.Showcase.Strip.OfType<GameCardViewModel>().First();
            // Off first, so asking for it on changes something.
            first.Game.Hdr = HdrMode.Off;
            await Pick(first, 900);
            // Opened once before the clip, so what it reads is loaded and the page behind is at rest.
            var panel = _window.AskPanel;
            _window.OpenAskOrSearch();
            await Wait(9000);
            panel.Close(restoreFocus: false);
            await Settle();
            StartClip("smart");
            await Hold(0.8);
            _window.OpenAskOrSearch();
            await Film(0.6);
            await Hold(0.7);
            foreach (var (words, rest) in new[] { ("how long have i played red dead", 1.9), ("turn hdr on for witcher 3", 2.1) })
            {
                for (int n = 1; n <= words.Length; n++)
                {
                    panel.SetQuery(words[..n]);
                    await Wait(30);
                    await Hold(0.05);
                }
                await Wait(700);
                await Hold(0.7);
                panel.PressEnter();
                await Wait(700);
                await Film(0.5);
                await Hold(rest);
            }
            EndClip();
            panel.Close(restoreFocus: false);
            await Settle();
        }

        /// <summary>The System page's Performance Profiles: Optimized's tweaks, then what Aggressive adds.</summary>
        private async Task Profiles()
        {
            _main.SystemVM.ShowCheckReportsForCapture(SampleStutterReport(), SampleGamingReport());
            await Page(NavSection.System, 1.4);
            _main.SystemVM.CurrentSubSection = SystemSubSection.GameProfiles;
            await Wait(1500);
            var scroll = _window.SystemPage.ContentScroll;
            StartClip("profiles");
            await Hold(0.9);
            await GlideTo(scroll, Heading(scroll, "Optimized Profile"), 0.9);
            await Hold(1.7);
            await GlideTo(scroll, Heading(scroll, "Aggressive Profile (adds to Optimized)"), 1.3);
            await Hold(1.8);
            EndClip();
            scroll.ScrollToTop();
        }

        /// <summary>Both PC Checks, top to bottom, with a sample result (not this PC's); then the Performance Tweaks with their state. Nothing is switched.</summary>
        private async Task Optimization()
        {
            _main.SystemVM.ShowCheckReportsForCapture(SampleStutterReport(), SampleGamingReport());
            await Page(NavSection.System, 1.4);
            _main.SystemVM.CurrentSubSection = SystemSubSection.PerformanceTweaks;
            for (int n = 0; n < 40 && _main.SystemVM.Tweaks.Count == 0; n++) await Wait(250);
            await Wait(2500);
            _main.SystemVM.CurrentSubSection = SystemSubSection.Checks;
            _main.SystemVM.ShowCheckReportsForCapture(SampleStutterReport(), SampleGamingReport());
            await Wait(1200);
            var scroll = _window.SystemPage.ContentScroll;
            StartClip("checks");
            await Hold(2.0);
            await Glide(scroll, Math.Min(scroll.ScrollableHeight, 300), 0.8);
            await Hold(1.7);
            await GlideTo(scroll, Heading(scroll, "Gaming Check"), 0.9);
            await Hold(2.0);
            if (scroll.ScrollableHeight - scroll.VerticalOffset > 20)
            {
                await Glide(scroll, scroll.ScrollableHeight - scroll.VerticalOffset, 0.8);
                await Hold(1.8);
            }
            _main.SystemVM.CurrentSubSection = SystemSubSection.PerformanceTweaks;
            await Wait(900);
            StartClip("tweaks");
            await Hold(1.6);
            await GlideTo(scroll, Heading(scroll, "Display & Input"), 0.9);
            await Hold(1.7);
        }

        /// <summary>A sample PC, the same parts as beside a game's requirements (<see cref="UseSampleParts"/>).</summary>
        private static SystemHardwareReport SampleHardware(bool fine) => new()
        {
            Cpu = new CpuHardwareInfo { ModelName = "Intel Core i7-13700K", PhysicalCores = 16 },
            Ram = new RamHardwareInfo { SpeedMhz = 6000, RatedSpeedMhz = 6000, TotalGigabytes = 31.8, InstalledGigabytes = 32, InstalledModules = 2, MemorySlots = 4, ModulesAreSocketed = true, ModuleGigabytes = [16, 16] },
            Displays = { new DisplayHardwareInfo { MonitorName = "Main display", RefreshRateHz = fine ? 165 : 60, MaxRefreshRateHz = 165, Width = 2560, Height = 1440, AdapterLuid = 1 } },
            Drives = { new DriveStorageInfo { DriveLetter = "C:", MediaTypeDisplay = "NVMe SSD", GameCount = 14, TotalGigabytes = 2000, FreeGigabytes = 900 } },
            Gpus = { new GpuHardwareInfo { ModelName = "GeForce RTX 4070", IsDedicated = true, PcieCurrentWidth = 16, PcieMaxWidth = 16, PcieCurrentGeneration = 4, PcieMaxGeneration = 4, LargestBarBytes = 12L << 30, VramGigabytes = 12, Vendor = GpuVendor.Nvidia, AdapterLuid = 1, DriverDateValue = DateTime.Now.AddDays(-20) } },
        };

        private static SystemTweakItem Tweak(string id, bool on) => new() { Id = id, IsOptimal = on, IsAvailable = true };
        private static readonly WindowsVersion SampleWindows = new(26200, 9711, "Professional", "25H2");

        /// <summary>Every check a PC like the sample one gets, with a few things found; none when <paramref name="fine"/>.</summary>
        private static StutterCheckReport SampleStutterReport(bool fine = false) => StutterCheckService.Run(new StutterCheckInputs
        {
            Hardware = SampleHardware(fine), OverlayApps = fine ? [] : ["Steam", "Discord", "NVIDIA App"], SearchIndexerBusy = false,
            Tweaks = [Tweak("nv_shader_cache", fine), Tweak("dx_shader_cache", true), Tweak("hags", true), Tweak("game_dvr", fine), Tweak("game_mode", true), Tweak("power_plan", true)],
            Pagefile = new PagefileState(PagefileKind.SystemManaged), SensorTools = [], Windows = SampleWindows, WallpaperSlideshowAutoAccent = false, TimerFrequency = 10_000_000,
        }, DateTime.Now, TimeSpan.FromSeconds(1.2));

        private static StutterCheckReport SampleGamingReport(bool fine = false) => GamingCheckService.Run(new GamingCheckInputs
        {
            Hardware = SampleHardware(fine), WindowsDriveLetter = "C:", Power = (false, false, false), IsLaptop = false, InstalledRamGb = 32,
            DriveHealth = [new DriveHealthState("SSD", true)], HardwareErrors = [], ActiveAntivirus = ["Windows Defender"], MicrocodeRevision = 0x133,
            SecureBootOn = true, Tpm2Present = true, ControlledFolderAccessOn = false, RestartWaiting = false, Connection = ConnectionKind.Wired, BackgroundApps = [], GSyncOn = true,
            Windows = SampleWindows, IntelApo = IntelApoState.Present,
            Tweaks = [Tweak("vrr_global", fine), Tweak("windowed_opts", true), Tweak("core_isolation", false)],
        }, DateTime.Now, TimeSpan.FromSeconds(1.2));

        /// <summary>The checks as run, with nothing found: what a game's page then says under its name and in Your PC.</summary>
        private void ChecksAllFine() => _main.SystemVM.ShowCheckReportsForCapture(SampleStutterReport(fine: true), SampleGamingReport(fine: true));

        private static FrameworkElement Heading(DependencyObject within, string text) =>
            FindVisualChildren<TextBlock>(within).First(t => t.IsVisible && t.Text == text);

        /// <summary>Scrolls until <paramref name="heading"/> is near the top.</summary>
        private async Task GlideTo(ScrollViewer scroll, FrameworkElement heading, double seconds)
        {
            double to = scroll.VerticalOffset + heading.TransformToAncestor(scroll).Transform(new Point(0, 0)).Y - 24;
            await Glide(scroll, Math.Clamp(to, 0, scroll.ScrollableHeight) - scroll.VerticalOffset, seconds);
        }

        /// <summary>A game's own setup: its profile picked and everything it changes, then CPU cores, HDR and DLSS.</summary>
        private async Task Setup()
        {
            ChecksAllFine();
            _main.SettingsVM.LibraryViewMode = "Showcase";
            await Page(NavSection.Library, 1.1);
            var game = _main.Library.Games.OrderByDescending(g => g.Game.LastPlayed).First();
            game.Game.PerformanceProfile = PerformanceProfileMode.Optimized;
            game.Game.Hdr = HdrMode.On;
            await Pick(game, 900);
            await WithDialog<GameDetailsDialog>(() => _main.OpenGameDetails(game), async dialog =>
            {
                for (int n = 0; n < 80; n++) { _clock.Now += TimeSpan.FromMilliseconds(16); await Wait(20); }
                dialog.ShowSettings(GameEditSection.Performance);
                await Wait(2500);
                var scroll = FindVisualChildren<ScrollViewer>(dialog).First(s => s.Name == "EditScroll");
                var edit = (GameEditViewModel)((FrameworkElement)scroll.Content).DataContext;
                StartClip("setup");
                await Hold(1.0);
                edit.PerformanceProfile = PerformanceProfileMode.Aggressive;
                await Wait(300);
                await Hold(1.6);
                if (edit.CanExpandProfileSummary) edit.ToggleProfileSummaryCommand.Execute(null);
                await Wait(300);
                await Hold(1.8);
                await GlideTo(scroll, Heading(scroll, "Cores and HDR"), 0.9);
                await Hold(1.7);
                await GlideTo(scroll, Heading(scroll, "NVIDIA DLSS Override"), 0.9);
                await Hold(0.8);
                // Only ticked: the driver is not touched until Save, and it is unticked again below.
                if (edit.Dlss.WaitsForSave) edit.Dlss.OverrideEnabled = true;
                await Wait(300);
                await Hold(1.5);
                EndClip();
                if (edit.Dlss.WaitsForSave) edit.Dlss.OverrideEnabled = false;
                // As it was, so closing has nothing to ask about.
                edit.PerformanceProfile = PerformanceProfileMode.Optimized;
            });
            game.Game.PerformanceProfile = PerformanceProfileMode.Aggressive;
        }

        /// <summary>Cropping a wide picture to a poster: the frame dragged, then zoomed.</summary>
        private async Task Crop()
        {
            _main.SettingsVM.LibraryViewMode = "Poster Grid";
            await Page(NavSection.Library, 1.6);
            var game = _main.Library.Games.OrderByDescending(g => g.Game.LastPlayed).First();
            string banner = ShowcaseViewModel.BannerPathFor(game.Game) ?? throw new InvalidOperationException("no banner to crop");
            var dialog = new CropArtDialog(IconExtractorService.LoadBitmapSafely(banner)!, banner, banner: false) { Owner = _window };
            dialog.Show();
            Centre(dialog);
            await Wait(800);
            StartClip("crop");
            await Hold(0.6);
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var move = typeof(CropArtDialog).GetMethod("MoveTo", hidden)!;
            var at = (Point)typeof(CropArtDialog).GetField("_centre", hidden)!.GetValue(dialog)!;
            double to = at.X * 1.47;
            await Ease(1.3, t => move.Invoke(dialog, [new Point(at.X + (to - at.X) * t, at.Y)]));
            await Hold(0.25);
            var zoom = (Slider)dialog.FindName("ZoomSlider");
            await Ease(0.9, t => { zoom.Value = 1 + 0.3 * t; move.Invoke(dialog, [new Point(to, at.Y * (1 - 0.15 * t))]); });
            await Hold(0.9);
            EndClip();
            dialog.Close();
        }

        /// <summary>The launch popup, its bar sweeping, large enough to read.</summary>
        private async Task Popup()
        {
            _main.SettingsVM.LibraryViewMode = "Poster Grid";
            await Page(NavSection.Library, 1.5);
            var game = _main.Library.Games.OrderByDescending(g => g.Game.LastPlayed).First();
            var popup = new LaunchPopupWindow { Owner = _window };
            popup.Render(new LaunchPopupContent(LaunchPopupKind.Launching, game.Name, "Launching", "closed Dropbox and Google Drive", app.GetLaunchTargetIcon(LaunchTarget.ForGame(game.Game)), null));
            const double zoom = 1.6;
            popup.Width = 320 * zoom;
            if (popup.Content is FrameworkElement card) card.LayoutTransform = new ScaleTransform(zoom, zoom);
            popup.Show();
            Centre(popup);
            await Wait(600);
            StartClip("popup");
            await Film(3.0);
            EndClip();
            popup.Close();
        }

        /// <summary>The tray icon's menu in a window of its own, so it can be drawn.</summary>
        private Window TrayMenu(out Border border, out List<UIElement> items)
        {
            _main.Settings.ShowRecentInTray = true;
            _main.Settings.GroupTrayMenuByCategory = true;
            MarkAvailable();
            if (app._trayIcon == null) app.InitializeTrayIcon();
            app.UpdateTrayContextMenu();
            var menu = app._trayIcon!.ContextMenu!;
            items = menu.Items.OfType<UIElement>().ToList();
            menu.Items.Clear();
            var panel = new StackPanel();
            foreach (var item in items) panel.Children.Add(item);
            // Exit TrayTrigger, which the menu keeps below its rows.
            if (menu is TrayContextMenu { Footer: UIElement footer } tray)
            {
                tray.Footer = null;
                panel.Children.Add(footer);
            }
            border = new Border
            {
                Background = AppPalette.Brush("BrushSurface"), BorderBrush = AppPalette.Brush("BrushBorderStrong"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(6), MinWidth = 275, Child = panel,
            };
            return new Window
            {
                Owner = _window, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false,
                ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight, Content = border, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = _window.Left, Top = _window.Top,
            };
        }

        /// <summary>The tray icon's menu, the highlight moving down it to a game.</summary>
        private async Task Tray()
        {
            _main.SettingsVM.LibraryViewMode = "Showcase";
            await Page(NavSection.Library, 1);
            var popup = TrayMenu(out var border, out var items);
            popup.Show();
            popup.UpdateLayout();
            // As tall as the page allows, at its right, where the tray is.
            double fit = Math.Min(1.6, _window.ActualHeight * 0.92 / border.ActualHeight);
            border.LayoutTransform = new ScaleTransform(fit, fit);
            popup.UpdateLayout();
            popup.Left = _window.Left + _window.ActualWidth - popup.ActualWidth - _window.ActualHeight * 0.03;
            popup.Top = _window.Top + _window.ActualHeight * 0.97 - popup.ActualHeight;
            await Wait(600);
            var light = typeof(MenuItem).GetProperty(nameof(MenuItem.IsHighlighted))!.GetSetMethod(nonPublic: true)!;
            StartClip("tray");
            await Hold(1.4);
            foreach (var item in items.OfType<MenuItem>().Where(m => m.IsEnabled && m.Focusable).Take(4))
            {
                light.Invoke(item, [true]);
                await Wait(250);
                await Hold(item == items.OfType<MenuItem>().Where(m => m.IsEnabled && m.Focusable).ElementAt(3) ? 1.6 : 0.35);
                light.Invoke(item, [false]);
            }
            EndClip();
            popup.Close();
        }

        /// <summary>Activity &amp; History: a launch's Played row opening.</summary>
        private async Task Activity()
        {
            SeedActivity(out string title);
            await Page(NavSection.Activity, 1.55);
            StartClip("activity");
            await Hold(0.9);
            if (_main.ActivityVM.Groups.FirstOrDefault(g => g.Text.StartsWith("Played " + title, StringComparison.Ordinal)) is { } played) played.IsExpanded = true;
            await Wait(300);
            await Hold(3.0);
        }

        private void SeedActivity(out string title)
        {
            title = "The Witcher 3: Wild Hunt — Remastered";
            var start = DateTime.Now.AddHours(-3);
            if (ActivityService.Current is { } history)
            {
                // Only these rows in the picture. Never outside a copy of a library: it would be the user's own history.
                if (Environment.GetEnvironmentVariable("TRAYTRIGGER_CAPTURE_DATA") is { Length: > 0 } copy && Directory.Exists(copy)) history.Clear();
                int back = 30;
                foreach (var (text, subject) in new[] { ("Played BioShock 2 Remastered · 1h 5m", "BioShock 2 Remastered"), ("Played Red Dead Redemption 2 · 48m", "Red Dead Redemption 2") })
                    history.Record(ActivityLevel.Activity, text, subject: subject, detail: "Profile: Optimized · changed: Ultimate Performance power plan.\nPut back: everything.", groupKey: "played|" + subject).TimeUtc = DateTime.UtcNow.AddHours(-(back -= 3));
                var row = history.Record(ActivityLevel.Change, $"Played {title} · 1h 12m", subject: title,
                    detail: $"Played: from {start:HH:mm} to {start.AddMinutes(72):HH:mm} · launched through Steam.\n"
                        + "Profile: Aggressive · changed: Ultimate Performance power plan · HDR on · NVIDIA power management: Prefer maximum performance · Windows' multimedia scheduler settings.\n"
                        + "Put back: everything.\n"
                        + "Game: exempt from Windows power throttling.\n"
                        + "Scripts: pre-launch Example-CloseBackgroundApps.ps1 ran · closed Dropbox and Google Drive.\n"
                        + "Tools: MSI Afterburner started, closed after.",
                    groupKey: "played|campaign");
                row.TimeUtc = start.AddMinutes(72).ToUniversalTime();
            }
            _main.ActivityVM.Refresh();
        }

        /// <summary>Play Stats: a month, then the year and when in the week and day it was played.</summary>
        private async Task Stats()
        {
            app.SeedPlayStatsSamples();
            _main.PlayStatsVM.Range = PlayStatsRange.Month;
            await Page(NavSection.PlayStats, 1.3);
            // The month before this one: a whole one.
            if (_main.PlayStatsVM.PreviousCommand.CanExecute(null)) _main.PlayStatsVM.PreviousCommand.Execute(null);
            await Wait(1500);
            StartClip("stats");
            await Hold(2.2);
            _main.PlayStatsVM.Range = PlayStatsRange.Year;
            await Wait(1200);
            await Hold(2.0);
            var scroll = (ScrollViewer)_window.PlayStatsPage.FindName("PageScroller");
            await GlideTo(scroll, Heading(scroll, "When You Play"), 1.0);
            await Hold(2.2);
        }

        // --- The page's pictures ---

        /// <summary>The Stutter Check card with a sample result. On its own as "checks": it needs no library.</summary>
        private async Task CheckStill()
        {
            _main.SystemVM.ShowCheckReportsForCapture(SampleStutterReport(), SampleGamingReport());
            await Page(NavSection.System, 1.1);
            await Wait(2500);
            _main.SystemVM.CurrentSubSection = SystemSubSection.Checks;
            _main.SystemVM.ShowCheckReportsForCapture(SampleStutterReport(), SampleGamingReport());
            await Wait(1200);
            await Shoot("card-stutter", _window, "Stutter Check", new Size(960, 1100));
            Heading(_window.SystemPage, "Gaming Check").BringIntoView();
            _window.SystemPage.ContentScroll.ScrollToEnd();
            await Wait(600);
            await Shoot("card-gaming", _window, "Gaming Check", new Size(960, 1500));
        }

        /// <summary>The site's and README's pictures, one PNG each: whole pages at 1920x1080, single cards and dialogs at twice their size.</summary>
        private async Task Stills()
        {
            ChecksAllFine();
            var game = _main.Library.Games.OrderByDescending(g => g.Game.LastPlayed).First();
            game.Game.PerformanceProfile = PerformanceProfileMode.Aggressive;
            game.Game.Hdr = HdrMode.On;

            _main.SettingsVM.LibraryViewMode = "Showcase";
            await Page(NavSection.Library, 1.25);
            var games = _main.Library.Showcase.Strip.OfType<GameCardViewModel>().ToList();
            await Pick(games[1], 1500);
            await Frame("library-showcase");
            var tray = TrayMenu(out _, out _);
            tray.Show();
            await Wait(500);
            await Shoot("tray", tray);
            tray.Close();

            _main.SettingsVM.LibraryViewMode = "Poster Grid";
            await Wait(1500);
            await Frame("library-posters");
            string banner = ShowcaseViewModel.BannerPathFor(game.Game)!;
            var crop = new CropArtDialog(IconExtractorService.LoadBitmapSafely(banner)!, banner, banner: false) { Owner = _window };
            crop.Show();
            Centre(crop);
            await Wait(600);
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var at = (Point)typeof(CropArtDialog).GetField("_centre", hidden)!.GetValue(crop)!;
            typeof(CropArtDialog).GetMethod("MoveTo", hidden)!.Invoke(crop, [new Point(at.X * 1.47, at.Y)]);
            await Wait(300);
            await Shoot("crop", crop);
            crop.Close();

            // Game Details as Desktop mode's own window, tall enough for all of it.
            await Page(NavSection.Library, 1);
            await WithDialog<GameDetailsDialog>(() => _main.OpenGameDetails(game), async dialog =>
            {
                var vm = (GameDetailsViewModel)dialog.DataContext;
                await Settle();
                await Wait(2500);
                await Shoot("details-overview", dialog, size: new Size(945, 1300));
                vm.SelectedTab = GameDetailsTab.Media;
                for (int n = 0; n < 60 && !(vm.HasMedia && !vm.IsMediaLoading); n++) await Wait(250);
                await Wait(6000);
                await Shoot("details-media", dialog, size: new Size(945, 900));
                vm.SelectedTab = GameDetailsTab.Notes;
                await Wait(1500);
                await Shoot("details-notes", dialog, size: new Size(945, 960));
                dialog.ShowSettings(GameEditSection.Performance);
                await Wait(2500);
                var small = new Size(640, 1500);
                await Shoot("card-profile", dialog, "Profile", small);
                await Shoot("card-cores", dialog, "Cores and HDR", small);
                dialog.ShowSettings(GameEditSection.Launch);
                await Wait(1500);
                // Started from its Steam link: no folder of this PC in the picture. Put back after, so closing has nothing to ask.
                var edit = (GameEditViewModel)((FrameworkElement)FindVisualChildren<ScrollViewer>(dialog).First(v => v.Name == "EditScroll").Content).DataContext;
                string own = edit.ExecutablePath;
                edit.ExecutablePath = "steam://rungameid/292030";
                await Wait(300);
                await Shoot("card-launch", dialog, "How It Starts", small);
                edit.ExecutablePath = own;
            });

            await CheckStill();

            SeedActivity(out string title);
            await Page(NavSection.Activity, 1.55);
            if (_main.ActivityVM.Groups.FirstOrDefault(g => g.Text.StartsWith("Played " + title, StringComparison.Ordinal)) is { } played) played.IsExpanded = true;
            await Wait(800);
            await Frame("activity");

            // A darker banner than the first game's behind the numbers.
            _main.Library.Games.Move(_main.Library.Games.IndexOf(games[2]), 0);
            app.SeedPlayStatsSamples();
            _main.PlayStatsVM.Range = PlayStatsRange.Month;
            await Page(NavSection.PlayStats, 1.3);
            if (_main.PlayStatsVM.PreviousCommand.CanExecute(null)) _main.PlayStatsVM.PreviousCommand.Execute(null);
            await Wait(1500);
            await Frame("play-stats");
            _main.PlayStatsVM.Range = PlayStatsRange.Year;
            await Wait(1500);
            var statsScroll = (ScrollViewer)_window.PlayStatsPage.FindName("PageScroller");
            var habits = Heading(statsScroll, "When You Play");
            statsScroll.ScrollToVerticalOffset(statsScroll.VerticalOffset + habits.TransformToAncestor(statsScroll).Transform(new Point(0, 0)).Y - 24);
            await Wait(600);
            await Frame("play-stats-habits");

            // Smart Search, with a question about a game answered.
            _main.Settings.RecentSearchChoices.Clear();
            _main.SettingsVM.LibraryViewMode = "Showcase";
            await Page(NavSection.Library, 1.5);
            // Off first, so asking for it on changes something.
            game.Game.Hdr = HdrMode.Off;
            await Pick(games[0], 900);
            _window.OpenAskOrSearch();
            await Wait(9000);
            foreach (string words in new[] { "how long have i played red dead", "turn hdr on for witcher 3" })
            {
                _window.AskPanel.SetQuery(words);
                await Wait(1500);
                _window.AskPanel.PressEnter();
                await Wait(1500);
            }
            await Frame("smart-search");
            _window.AskPanel.Close(restoreFocus: false);
            game.Game.Hdr = HdrMode.On;

            var tools = _main.Tools.Tools.Select(t => t.Tool).ToList();
            foreach (var chat in tools.Where(t => t.Name == "Discord")) chat.IsFavorite = chat.CloseForGames = chat.ReopenAfterGames = true;
            _main.Tools.ReplaceToolsForCapture(tools);
            await Page(NavSection.Tools, 1.4);
            await Frame("tools");

            _main.SettingsVM.LibraryViewMode = "Showcase";
            await Page(NavSection.Library, 1);
            ChecksAllFine();
            _main.IsFullScreenLibrary = true;
            await Wait(900);
            Place();
            CouchBarViewModel.Instance.NoteController(PadKind.Xbox);
            _window.LibraryPage.FocusGames();
            await Wait(1500);
            games = _main.Library.Showcase.Strip.OfType<GameCardViewModel>().ToList();
            foreach (int n in new[] { 1, 3, 4 })
            {
                await Pick(games[n], 1500);
                await Frame("fullscreen-" + n);
            }
            await Pick(games[0], 1200);
            await WithDialog<GameDetailsDialog>(() => _main.OpenGameDetails(games[0]), async _ =>
            {
                await Settle();
                await Wait(2000);
                await Frame("fullscreen-details");
            });
            _main.Library.SelectCategoryTab(LibraryViewModel.AppsTab);
            await Wait(700);
            _window.LibraryPage.FocusGames();
            await Wait(800);
            await Frame("fullscreen-apps");
            CouchBarViewModel.Instance.NotePointer();
            _main.IsFullScreenLibrary = false;
        }

        /// <summary>Lets whatever is moving finish.</summary>
        private async Task Settle()
        {
            for (int n = 0; n < 80; n++) { _clock.Now += TimeSpan.FromMilliseconds(16); await Wait(20); }
        }

        /// <summary>The page and what is over it, as a clip shows them.</summary>
        private async Task Frame(string name)
        {
            await Settle();
            Draw();
            Save(BitmapSource.Create(PxW, PxH, 96, 96, PixelFormats.Pbgra32, null, _pixels, PxW * 4), name);
        }

        /// <summary>A window, or its card with this title, at twice its size; resized to <paramref name="size"/> for the picture when given.</summary>
        private async Task Shoot(string name, Window window, string? card = null, Size? size = null)
        {
            // Drawn smaller on screen, so a window taller than the monitor still fits on it; the picture makes up for it.
            double shrink = size == null ? 1 : 0.7, scale = 2 / shrink;
            if (size is { } room)
            {
                window.SizeToContent = SizeToContent.Manual;
                window.MinWidth = window.MinHeight = 0;
                window.MaxWidth = window.MaxHeight = double.PositiveInfinity;
                ((FrameworkElement)window.Content).LayoutTransform = new ScaleTransform(shrink, shrink);
                window.Width = room.Width * shrink;
                window.Height = room.Height * shrink;
                await Settle();
                await Wait(600);
            }
            window.UpdateLayout();
            var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
            var part = card == null ? root : CardOf(root, card);
            var area = part.TransformToAncestor(window).TransformBounds(new Rect(part.RenderSize));
            var whole = new RenderTargetBitmap((int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var behind = new DrawingVisual();
            using (var dc = behind.RenderOpen())
                if (!window.AllowsTransparency && window.Background is { } brush) dc.DrawRectangle(brush, null, new Rect(root.RenderSize));
            whole.Render(behind);
            whole.Render(root);
            var px = new Int32Rect((int)(area.X * scale), (int)(area.Y * scale), (int)(area.Width * scale), (int)(area.Height * scale));
            px.Width = Math.Min(px.Width, whole.PixelWidth - px.X);
            px.Height = Math.Min(px.Height, whole.PixelHeight - px.Y);
            Save(new CroppedBitmap(whole, px), name);
            ((FrameworkElement)window.Content).LayoutTransform = Transform.Identity;
        }

        private void Save(BitmapSource picture, string name)
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(Path.Combine(outDir, name + ".png"));
            png.Save(file);
        }

        /// <summary>The card with this title: the outermost bordered box around it inside its scroll area.</summary>
        private static FrameworkElement CardOf(DependencyObject within, string title)
        {
            foreach (var heading in FindVisualChildren<TextBlock>(within).Where(t => t.IsVisible && t.Text == title && !IsInButton(t)))
            {
                FrameworkElement? card = null;
                DependencyObject? up = heading;
                for (; up is not (null or ScrollViewer); up = VisualTreeHelper.GetParent(up))
                    if (up is Border { BorderThickness.Left: > 0 } border) card = border;
                if (card != null && up != null) return card;
            }
            throw new InvalidOperationException("no card titled " + title);
        }

        private static bool IsInButton(DependencyObject item)
        {
            for (DependencyObject? up = item; up != null; up = VisualTreeHelper.GetParent(up)) if (up is ButtonBase) return true;
            return false;
        }

        // --- Driving the app ---

        private async Task Page(NavSection page, double zoom)
        {
            _zoom = zoom;
            _main.CurrentSection = page;
            Place();
            await Wait(1200);
        }

        private async Task Pick(GameCardViewModel game, int settleMs)
        {
            _window.LibraryPage.FocusGames(game);
            _main.Library.Showcase.Current = game;
            await Wait(settleMs);
        }

        /// <summary>Opens a modal dialog or side panel of type T and runs <paramref name="act"/> while it is open, filming its slide in and out.</summary>
        private async Task WithDialog<T>(Action open, Func<T, Task> act) where T : Window
        {
            var closed = new TaskCompletionSource();
            _ = _window.Dispatcher.BeginInvoke(() => { open(); closed.TrySetResult(); });
            T? dialog = null;
            // Nothing is filmed while it opens and fills in: the app shows nothing of it until then either.
            for (int n = 0; n < 160 && dialog == null; n++)
            {
                await Wait(25);
                dialog = Application.Current.Windows.OfType<T>().FirstOrDefault(d => d.IsVisible);
            }
            if (dialog == null) throw new InvalidOperationException(typeof(T).Name + " didn't open");
            try { await act(dialog); }
            finally
            {
                dialog.Close();
                for (int n = 0; n < 60 && !closed.Task.IsCompleted; n++)
                {
                    if (_ffmpeg != null) await Film(1.0 / Fps);
                    else { _clock.Now += TimeSpan.FromMilliseconds(16); await Wait(15); }
                }
            }
        }

        private async Task Glide(ScrollViewer scroll, double by, double seconds)
        {
            double from = scroll.VerticalOffset;
            await Ease(seconds, t => scroll.ScrollToVerticalOffset(from + by * t));
        }

        private async Task Ease(double seconds, Action<double> at)
        {
            int frames = (int)Math.Round(seconds * Fps);
            for (int n = 1; n <= frames; n++)
            {
                double t = (double)n / frames;
                at(t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2);
                await Film(1.0 / Fps);
            }
        }

        // Read as Steam's (RunAsync), the games the launcher doesn't list would show as not installed.
        private void MarkAvailable()
        {
            foreach (var card in _main.Library.Games) card.Availability = GameAvailability.Available;
        }

        private static Task Wait(int ms) => Task.Delay(ms);

        // The page itself at exactly the clip's size, off the screen to the left.
        private void Place()
        {
            _window.MinWidth = _window.MinHeight = 0;
            var dpi = VisualTreeHelper.GetDpi(_window);
            _window.WindowState = WindowState.Normal;
            _window.Width = PxW / dpi.DpiScaleX / _zoom;
            _window.Height = PxH / dpi.DpiScaleY / _zoom;
            _window.UpdateLayout();
            if (_window.Content is FrameworkElement page)
            {
                _window.Width += _window.Width - page.ActualWidth;
                _window.Height += _window.Height - page.ActualHeight;
            }
            _window.Left = SystemParameters.VirtualScreenLeft - _window.Width - 200;
            _window.Top = 0;
            _window.UpdateLayout();
        }

        private void Centre(Window over)
        {
            over.UpdateLayout();
            over.Left = _window.Left + (_window.ActualWidth - over.ActualWidth) / 2;
            over.Top = _window.Top + (_window.ActualHeight - over.ActualHeight) / 2;
        }

        // --- Filming ---

        private void StartClip(string name)
        {
            EndClip();
            _ffmpeg = Process.Start(new ProcessStartInfo("ffmpeg",
                $"-v error -y -f rawvideo -pix_fmt bgra -s {PxW}x{PxH} -r {Fps} -i - -c:v libx264 -preset veryfast -crf 8 -pix_fmt yuv444p \"{Path.Combine(outDir, name + ".mkv")}\"")
            {
                RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true,
            });
        }

        private void EndClip()
        {
            if (_ffmpeg == null) return;
            _ffmpeg.StandardInput.BaseStream.Flush();
            _ffmpeg.StandardInput.Close();
            _ffmpeg.WaitForExit(60000);
            _ffmpeg.Dispose();
            _ffmpeg = null;
        }

        /// <summary>This long of the app as it looks and moves, one frame at a time.</summary>
        private async Task Film(double seconds)
        {
            int frames = Math.Max(1, (int)Math.Round(seconds * Fps));
            for (int n = 0; n < frames; n++)
            {
                _clock.Now += TimeSpan.FromSeconds(1.0 / Fps);
                await NextTickAsync();
                Draw();
                await _ffmpeg!.StandardInput.BaseStream.WriteAsync(_pixels);
            }
        }

        /// <summary>This long of a page with nothing moving on it: drawn once and held.</summary>
        private async Task Hold(double seconds)
        {
            await Film(1.0 / Fps);
            for (int n = (int)Math.Round(seconds * Fps); n > 1; n--) await _ffmpeg!.StandardInput.BaseStream.WriteAsync(_pixels);
        }

        private static Task NextTickAsync()
        {
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int ticks = 0;
            void OnRendering(object? sender, EventArgs e)
            {
                if (++ticks < 2) return;
                CompositionTarget.Rendering -= OnRendering;
                done.TrySetResult();
            }
            CompositionTarget.Rendering += OnRendering;
            return done.Task;
        }

        /// <summary>The main window's page, then every window and popup open over it, where each sits.</summary>
        private void Draw()
        {
            // One time of day all through: drawing takes longer than the clip lasts, and the clock would race ahead.
            typeof(CouchBarViewModel).GetProperty(nameof(CouchBarViewModel.Clock))!.SetValue(CouchBarViewModel.Instance, "8:15 PM");
            MarkAvailable();
            _window.UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(_window);
            var page = (FrameworkElement)_window.Content;
            var origin = page.PointToScreen(new Point(0, 0));
            var scene = new DrawingVisual();
            using (var dc = scene.RenderOpen())
            {
                Paint(dc, _window, origin, dpi, rounded: false);
                foreach (var over in Application.Current.Windows.OfType<Window>().Where(w => w != _window && w.IsVisible && w.Owner == _window))
                {
                    // Clipped away to nothing: a side panel whose picture slides on the main window's own sheet.
                    if (GetWindowRgnBox(new WindowInteropHelper(over).Handle, out _) == 1) continue;
                    Paint(dc, over, origin, dpi, rounded: true);
                }
            }
            if (_target[0] == null || Math.Abs(_target[0].DpiX - dpi.PixelsPerInchX * _zoom) > 0.01)
                _target[0] = new RenderTargetBitmap(PxW, PxH, dpi.PixelsPerInchX * _zoom, dpi.PixelsPerInchY * _zoom, PixelFormats.Pbgra32);
            _target[0].Clear();
            _target[0].Render(scene);
            _target[0].CopyPixels(_pixels, PxW * 4, 0);
        }

        private readonly Dictionary<Window, RenderTargetBitmap> _layers = [];

        /// <summary>The window's root (not its content, which a picture would draw off by the window's border), where the window is.</summary>
        private void Paint(DrawingContext dc, Window window, Point origin, DpiScale dpi, bool rounded)
        {
            if (VisualTreeHelper.GetChildrenCount(window) == 0 || VisualTreeHelper.GetChild(window, 0) is not FrameworkElement { ActualWidth: > 0 } root) return;
            double sx = dpi.DpiScaleX * _zoom, sy = dpi.DpiScaleY * _zoom;
            int w = (int)Math.Ceiling(root.ActualWidth * sx), h = (int)Math.Ceiling(root.ActualHeight * sy);
            if (!_layers.TryGetValue(window, out var layer) || layer.PixelWidth != w || layer.PixelHeight != h || Math.Abs(layer.DpiX - 96 * sx) > 0.01)
                _layers[window] = layer = new RenderTargetBitmap(w, h, 96 * sx, 96 * sy, PixelFormats.Pbgra32);
            layer.Clear();
            layer.Render(root);
            var at = root.PointToScreen(new Point(0, 0));
            var place = new Rect((at.X - origin.X) / dpi.DpiScaleX, (at.Y - origin.Y) / dpi.DpiScaleY, w / sx, h / sy);
            double radius = AppShapes.Radius("RadiusWindow").TopLeft;
            if (rounded) dc.PushClip(new RectangleGeometry(place, radius, radius));
            if (window.Background is { } behind) dc.DrawRectangle(behind, null, place);
            dc.DrawImage(layer, place);
            if (!rounded) return;
            dc.Pop();
            if (window.AllowsTransparency) return;
            // The thin line Windows draws round a window.
            dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0x4A, 0x4E, 0x5C)), 1), place, radius, radius);
        }
    }
}
#endif
