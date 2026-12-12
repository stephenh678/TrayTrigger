using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

namespace TrayTrigger.Services;

/// <summary>
/// What TrayTrigger itself used while a game ran: its processor time, its memory (at the start, on average, at the
/// peak) and how much of that was game pictures, written to debug.log as one line when the game ends. For deciding
/// whether TrayTrigger needs to do less while games run; nothing changes because of it. A reading every 30 seconds
/// (one call each to Windows and the .NET runtime) is all it costs.
/// </summary>
public sealed class FootprintMeter : IDisposable
{
    internal static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(30);
    private const double MB = 1024 * 1024;

    private readonly object _gate = new();
    private readonly Dictionary<object, Session> _sessions = new();

    internal sealed class Session
    {
        public required string Name;
        public required DateTime StartedUtc;
        public required TimeSpan StartCpu;
        public required long StartWorkingSet;
        public required long StartPrivate;
        public required long PictureBytes;
        public required int Posters;
        public long PeakWorkingSet;
        public long PeakPrivate;
        public double WorkingSetSum;
        public int Samples;
        public TimeSpan LastCpu;
        public DateTime LastSampleUtc;
        public double PeakCpuPercent;
        public Timer? Timer;
        /// <summary>Set by <see cref="End"/>: a timer reading already under way is dropped.</summary>
        public bool Ended;
    }

    /// <summary>The game is running: the first reading, and one every 30 seconds until <see cref="End"/>.</summary>
    /// <param name="pictureBytes">The decoded posters' and icons' size, counted on the UI thread by the caller.</param>
    public void Start(object key, string gameName, long pictureBytes, int posters)
    {
        try
        {
            var (cpu, ws, priv) = Read();
            var s = new Session
            {
                Name = gameName, StartedUtc = DateTime.UtcNow, StartCpu = cpu, StartWorkingSet = ws, StartPrivate = priv,
                PictureBytes = pictureBytes, Posters = posters,
                PeakWorkingSet = ws, PeakPrivate = priv, WorkingSetSum = ws, Samples = 1, LastCpu = cpu, LastSampleUtc = DateTime.UtcNow,
            };
            s.Timer = new Timer(_ => Sample(s), null, SampleInterval, SampleInterval);
            lock (_gate)
            {
                if (_sessions.Remove(key, out var old)) old.Timer?.Dispose();
                _sessions[key] = s;
            }
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Footprint", ex, "taking the first reading");
        }
    }

    /// <summary>The game has ended: the last reading, and the line in the log.</summary>
    public void End(object key)
    {
        Session? s;
        lock (_gate)
        {
            if (!_sessions.Remove(key, out s)) return;
        }
        s.Timer?.Dispose();
        lock (_gate) s.Ended = true;
        try
        {
            Sample(s, final: true);
            var (cpu, ws, _) = Read();
            LoggingService.Info("Footprint", Describe(s, cpu, ws, DateTime.UtcNow));
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Footprint", ex, "writing the session's line");
        }
    }

    private void Sample(Session s, bool final = false)
    {
        try
        {
            var (cpu, ws, priv) = Read();
            var now = DateTime.UtcNow;
            lock (_gate)
            {
                if (s.Ended && !final) return;
                double wall = (now - s.LastSampleUtc).TotalSeconds;
                if (wall > 1)
                {
                    double percent = (cpu - s.LastCpu).TotalSeconds / wall * 100;
                    if (percent > s.PeakCpuPercent) s.PeakCpuPercent = percent;
                }
                s.LastCpu = cpu;
                s.LastSampleUtc = now;
                s.PeakWorkingSet = Math.Max(s.PeakWorkingSet, ws);
                s.PeakPrivate = Math.Max(s.PeakPrivate, priv);
                s.WorkingSetSum += ws;
                s.Samples++;
            }
        }
        catch (Exception ex)
        {
            LoggingService.Swallowed("Footprint", ex, "taking a reading");
        }
    }

    private static (TimeSpan Cpu, long WorkingSet, long Private) Read()
    {
        using var me = Process.GetCurrentProcess();
        return (me.TotalProcessorTime, me.WorkingSet64, me.PrivateMemorySize64);
    }

    /// <summary>The log line. Processor use is as a share of one core, as Task Manager's per-process column is not.</summary>
    internal static string Describe(Session s, TimeSpan endCpu, long endWorkingSet, DateTime endUtc)
    {
        var length = endUtc - s.StartedUtc;
        double cpuSeconds = (endCpu - s.StartCpu).TotalSeconds;
        double avgCpu = length.TotalSeconds > 0 ? cpuSeconds / length.TotalSeconds * 100 : 0;
        var c = CultureInfo.InvariantCulture;
        return string.Format(c,
            "'{0}' ran {1}: TrayTrigger used {2:0.0} s of processor time ({3:0.00}% of one core on average, {4:0.0}% at most over 30 s). " +
            "Memory in RAM {5:0} MB at the start, {6:0} MB on average, {7:0} MB at most, {8:0} MB at the end; committed {9:0} MB at the start, {10:0} MB at most. " +
            "Game pictures held: {11} posters, {12:0} MB with the icons. {13} cores, {14:0} MB managed heap.",
            s.Name, string.Format(c, "{0}h{1:00}m", (int)length.TotalHours, length.Minutes), cpuSeconds, avgCpu, s.PeakCpuPercent,
            s.StartWorkingSet / MB, s.WorkingSetSum / s.Samples / MB, s.PeakWorkingSet / MB, endWorkingSet / MB,
            s.StartPrivate / MB, s.PeakPrivate / MB,
            s.Posters, s.PictureBytes / MB, Environment.ProcessorCount, GC.GetTotalMemory(false) / MB);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var s in _sessions.Values) s.Timer?.Dispose();
            _sessions.Clear();
        }
    }
}
