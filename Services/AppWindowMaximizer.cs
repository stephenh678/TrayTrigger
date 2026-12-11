using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// An app started from Fullscreen mode's Apps tab opens maximized: TrayTrigger watches for the app's window to come to
/// the front and maximizes it, for a program or a Store app alike. Only the app's own window counts (<see cref="IsTheApps"/>),
/// so a game, a launcher or another app that comes to the front meanwhile is left alone; and only one that can be
/// maximized (it has a maximize button), so a splash screen or a sign-in box is waited past and left as it is. An app
/// that shows no such window within <see cref="WaitFor"/> opens as it would anyway. The app's own full screen is left
/// to the app.
/// </summary>
public static partial class AppWindowMaximizer
{
    internal static readonly TimeSpan WaitFor = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Every = TimeSpan.FromMilliseconds(250);

    internal enum Step { Wait, Maximize, Done }

    /// <summary>What is known about the window in front, for <see cref="Decide"/>.</summary>
    internal readonly record struct WindowFacts(bool Exists, bool IsOurs, bool IsTheApp, bool IsVisible, bool IsMinimized,
        bool IsMaximized, bool HasCaption, bool HasMaximizeButton, bool IsToolWindow);

    /// <summary>What to do about the window in front: wait for another, maximize it, or stop (it is maximized already).</summary>
    internal static Step Decide(WindowFacts w)
    {
        if (!w.Exists || w.IsOurs || !w.IsTheApp || !w.IsVisible || w.IsMinimized || w.IsToolWindow) return Step.Wait;
        if (!w.HasCaption || !w.HasMaximizeButton) return Step.Wait;
        return w.IsMaximized ? Step.Done : Step.Maximize;
    }

    /// <summary>
    /// Whether a window's program (<paramref name="programPath"/>) is the tool's. For a program, one in the program's own
    /// folder: not below it, where a launcher keeps its games (Steam's steamapps). For a Store app, one from its package's
    /// folder, or the frame Windows draws a Store app's window in (ApplicationFrameHost).
    /// </summary>
    internal static bool IsTheApps(ToolEntry tool, string? programPath)
    {
        if (string.IsNullOrWhiteSpace(programPath)) return false;
        if (ToolCatalog.IsStoreApp(tool))
        {
            if (string.Equals(Path.GetFileName(programPath), "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return true;
            // ...\WindowsApps\Name_Version_Arch_ResourceId_PublisherId\...: the folder is named for the package.
            const string store = @"\WindowsApps\";
            int at = programPath.IndexOf(store, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return false;
            string rest = programPath[(at + store.Length)..];
            int slash = rest.IndexOf('\\');
            string package = slash < 0 ? rest : rest[..slash];
            string family = tool.AppId.Trim().Split('!')[0];
            return PackagedApps.IsVersionOf(package, family);
        }
        string? folder = Path.GetDirectoryName(tool.TargetPath?.Trim());
        return !string.IsNullOrEmpty(folder)
            && string.Equals(Path.GetDirectoryName(programPath), folder, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Watches for the app's window and maximizes it; gives up quietly after <see cref="WaitFor"/>.</summary>
    public static async Task MaximizeAppWindowAsync(ToolEntry tool)
    {
        var until = DateTime.UtcNow + WaitFor;
        while (DateTime.UtcNow < until)
        {
            IntPtr hwnd = GetForegroundWindow();
            switch (Decide(FactsOf(hwnd, tool)))
            {
                case Step.Maximize:
                    // Async: ShowWindow waits for the app's own thread, which is often still busy just after its window
                    // shows, and would hold TrayTrigger's up meanwhile. An elevated app may refuse it.
                    ShowWindowAsync(hwnd, SW_MAXIMIZE);
                    LoggingService.Info("Tools", $"'{tool.Name}' opened from Fullscreen mode: asked its window to maximize.");
                    return;
                case Step.Done:
                    LoggingService.Verbose("Tools", $"'{tool.Name}' opened from Fullscreen mode already maximized.");
                    return;
            }
            await Task.Delay(Every);
        }
        LoggingService.Info("Tools", $"'{tool.Name}' showed no window of its own that can be maximized within {WaitFor.TotalSeconds:0} seconds; left as it opened.");
    }

    private static WindowFacts FactsOf(IntPtr hwnd, ToolEntry tool)
    {
        if (hwnd == IntPtr.Zero) return default;
        GetWindowThreadProcessId(hwnd, out uint pid);
        bool ours = pid == (uint)Environment.ProcessId;
        long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        return new WindowFacts(
            Exists: true,
            IsOurs: ours,
            IsTheApp: !ours && pid != 0 && IsTheApps(tool, ProcessPathResolver.GetProcessPath((int)pid)),
            IsVisible: IsWindowVisible(hwnd),
            IsMinimized: IsIconic(hwnd),
            IsMaximized: IsZoomed(hwnd),
            HasCaption: (style & WS_CAPTION) == WS_CAPTION,
            HasMaximizeButton: (style & WS_MAXIMIZEBOX) != 0,
            IsToolWindow: (exStyle & WS_EX_TOOLWINDOW) != 0);
    }

    private const int SW_MAXIMIZE = 3;
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const long WS_CAPTION = 0x00C00000;
    private const long WS_MAXIMIZEBOX = 0x00010000;
    private const long WS_EX_TOOLWINDOW = 0x00000080;

    [LibraryImport("user32.dll")] private static partial IntPtr GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static partial IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindowVisible(IntPtr hWnd);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsIconic(IntPtr hWnd);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsZoomed(IntPtr hWnd);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool ShowWindowAsync(IntPtr hWnd, int cmd);
}
