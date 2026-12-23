using System;
using Microsoft.Win32;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// The two shader cache tweaks. Both are about the same stutter: a game compiles a shader the first
/// time it needs it and caches the result, and anything that empties the cache brings the
/// compiling - and the hitches of a first run - back.
/// </summary>
public partial class SystemTweaksService
{
    /// <summary>Replaceable for tests, which have no NVIDIA driver to talk to.</summary>
    internal NvidiaShaderCacheService NvShaderCache { get; init; } = new();

    private const string DxShaderCacheHandlerKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\D3D Shader Cache";
    private const string AutorunValue = "Autorun";

    /// <summary>Windows ships the handler with Autorun=1: automatic cleanups may empty it.</summary>
    private const int DxShaderCacheAutorunDefault = 1;

    private SystemTweakItem BuildNvShaderCacheTweak()
    {
        var state = NvShaderCache.Read();
        return new SystemTweakItem
        {
            Id = "nv_shader_cache",
            Name = "NVIDIA Shader Cache: Unlimited",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Lets the NVIDIA driver keep every game's compiled shaders, instead of deleting the oldest when the cache reaches its size limit.",
            IsOptimal = state.IsUnlimited,
            RequiresAdmin = false,
            RequiresReboot = false,
            IsAvailable = state.IsAvailable,
            UnavailableReason = state.IsAvailable ? ""
                : state.Error != null ? $"The NVIDIA driver's settings couldn't be read: {state.Error}"
                : "Needs an NVIDIA GPU and driver. AMD and Intel drivers manage their own shader caches."
        };
    }

    private SystemTweakItem BuildDxShaderCacheTweak()
    {
        bool present = DxShaderCacheHandlerPresent();
        bool kept = CheckDxShaderCacheKept();
        return new SystemTweakItem
        {
            Id = "dx_shader_cache",
            Name = "Keep the DirectX Shader Cache",
            Category = TweakCategory.InputAndDisplay,
            ShortDescription = "Stops Windows' automatic cleanups, such as Storage Sense, from deleting the DirectX shader cache.",
            IsOptimal = kept,
            RequiresAdmin = true,
            RequiresReboot = false,
            IsAvailable = present,
            UnavailableReason = present ? "" : "This copy of Windows has no DirectX Shader Cache cleanup handler, so there is nothing that deletes the cache automatically."
        };
    }

    // --- NVIDIA ---

    private bool CheckNvShaderCacheUnlimited() => NvShaderCache.Read().IsUnlimited;

    private bool SetNvShaderCacheUnlimited(bool unlimited)
    {
        if (unlimited)
        {
            bool applied = NvShaderCache.Apply(out string? prior, out string? error);
            // Recorded whenever the driver saved the write, even if the check afterwards failed: the
            // size may be Unlimited now, and Put Back needs to know what it was.
            if (prior != null) CapturePrior("nv_shader_cache", prior);
            if (!applied) LoggingService.Warn("SystemTweaks", $"Setting the NVIDIA shader cache to Unlimited failed: {error}");
            return applied;
        }

        // Peek, then take only once it worked: a failed restore must keep the record for the next try.
        if (!NvShaderCache.Restore(PeekPrior("nv_shader_cache"), out string? restoreError))
        {
            LoggingService.Warn("SystemTweaks", $"Putting the NVIDIA shader cache size back failed: {restoreError}");
            return false;
        }
        TakePrior("nv_shader_cache");
        return true;
    }

    // --- DirectX ---

    private static bool DxShaderCacheHandlerPresent()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(DxShaderCacheHandlerKey);
            return key != null;
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex, "looking for the DirectX Shader Cache cleanup handler"); return false; }
    }

    private static int? ReadDxShaderCacheAutorun()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(DxShaderCacheHandlerKey);
            return key?.GetValue(AutorunValue) is int i ? i : null;
        }
        catch (Exception ex) { LoggingService.Swallowed("SystemTweaks", ex, "reading the DirectX Shader Cache cleanup setting"); return null; }
    }

    private static bool CheckDxShaderCacheKept() => ReadDxShaderCacheAutorun() == 0;

    /// <summary>Records what the handler had, once, before the first write.</summary>
    private void CaptureDxShaderCachePrior() =>
        CapturePrior("dx_shader_cache", ReadDxShaderCacheAutorun()?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "absent");

    private bool SetDxShaderCacheKept(bool keep)
    {
        if (keep)
        {
            CaptureDxShaderCachePrior();
            return SetHklmDword(DxShaderCacheHandlerKey, AutorunValue, 0);
        }
        if (!ApplyHklmEntries([RestoreDxShaderCacheEntry()])) return false;
        TakePrior("dx_shader_cache");
        return true;
    }

    /// <summary>
    /// The value found first; absent stays absent, and with no record, Windows' own 1. Only reads
    /// the record: the caller forgets it once the write has worked, so a cancelled administrator
    /// prompt leaves it for the next try.
    /// </summary>
    private RegFileEntry RestoreDxShaderCacheEntry()
    {
        string? prior = PeekPrior("dx_shader_cache");
        if (prior == "absent") return new RegFileEntry(DxShaderCacheHandlerKey, AutorunValue, null, RegistryValueKind.None, Delete: true);
        int value = int.TryParse(prior, out int p) ? p : DxShaderCacheAutorunDefault;
        return new RegFileEntry(DxShaderCacheHandlerKey, AutorunValue, value, RegistryValueKind.DWord, Delete: false);
    }
}
