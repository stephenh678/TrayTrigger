using System;
using System.Collections.Concurrent;
using System.Windows;

namespace TrayTrigger.Services;

/// <summary>
/// Finds a named resource from one of the app's design files in <c>Resources/</c> (Colors.xaml,
/// Typography.xaml, Shapes.xaml). The one place that knows how to read them in code, shared by
/// <see cref="AppPalette"/>, <see cref="AppTypography"/> and <see cref="AppShapes"/>.
///
/// <para>The running app answers from its own resources. In the unit tests, which have no App.xaml, the file is
/// loaded on its own, once, so the answer is the same either way.</para>
/// </summary>
internal static class AppResources
{
    private static readonly ConcurrentDictionary<string, ResourceDictionary> Standalone = new();

    /// <summary>The resource with this key, looked up in the running app first and in <paramref name="file"/> if that has none.</summary>
    internal static object? Find(string key, string file)
    {
        if (Application.Current?.TryFindResource(key) is not { } found) return FindStandalone(key, file);
        FreezeIfAble(found);
        return found;
    }

    /// <summary>
    /// The unit tests' copy of the file, read one thread at a time. A ResourceDictionary builds each entry the first time
    /// it's asked for and isn't safe to read from two threads at once: tests running side by side asking for chart
    /// colours sometimes threw. The entry is frozen before the lock is let go, so no other thread is ever handed one that
    /// still belongs to this thread. The running app never comes here.
    /// </summary>
    private static object? FindStandalone(string key, string file)
    {
        var dictionary = Standalone.GetOrAdd(file, Load);
        lock (dictionary)
        {
            var found = dictionary[key];
            FreezeIfAble(found);
            return found;
        }
    }

    /// <summary>
    /// A brush read from a resource file belongs to the thread that first asked for it until it is frozen, and a second
    /// thread reading its Color then throws. Nothing here changes a palette brush.
    /// </summary>
    private static void FreezeIfAble(object? found)
    {
        if (found is Freezable { IsFrozen: false, CanFreeze: true } freezable) freezable.Freeze();
    }

    /// <summary>A new copy of the file, not the shared one: the theme code reads it to learn the built-in colors and must not see a swapped theme.</summary>
    internal static ResourceDictionary LoadFresh(string file) => Load(file);

    private static ResourceDictionary Load(string file)
    {
        // A pack:// URI only parses once WPF has registered the pack scheme and the application's resources,
        // which Application's static constructor does. The running app has long since run it; a unit test that
        // reaches here before anything touched Application (ThemeCatalog.DarkPalette() on its own, say) has
        // not, and the URI fails as "Invalid port specified". Running it here makes the load not depend on
        // which test ran first.
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Application).TypeHandle);
        return new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/TrayTrigger;component/Resources/{file}", UriKind.Absolute)
        };
    }
}
