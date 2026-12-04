using System.Collections.Generic;

namespace TrayTrigger.ViewModels;

/// <summary>One search result in the match picker, source-agnostic: a stable id (Steam App ID or
/// RAWG id as a string), the title, and a one-line subtitle (year/platforms, or the App ID).</summary>
public sealed record MatchPickerHit(string Id, string Name, string Subtitle);

/// <summary>Outcome of one picker search: the hits, plus a message to show when there are none
/// (bad key, offline, nothing found).</summary>
public sealed record MatchPickerResult(List<MatchPickerHit> Hits, string? EmptyMessage);

/// <summary>Row wrapper: a hit plus whether it is the game's current match.</summary>
public sealed class MatchPickerItem
{
    public MatchPickerHit Hit { get; }
    public bool IsCurrent { get; }

    public MatchPickerItem(MatchPickerHit hit, bool isCurrent)
    {
        Hit = hit;
        IsCurrent = isCurrent;
    }
}
