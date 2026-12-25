using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace TrayTrigger.Services;

/// <summary>
/// Shared registry-access helpers for platform scanners. Extracted once GOG, EA, and Ubisoft
/// each had their own identical <c>OpenLocalMachine32</c> (see docs/adding-a-platform-integration.md).
/// </summary>
public static class RegistryHelper
{
    /// <summary>
    /// Opens HKLM under the 32-bit registry view - every platform integrated so far installs
    /// via a 32-bit installer, so its keys always live under WOW6432Node on 64-bit Windows;
    /// <see cref="RegistryView.Registry32"/> reads that view transparently without needing to
    /// hardcode "WOW6432Node" in any key path.
    /// </summary>
    public static RegistryKey OpenLocalMachine32() =>
        RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);

    /// <summary>
    /// One entry of a list other programs write to, such as Windows' installed apps. Null when it is gone, or closed to a
    /// normal user: that entry is passed over, and the list read to its end.
    /// </summary>
    public static RegistryKey? OpenEntry(RegistryKey list, string name)
    {
        try { return list.OpenSubKey(name); }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // Another program's entry, not one of the games looked for: nothing to say about it.
            return null;
        }
    }
}
