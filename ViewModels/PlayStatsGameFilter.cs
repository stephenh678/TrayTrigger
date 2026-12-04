using System;
using System.Collections.Generic;
using System.Linq;

namespace TrayTrigger.ViewModels;

/// <summary>A game in Play Stats' filter: its id, its name, and its time in the period (empty for one not played in it).</summary>
public sealed record PlayStatsGameChoice(string GameId, string Name, string Detail);

/// <summary>
/// Play Stats' filter: the Library's filter flyout (<see cref="FilterFlyoutViewModel"/>), with the games as its options.
/// Ticking games narrows the page to them; nothing ticked is all games. The period's games come first with their time, then
/// the other games played. Nothing to save, and the line under the header says since when Play Stats has been counting.
/// </summary>
public sealed class PlayStatsGameFilter : FilterFlyoutViewModel
{
    private readonly Func<string> _countingSince;
    private string _signature = string.Empty;

    /// <param name="onChanged">The page works itself out again: a tick changed.</param>
    /// <param name="countingSince">The day Play Stats began counting, as the page shows it.</param>
    public PlayStatsGameFilter(Action onChanged, Func<string> countingSince) : base(onChanged, null, null)
    {
        _countingSince = countingSince;
    }

    public override string NounSingular => "game";
    public override string NounPlural => "games";
    public override bool CanSave => false;
    public override bool CanFind => true;

    public override string ResultSummary => _countingSince() is { Length: > 0 } since ? $"Counting since {since}" : string.Empty;

    public override string ActiveFilterSummary => Picked.Count switch
    {
        0 => "All games",
        1 => AllOptions.First(o => o.IsChecked).Label,
        var n => $"{n} games",
    };

    /// <summary>The ticked games' ids, in the flyout's order.</summary>
    public IReadOnlyList<string> Picked => ReachableOptions.Where(o => o.IsChecked).Select(o => o.Key).ToList();

    /// <summary>The ticked game's name, when one is ticked.</summary>
    public string? NameOf(string gameId) => AllOptions.FirstOrDefault(o => o.Key == gameId)?.Label;

    /// <summary>
    /// Puts the period's games in the flyout. Rebuilt only when the games or their times have changed, so a tick (which
    /// works the page out again) leaves the list, its scroll and its keyboard focus where they are. A ticked game that has
    /// gone from the list (removed, its sessions cleared) is let go.
    /// </summary>
    internal void SetGames(string playedTitle, IReadOnlyList<PlayStatsGameChoice> played, string otherTitle, IReadOnlyList<PlayStatsGameChoice> others)
    {
        string signature = playedTitle + "\n" + otherTitle + "\n" +
            string.Join("\n", played.Concat(others).Select(g => $"{g.GameId}\t{g.Name}\t{g.Detail}"));
        if (signature == _signature) return;
        _signature = signature;

        var keep = AllOptions.Where(o => o.IsChecked).Select(o => o.Key).ToHashSet(StringComparer.Ordinal);
        Groups.Clear();
        FilterGroup Group(string title, IEnumerable<PlayStatsGameChoice> games)
        {
            // A game's tick picks it rather than narrowing a list, so one game is enough for its group to show.
            var group = new FilterGroup(title, minimumOptions: 1);
            foreach (var g in games)
            {
                var option = new FilterOption(g.GameId, g.Name, _ => false, OnOptionChanged, detail: g.Detail.Length > 0 ? g.Detail : null);
                option.SetSilently(keep.Contains(g.GameId));
                group.Options.Add(option);
            }
            return group;
        }
        AddGroups(Group(playedTitle, played), Group(otherTitle, others));
        ApplyFind();
        NotifyActiveChanged();
    }

    /// <summary>Ticks exactly these games (none: all games), as a click on a poster or a legend name does.</summary>
    public void Pick(IEnumerable<string> gameIds) => SetTicks(gameIds, notify: true);

    /// <summary>Back to all games without working the page out again: the page does that itself.</summary>
    internal void Reset() => SetTicks([], notify: false);

    private void SetTicks(IEnumerable<string> gameIds, bool notify)
    {
        var wanted = gameIds.ToHashSet(StringComparer.Ordinal);
        bool changed = false;
        foreach (var option in AllOptions)
        {
            bool tick = wanted.Contains(option.Key);
            if (option.IsChecked == tick) continue;
            option.SetSilently(tick);
            changed = true;
        }
        if (!changed) return;
        if (notify) OnOptionChanged();
        else NotifyActiveChanged();
    }
}
