using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using TrayTrigger.Views;
using Xunit;

namespace TrayTrigger.Tests;

/// <summary>
/// What kept TrayTrigger busy and growing behind a game until 2.3.1: a spinner nobody could see, animating from startup
/// (about 7% of a processor core, all the time), and one shadow object holding every window that ever used it.
/// </summary>
public class LightWhilePlayingGuardTests
{
    /// <summary>An endless animation started by Loaded runs whether it can be seen or not, and keeps WPF drawing at the screen's refresh rate.</summary>
    [Fact]
    public void NoEndlessAnimation_StartsWithLoaded()
    {
        var offenders = Directory.GetFiles(SourceTree.Root, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => Regex.Matches(File.ReadAllText(f), @"<EventTrigger\b.*?</EventTrigger>", RegexOptions.Singleline)
                .Any(m => m.Value.Contains("Loaded") && m.Value.Contains("RepeatBehavior=\"Forever\"")))
            .Select(f => Path.GetRelativePath(SourceTree.Root, f))
            .ToList();
        Assert.True(offenders.Count == 0, "Start it on IsVisible and stop it with StopStoryboard, as SystemView's busy toast does. Found in:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void AFloatingSurface_IsLetGoOf_WhileTheAppRunsOn() => StartupSmokeTests.WithAppResources(resources =>
    {
        var surface = UseOnce(resources);
        // WPF's own layout and drawing queues hold a control for a moment after it goes.
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        for (int i = 0; i < 5 && surface.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.False(surface.IsAlive, "Something in the app's resources still holds a FloatingSurface that is no longer used, and its whole window with it.");
        GC.KeepAlive(resources);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference UseOnce(ResourceDictionary resources)
    {
        var surface = new FloatingSurface();
        var page = new Grid { Resources = new ResourceDictionary { MergedDictionaries = { resources } } };
        page.Children.Add(surface);
        page.Measure(new Size(200, 200));
        page.Arrange(new Rect(0, 0, 200, 200));
        // Its shadow, in the theme's colour, and in a new one as the theme changes.
        var shadow = (DropShadowEffect)((Border)((Grid)VisualTreeHelper.GetChild(surface, 0)).Children[0]).Effect;
        page.Resources["ColorFloatingShadow"] = Colors.Red;
        Assert.Equal(Colors.Red, shadow.Color);
        page.Children.Clear();
        page.UpdateLayout();
        page.Resources = new ResourceDictionary();
        return new WeakReference(surface);
    }
}
