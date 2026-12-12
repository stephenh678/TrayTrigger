#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using TrayTrigger.Services;
using TrayTrigger.ViewModels;
using TrayTrigger.Views;

namespace TrayTrigger;

/// <summary>
/// --test-panel-corners &lt;out-dir&gt;: Game Details and Edit Tool as side panels, in Desktop and Fullscreen mode, copied
/// off the screen: the panel's window is cut to shape by Windows, which a picture drawn from the window doesn't show.
/// A picture of each, and corners.txt with where the panel is in it, in pixels. It covers the screen for about 15 seconds.
/// </summary>
public partial class App
{
    private void RunPanelCornersCheck(string outDir)
    {
        _skipSettingsSaveOnExit = true;
        Directory.CreateDirectory(outDir);
        var window = _mainWindow!;
        var main = _mainViewModel!;
        var found = new List<string>();
        // Picking a view saves it: both are put back below.
        string libraryView = main.SettingsVM.LibraryViewMode, toolsView = main.Tools.ViewMode;
        void Check<T>(string name, Action open) where T : Window
        {
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (Current.Windows.OfType<T>().FirstOrDefault(d => d.IsVisible) is not { } panel) return;
                CaptureScreen(window, Path.Combine(outDir, name + ".png"));
                double scale = VisualTreeHelper.GetDpi(panel).DpiScaleX;
                Point at = panel.PointToScreen(new Point(0, 0)), origin = window.PointToScreen(new Point(0, 0));
                found.Add(FormattableString.Invariant($"{name} {at.X - origin.X:0} {at.Y - origin.Y:0} {panel.ActualWidth * scale:0} {panel.ActualHeight * scale:0} {scale}"));
                if (panel is ToolEditDialog tool) tool.DiscardEdits();
                panel.Close();
            };
            timer.Start();
            open();
            timer.Stop();
            PumpDispatcher(TimeSpan.FromMilliseconds(700));
        }
        try
        {
            var tools = main.Tools.Tools.Select(t => t.Tool).ToList();
            foreach (var tool in tools.Take(5)) tool.ShowInFullScreen = true; // in memory only
            main.Tools.ReplaceToolsForCapture(tools);
            window.Topmost = true;
            window.WindowState = WindowState.Normal;
            window.Width = 1500;
            window.Height = 900;
            window.Show();
            window.Activate();
            foreach (bool fullScreen in new[] { false, true })
            {
                string mode = fullScreen ? "fullscreen" : "desktop";
                main.CurrentSection = NavSection.Library;
                main.SettingsVM.LibraryViewMode = "Showcase";
                main.IsFullScreenLibrary = fullScreen;
                PumpDispatcher(TimeSpan.FromMilliseconds(1200));
                if (main.Library.Showcase.Current is { } game) Check<GameDetailsDialog>(mode + "-game", () => main.OpenGameDetails(game));
                if (!fullScreen)
                {
                    main.CurrentSection = NavSection.Tools;
                    main.Tools.ViewMode = ToolCatalog.ViewShowcase;
                }
                else main.Library.SelectCategoryTab(LibraryViewModel.AppsTab);
                PumpDispatcher(TimeSpan.FromMilliseconds(1000));
                var strip = fullScreen ? main.FullScreenToolShowcase : main.Tools.Showcase;
                if (strip.Current is { } app) Check<ToolEditDialog>(mode + "-tool", () => main.Tools.OpenDetails(app, strip));
            }
        }
        catch (Exception ex)
        {
            found.Add("FAILED: " + ex);
        }
        finally
        {
            File.WriteAllLines(Path.Combine(outDir, "corners.txt"), found);
            main.IsFullScreenLibrary = false;
            main.SettingsVM.LibraryViewMode = libraryView;
            main.Tools.ViewMode = toolsView;
        }
        ExitApplication();
    }
}
#endif
