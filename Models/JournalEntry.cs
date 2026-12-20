using System;
using System.Text.Json.Serialization;

namespace TrayTrigger.Models;

/// <summary>
/// One entry in a game's journal (Game Details › Notes): what happened, in the player's words, stamped with when it was
/// written and how long the game had been played by then. The note above the journal holds what stays true; the journal
/// holds what happened. Plain text, never written by TrayTrigger.
/// </summary>
public sealed class JournalEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Text { get; set; } = string.Empty;

    /// <summary>When it was written. Never changes, so the journal keeps its order when an entry is edited.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>When it was last changed after it was written; null when never edited.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? EditedUtc { get; set; }

    /// <summary>
    /// The game's played time when the entry was written, frozen then: "58.4h played". Null when nothing was recorded
    /// yet, or for an entry TrayTrigger made from an older note, whose time it never knew.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? PlayedMinutes { get; set; }

    /// <summary>Kept at the top of the journal and shown over the Notes tab. One entry per game at most.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsPinned { get; set; }
}
