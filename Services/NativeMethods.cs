using System;
using System.Runtime.InteropServices;

namespace TrayTrigger.Services;

/// <summary>
/// The Win32 calls several services share, declared once. A call one service alone makes stays beside it; so do
/// OpenProcess and PostMessage, whose declarations differ on purpose (a SafeProcessHandle or a raw handle, a signed
/// or unsigned wParam).
/// </summary>
internal static partial class NativeMethods
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(IntPtr handle);

    /// <summary>The window's thread id; <paramref name="processId"/> is its process.</summary>
    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(IntPtr window);
}
