using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace TrayTrigger.Services;

/// <summary>What a controller press did, for its sound.</summary>
public enum PadSound
{
    /// <summary>On to another game, button or tab.</summary>
    Move,
    /// <summary>Opened, pressed or started something.</summary>
    Select,
    /// <summary>Closed something or went back.</summary>
    Back,
}

/// <summary>
/// The three sounds of a controller (Views.GamepadNavigator says when): Google's Material sounds,
/// under their own file names (Assets/ThirdParty/material-sounds, CC BY 4.0). One plays at a time, a new one in place of
/// the last, through Windows' own PlaySound, so the volume is the one Windows' mixer has for TrayTrigger.
/// </summary>
public static partial class ControllerSounds
{
    internal static string FileOf(PadSound sound) => sound switch
    {
        PadSound.Select => "navigation_forward-selection-minimal.wav",
        PadSound.Back => "navigation_backward-selection-minimal.wav",
        _ => "navigation_hover-tap.wav",
    };

    // Loaded on the first press. Pinned for good: PlaySound reads the memory after it has returned.
    private static readonly Lazy<byte[][]> Loaded = new(() => Enum.GetValues<PadSound>().Select(Load).ToArray());
    private static readonly Lock Gate = new();
    private static int _next = -1;

    internal static byte[] Load(PadSound sound)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ControllerSound/" + FileOf(sound))
            ?? throw new InvalidOperationException($"{FileOf(sound)} is missing from TrayTrigger.");
        var bytes = GC.AllocateUninitializedArray<byte>((int)stream.Length, pinned: true);
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Plays it off the UI thread (opening the sound device can take a moment). Presses that come in faster play the newest only.</summary>
    public static void Play(PadSound sound)
    {
        Volatile.Write(ref _next, (int)sound);
        ThreadPool.QueueUserWorkItem(static _ =>
        {
            try
            {
                lock (Gate)
                {
                    int next = Interlocked.Exchange(ref _next, -1);
                    if (next >= 0) PlayNow((PadSound)next);
                }
            }
            catch (Exception ex)
            {
                LoggingService.Info("Controller", $"Sound failed: {ex.Message}");
            }
        });
    }

    /// <summary>Starts it and returns. False with no sound device: nothing to hear, and nothing to say about it.</summary>
    internal static bool PlayNow(PadSound sound) =>
        PlaySound(Marshal.UnsafeAddrOfPinnedArrayElement(Loaded.Value[(int)sound], 0), IntPtr.Zero, SndAsync | SndMemory | SndNoDefault);

    private const uint SndAsync = 0x1, SndNoDefault = 0x2, SndMemory = 0x4;

    [LibraryImport("winmm.dll", EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PlaySound(IntPtr sound, IntPtr module, uint flags);
}
