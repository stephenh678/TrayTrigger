using System;
using System.Collections.Generic;

namespace TrayTrigger.Models;

/// <summary>
/// One time a game TrayTrigger launched was played: when, for how long. The record Play Stats is built
/// from (see <see cref="Services.PlaySessionLog"/>). The name is kept as well, so a game taken out of
/// the library still counts under its own name.
/// </summary>
public class PlaySession
{
    public string GameId { get; set; } = string.Empty;
    public string GameName { get; set; } = string.Empty;
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    /// <summary>The time played, as added to the game's playtime: a suspended stretch doesn't count, so this can be less than End - Start.</summary>
    public long Minutes { get; set; }
}

/// <summary>playsessions.json: every recorded session, and when recording began.</summary>
public class PlaySessionLogFile
{
    /// <summary>When the first session was recorded; Play Stats says it counts from then.</summary>
    public DateTime? TrackingSinceUtc { get; set; }
    /// <summary>Set once the plays Activity &amp; History still held have been added (2.1.0's one-time fill), so it runs once per file.</summary>
    public bool AddedFromActivity { get; set; }
    public List<PlaySession> Sessions { get; set; } = new();
}
