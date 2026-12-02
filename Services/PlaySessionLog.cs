using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

/// <summary>
/// The sessions behind Play Stats, kept in playsessions.json beside games.json. A session is written
/// where its minutes are added to the game's playtime (ProcessLauncherService), so the two always
/// agree. Local only, nothing is sent anywhere; it goes in a backup with the library.
/// </summary>
public sealed class PlaySessionLog
{
    public const string FileName = "playsessions.json";

    /// <summary>The app's instance, set at startup. Null in tests and before startup, when <see cref="Add"/> does nothing.</summary>
    public static PlaySessionLog? Current { get; set; }

    /// <summary>Records on <see cref="Current"/>, if there is one. Never throws.</summary>
    public static void Add(GameEntry game, DateTime startUtc, DateTime endUtc, long minutes)
    {
        try { Current?.Record(game.Id, game.Name, startUtc, endUtc, minutes); }
        catch (Exception ex) { LoggingService.Swallowed("PlayStats", ex, "recording a play session"); }
    }

    private readonly string _path;
    private readonly bool _readOnly;
    private readonly Func<DateTime> _utcNow;
    private readonly Lock _lock = new();
    private readonly List<PlaySession> _sessions = new();
    private DateTime? _trackingSinceUtc;
    /// <summary>The file is there but couldn't be read, or a damaged one couldn't be kept aside: this run writes nothing over it.</summary>
    private bool _saveBlocked;
    private bool _addedFromActivity;

    /// <summary>A session was recorded. Any thread.</summary>
    public event Action? Changed;

    /// <param name="readOnly">For a capture or test run: reads the file, records in memory, writes nothing.</param>
    public PlaySessionLog(string baseDirectory, bool readOnly = false, Func<DateTime>? utcNow = null)
    {
        _path = Path.Combine(baseDirectory, FileName);
        _readOnly = readOnly;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        Load();
    }

    public IReadOnlyList<PlaySession> Sessions
    {
        get { lock (_lock) return _sessions.ToList(); }
    }

    /// <summary>When recording began; null until the first session.</summary>
    public DateTime? TrackingSinceUtc
    {
        get { lock (_lock) return _trackingSinceUtc; }
    }

