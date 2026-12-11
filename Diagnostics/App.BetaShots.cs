#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

/// <summary>
/// --screenshot-beta &lt;out-dir&gt; [WxH]: the 2.1.5 features side by side, to check Desktop mode and Fullscreen mode, games
/// and tools, look and work alike. The Library's and the Tools page's Showcase, Game Details and Edit Tool sliding in
/// over each, both as dialogs from another view, then Fullscreen mode with Game Details, the Apps tab and Edit Tool over
/// it. Run it on a copy of a library (TRAYTRIGGER_CAPTURE_DATA): nothing is saved, but opening Game Details can refresh
/// a game's details.
/// </summary>
public partial class App
{
    private void RunBetaShots(string outDir, string? size)
    {
        _skipSettingsSaveOnExit = true;
        Directory.CreateDirectory(outDir);
        var window = _mainWindow!;
        var main = _mainViewModel!;
        int pxW = 1920, pxH = 1080;
        if (size?.Split('x') is [var w, var h] && int.TryParse(w, out int pw) && int.TryParse(h, out int ph)) (pxW, pxH) = (pw, ph);
        // Drawn from TrayTrigger's own windows, not copied off the screen: the main window, then any dialog or side panel
        // over it where it sits. Nothing else on the screen is in the picture, and the window can be off the screen.
        void Shot(string name)
        {
            LayoutCheck(name);
            var dpi = VisualTreeHelper.GetDpi(window);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var origin = window.PointToScreen(new Point(0, 0));
                foreach (var w in new[] { window }.Concat(Current.Windows.OfType<Window>().Where(o => o != window && o.IsVisible && o.Owner == window)))
                {
                    if (w.Content is not FrameworkElement content || content.ActualWidth <= 0) continue;
                    var bitmap = new RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(w.ActualHeight * dpi.DpiScaleY),
                        dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                    bitmap.Render(w);
                    var at = w.PointToScreen(new Point(0, 0));
                    dc.DrawImage(bitmap, new Rect((at.X - origin.X) / dpi.DpiScaleX, (at.Y - origin.Y) / dpi.DpiScaleY, w.ActualWidth, w.ActualHeight));
                }
            }
            var picture = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            picture.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(Path.Combine(outDir, name));
            encoder.Save(file);
        }
        // Whether the chip over the game's name is as wide as its text (a layout not yet redone shows it cut short).
        void LayoutCheck(string name)
        {
            if (window.LibraryPage.FindName("ShowcaseMeta") is FrameworkElement meta && meta.IsVisible
                && meta is System.Windows.Controls.Border { Child: FrameworkElement text })
                File.AppendAllText(Path.Combine(outDir, "layout.txt"),
                    $"{name}: chip {meta.ActualWidth:0} wide, text {text.ActualWidth:0}, measure valid {meta.IsMeasureValid}/{text.IsMeasureValid}{Environment.NewLine}");
        }
        // Off the screen to the left, so it covers nothing while it runs.
        void Size()
        {
            var dpi = VisualTreeHelper.GetDpi(window);
            window.WindowState = WindowState.Normal;
            window.Width = pxW / dpi.DpiScaleX;
            window.Height = pxH / dpi.DpiScaleY;
            window.Left = SystemParameters.VirtualScreenLeft - window.Width - 200;
            window.Top = 0;
        }
        // Opens a dialog or side panel of type T, waits until it is ready and has slid in, captures, closes it.
        void WithOpen<T>(Action open, string name, Func<T, bool>? ready = null) where T : Window
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            DateTime? readySince = null;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (_, _) =>
            {
                var dialog = Current.Windows.OfType<T>().FirstOrDefault(d => d.IsVisible);
                if (dialog == null) return;
                if (ready == null || ready(dialog)) readySince ??= DateTime.UtcNow;
                if ((readySince is { } since && DateTime.UtcNow - since > TimeSpan.FromSeconds(1.5)) || DateTime.UtcNow > deadline)
                {
                    timer.Stop();
                    // The player's own folders are not the picture's business.
                    foreach (var text in FindVisualChildren<System.Windows.Controls.TextBlock>(dialog).Where(t => t.Text.Contains(@":\")))
                        text.Visibility = Visibility.Hidden;
                    PumpDispatcher(TimeSpan.FromMilliseconds(300));
                    Shot(name);
                    if (!dialog.IsVisible) return;
                    if (dialog is ToolEditDialog tool) tool.DiscardEdits();
                    dialog.Close();
                }
            };
            timer.Start();
            open();
            timer.Stop();
            PumpDispatcher(TimeSpan.FromMilliseconds(900));
        }
        bool DetailsReady(GameDetailsDialog d) => d.DataContext is GameDetailsViewModel vm && vm.HasDetails && !vm.IsLoading;

        try
        {
            // Some tools on the Apps tab, for Fullscreen mode (in memory only).
            var tools = main.Tools.Tools.Select(t => t.Tool).ToList();
            foreach (var tool in tools.OrderBy(t => t.Name).Take(5)) tool.ShowInFullScreen = true;
            main.Tools.ReplaceToolsForCapture(tools);

            window.Show();
            Size();
            PumpDispatcher(TimeSpan.FromMilliseconds(800));

            // ---- Desktop mode: the Library ----
            main.CurrentSection = NavSection.Library;
            main.SettingsVM.LibraryViewMode = "Showcase";
            PumpDispatcher(TimeSpan.FromMilliseconds(1500));
            Shot("01-desktop-library-showcase.png");
            var game = main.Library.Showcase.Current ?? main.FilteredGames.Cast<GameCardViewModel>().First();
            WithOpen<GameDetailsDialog>(() => main.OpenGameDetails(game), "02-desktop-library-showcase-details.png", DetailsReady);
            main.SettingsVM.LibraryViewMode = "Poster Grid";
            PumpDispatcher(TimeSpan.FromMilliseconds(800));
            WithOpen<GameDetailsDialog>(() => main.OpenGameDetails(game), "03-desktop-game-details-dialog.png", DetailsReady);

            // ---- Desktop mode: Tools ----
            main.CurrentSection = NavSection.Tools;
            main.Tools.ViewMode = ToolCatalog.ViewShowcase;
            PumpDispatcher(TimeSpan.FromMilliseconds(1200));
            Shot("04-desktop-tools-showcase.png");
            if (main.Tools.Showcase.Current is { } toolCard)
            {
                WithOpen<ToolEditDialog>(() => main.Tools.OpenDetails(toolCard, main.Tools.Showcase), "05-desktop-tools-showcase-edit.png");
                main.Tools.ViewMode = ToolCatalog.ViewLargeIcons;
                PumpDispatcher(TimeSpan.FromMilliseconds(800));
                Shot("06-desktop-tools-large-icons.png");
                WithOpen<ToolEditDialog>(() => main.Tools.Edit(toolCard), "07-desktop-tool-edit-dialog.png");
            }

            // ---- Fullscreen mode ----
            main.CurrentSection = NavSection.Library;
            main.IsFullScreenLibrary = true;
            PumpDispatcher(TimeSpan.FromMilliseconds(800));
            Size();
            window.LibraryPage.FocusGames();
            CouchBarViewModel.Instance.NoteController(PadKind.Xbox);
            PumpDispatcher(TimeSpan.FromMilliseconds(1500));
            Shot("08-fullscreen-showcase.png");
            if (main.Library.Showcase.Current is { } couchGame)
                WithOpen<GameDetailsDialog>(() => main.OpenGameDetails(couchGame), "09-fullscreen-details.png", DetailsReady);
            if (main.Library.ShowAppsTab)
            {
                main.Library.SelectCategoryTab(LibraryViewModel.AppsTab);
                PumpDispatcher(TimeSpan.FromMilliseconds(500));
                window.LibraryPage.FocusGames();
                PumpDispatcher(TimeSpan.FromMilliseconds(800));
                Shot("10-fullscreen-apps.png");
                if (main.FullScreenToolShowcase.Current is { } app)
                    WithOpen<ToolEditDialog>(() => main.Tools.OpenDetails(app, main.FullScreenToolShowcase), "11-fullscreen-apps-edit.png");
                main.Library.SelectCategoryTab(LibraryConstants.AllCategory);
            }
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outDir, "beta-error.txt"), ex.ToString());
        }
        finally
        {
            main.IsFullScreenLibrary = false;
        }
        ExitApplication();
    }
}
#endif