    public void Record(string gameId, string gameName, DateTime startUtc, DateTime endUtc, long minutes)
    {
        if (minutes <= 0) return;
        if (endUtc == default) endUtc = _utcNow();
        // The shutdown path can lack a start; the session is placed back from its end.
        if (startUtc == default || startUtc > endUtc) startUtc = endUtc.AddMinutes(-minutes);
        lock (_lock)
        {
            _trackingSinceUtc ??= startUtc;
            if (startUtc < _trackingSinceUtc) _trackingSinceUtc = startUtc;
            _sessions.Add(new PlaySession { GameId = gameId, GameName = gameName, StartUtc = startUtc, EndUtc = endUtc, Minutes = minutes });
            SaveLocked();
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// 2.1.0's one-time fill: the plays Activity &amp; History still holds (its Played rows, kept for its Keep window) are
    /// added as sessions, so Play Stats starts with them rather than empty. Runs once per file; a play Play Stats
    /// recorded itself isn't added a second time. Returns how many were added.
    /// </summary>
    public int AddFromActivityOnce(IEnumerable<ActivityEntry> entries)
    {
        int added = 0;
        lock (_lock)
        {
            // Not while the file couldn't be read: it runs the next time instead.
            if (_addedFromActivity || _readOnly || _saveBlocked) return 0;
            foreach (var entry in entries)
            {
                if (FromPlayedRow(entry) is not { } session) continue;
                // Play Stats writes its own a moment before the row at a game's exit.
                if (_sessions.Any(s => s.GameId == session.GameId && Math.Abs((s.EndUtc - session.EndUtc).TotalMinutes) < 2)) continue;
                _sessions.Add(session);
                added++;
                if (_trackingSinceUtc == null || session.StartUtc < _trackingSinceUtc) _trackingSinceUtc = session.StartUtc;
            }
            _addedFromActivity = true;
            SaveLocked();
        }
        LoggingService.Info("PlayStats", $"Added {added} play session(s) from Activity & History.");
        if (added > 0) Changed?.Invoke();
        return added;
    }

    /// <summary>"Played Hades II · 1h 20m", and " · still running when TrayTrigger closed" after it for a play cut short by exit.</summary>
    private static readonly Regex PlayedText = new(@"^Played (?<name>.+) · (?:(?<h>\d+)h(?: (?<m>\d+)m)?|(?<m>\d+)m)(?: · .*)?$", RegexOptions.CultureInvariant);
    /// <summary>The detail's first line: "Played: from 21:40 to 23:55 · ...", the clock time it started.</summary>
    private static readonly Regex PlayedFrom = new(@"^Played: from (?<from>\d{2}:\d{2}) to ", RegexOptions.CultureInvariant);

    /// <summary>The session behind an Activity &amp; History Played row (ProcessLauncherService.DescribePlaySession), or null for any other row.</summary>
    internal static PlaySession? FromPlayedRow(ActivityEntry entry)
    {
        const string prefix = "played|";
        if (!entry.GroupKey.StartsWith(prefix, StringComparison.Ordinal) || entry.GroupKey.Length == prefix.Length) return null;
        var m = PlayedText.Match(entry.Text);
        if (!m.Success) return null;
        long minutes = (m.Groups["h"].Success ? long.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture) * 60 : 0)
                     + (m.Groups["m"].Success ? long.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : 0);
        if (minutes <= 0) return null;

        var end = DateTime.SpecifyKind(entry.TimeUtc, DateTimeKind.Utc);
        var start = end.AddMinutes(-minutes);
        // The clock time it started includes any time suspended, so it can be earlier than end minus the time played.
        if (entry.Detail != null && PlayedFrom.Match(entry.Detail) is { Success: true } from &&
            TimeSpan.TryParseExact(from.Groups["from"].Value, @"hh\:mm", CultureInfo.InvariantCulture, out var at))
        {
            var endLocal = end.ToLocalTime();
            var startLocal = endLocal.Date + at;
            if (startLocal > endLocal) startLocal = startLocal.AddDays(-1);
            var fromUtc = startLocal.ToUniversalTime();
            if (fromUtc < start) start = fromUtc;
        }
        return new PlaySession
        {
            GameId = entry.GroupKey[prefix.Length..],
            GameName = string.IsNullOrWhiteSpace(entry.Subject) ? m.Groups["name"].Value : entry.Subject,
            StartUtc = start,
            EndUtc = end,
            Minutes = minutes,
        };
    }

    private void Load()
    {
        string text;
        try
        {
            if (!File.Exists(_path)) return;
            text = File.ReadAllText(_path);
        }
        catch (Exception ex)
        {
            // There but not read (held open by another program, no access): not damaged, so nothing is written over it
            // this run. The sessions of this run are kept in memory only, and the next start reads the file again.
            _saveBlocked = true;
            LoggingService.Warn("PlayStats", $"Could not read {_path}; play stats from this run won't be saved: {ex.Message}");
            return;
        }

        try
        {
            var file = JsonSerializer.Deserialize(text, AppJsonContext.Default.PlaySessionLogFile);
            if (file == null) return;
            lock (_lock)
            {
                _trackingSinceUtc = file.TrackingSinceUtc;
                _addedFromActivity = file.AddedFromActivity;
                _sessions.AddRange(file.Sessions.Where(s => s.Minutes > 0 && !string.IsNullOrEmpty(s.GameId)));
                if (_trackingSinceUtc == null && _sessions.Count > 0) _trackingSinceUtc = _sessions.Min(s => s.StartUtc);
            }
        }
        catch (Exception ex)
        {
            // A damaged file costs only the stats; the next session starts a new one, once the bad copy is kept beside it.
            LoggingService.Warn("PlayStats", $"Could not read {_path}, starting new play stats: {ex.Message}");
            lock (_lock)
            {
                _sessions.Clear();
                _trackingSinceUtc = null;
            }
            try { File.Copy(_path, _path + ".unreadable", overwrite: true); }
            catch (Exception copyEx)
            {
                // Without the copy, writing would lose the only one.
                _saveBlocked = true;
                LoggingService.Swallowed("PlayStats", copyEx, "keeping the unreadable play stats file");
            }
        }
    }

    private void SaveLocked()
    {
        if (_readOnly || _saveBlocked) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var file = new PlaySessionLogFile { TrackingSinceUtc = _trackingSinceUtc, AddedFromActivity = _addedFromActivity, Sessions = _sessions.OrderBy(s => s.StartUtc).ToList() };
            string temp = _path + ".tmp";
            StorageService.WriteAllTextDurable(temp, JsonSerializer.Serialize(file, AppJsonContext.Default.PlaySessionLogFile));
            StorageService.SafeReplaceFile(temp, _path);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("PlayStats", $"Could not save {_path}: {ex.Message}");
        }
    }
}
