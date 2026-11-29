using System;
using System.Collections.Generic;
using System.Linq;

namespace TrayTrigger.ViewModels;

/// <summary>
/// A list's column widths, shared by its header and every row, resized as in File Explorer: dragging the handle on a
/// column's right edge moves that edge, and the columns after it move with it. The first column (<see cref="Title"/>,
/// the name) fills the row until the first drag, then keeps its width; the icon and Actions columns are fixed, and
/// Actions stays at the right end with any spare room before it. The Library's Details List
/// (<see cref="DetailsListColumns"/>) and the Tools page's List view (<see cref="ToolListColumns"/>) each have one,
/// with their own columns and saved widths, so the two lists size the same way.
/// The name column is a star column capped at its width, with no minimum of its own, so a window too narrow for every
/// width shrinks the name before Actions could go off the edge. A column with no saved width, or one outside its
/// limits, is at its default.
/// </summary>
public abstract class ListColumnWidths : ViewModelBase
{
    /// <summary>The name column: Game Title, or Tool.</summary>
    public const string Title = "Title";

    /// <summary>
    /// Past any column's content, as File Explorer has no cap: a drag is limited by the room there is (the spare
    /// space, then the columns after it), not by a number. It only keeps a saved width from being absurd.
    /// </summary>
    public const double MaxWidth = 2000;
    public const double TitleMinWidth = 150;
    /// <summary>Well past any screen: the name's width is only limited by the room the window has.</summary>
    public const double TitleMaxDragWidth = 10000;

    private readonly IReadOnlyDictionary<string, (double Default, double Min)> _limits;
    private readonly IReadOnlyList<string> _order;
    private readonly Dictionary<string, double> _widths;
    private double _titleWidth = double.PositiveInfinity;
    private Action<Dictionary<string, double>>? _save;
    private bool _changedSinceSave;

    /// <param name="limits">Each sized column's default and smallest width (not the name column).</param>
    /// <param name="order">The sizable columns from left to right, the name column first.</param>
    protected ListColumnWidths(IReadOnlyDictionary<string, (double Default, double Min)> limits, IReadOnlyList<string> order)
    {
        _limits = limits;
        _order = order;
        _widths = limits.ToDictionary(p => p.Key, p => p.Value.Default);
    }

    /// <summary>The sizable columns from left to right, the name column first.</summary>
    public IReadOnlyList<string> Columns => _order;

    /// <summary>The name column's width once set by a drag; infinite while it fills the row.</summary>
    public double TitleMaxWidth => _titleWidth;
    public bool IsTitleFilling => double.IsPositiveInfinity(_titleWidth);

    public double Width(string column) => column == Title ? _titleWidth : _widths.TryGetValue(column, out double w) ? w : 0;

    /// <summary>Takes the saved widths (any missing or out of range is the default) and how to save a change.</summary>
    public void Attach(IReadOnlyDictionary<string, double>? saved, Action<Dictionary<string, double>> save)
    {
        _save = save;
        foreach (var (column, limits) in _limits)
            _widths[column] = saved != null && saved.TryGetValue(column, out double w) && w >= limits.Min && w <= MaxWidth ? w : limits.Default;
        _titleWidth = saved != null && saved.TryGetValue(Title, out double t) && t >= TitleMinWidth && t <= TitleMaxDragWidth ? t : double.PositiveInfinity;
        NotifyAll();
    }

    /// <summary>
    /// A drag on <paramref name="column"/>'s handle moved the mouse <paramref name="change"/> from that column's right
    /// edge, and the edge follows it: narrowing gives the room to the spare space before Actions (the columns after
    /// it slide left); widening takes the spare space first (they slide right), then width from the columns after it,
    /// the nearest first, each down to its minimum, never from a column before it. <paramref name="titleShown"/> and
    /// <paramref name="spare"/> are the name column's and the spare space's widths on screen now; <paramref name="isShown"/>
    /// says whether a column is on screen (some leave a narrow window). The first drag fixes the name column at its
    /// width. Not saved until <see cref="Save"/>, so a drag writes settings once.
    /// </summary>
    public void Resize(string column, double change, double titleShown, double spare, Func<string, bool> isShown)
    {
        if (IsTitleFilling && titleShown > 0)
        {
            // In the range Attach takes back, so the widths left on screen are the ones the next start opens with.
            _titleWidth = Math.Clamp(Math.Round(titleShown), TitleMinWidth, TitleMaxDragWidth);
            _changedSinceSave = true;
            OnPropertyChanged(nameof(TitleMaxWidth));
        }
        // The name's width on screen, not its cap: a narrow window can show less than the cap.
        double current = column == Title ? Math.Min(_titleWidth, Math.Round(titleShown)) : Width(column);
        double min = column == Title ? TitleMinWidth : _limits.TryGetValue(column, out var l) ? l.Min : 0;
        double max = column == Title ? TitleMaxDragWidth : MaxWidth;
        if (min == 0) return;

        double target = Math.Clamp(Math.Round(current + change), min, max);
        double grow = target - current;
        if (grow > 0)
        {
            double needed = grow - Math.Max(0, Math.Floor(spare));
            foreach (string after in _order.SkipWhile(c => c != column).Skip(1).Where(isShown))
            {
                if (needed <= 0) break;
                double give = Math.Min(needed, _widths[after] - _limits[after].Min);
                if (give <= 0) continue;
                _widths[after] -= give;
                _changedSinceSave = true;
                needed -= give;
                Notify(after);
            }
            if (needed > 0) target -= needed;
        }
        if (target == current && column != Title) return;
        if (column == Title)
        {
            if (target == _titleWidth) return;
            _titleWidth = target;
            OnPropertyChanged(nameof(TitleMaxWidth));
        }
        else
        {
            _widths[column] = target;
            Notify(column);
        }
        _changedSinceSave = true;
    }

    /// <summary>Puts one column, or every column when <paramref name="column"/> is null, back to its default, and saves.
    /// The name column's default is filling the row again.</summary>
    public void Reset(string? column = null)
    {
        foreach (var (key, limits) in _limits)
            if (column == null || column == key) _widths[key] = limits.Default;
        if (column == null || column == Title) _titleWidth = double.PositiveInfinity;
        NotifyAll();
        Save();
    }

    /// <summary>
    /// Sets columns to the widths given (Size Column to Fit, Size All Columns to Fit), each kept within its limits, and saves.
    /// The name column is fixed at its width, as after a drag.
    /// </summary>
    public void SetWidths(IReadOnlyDictionary<string, double> widths)
    {
        foreach (var (column, width) in widths)
        {
            if (column == Title) _titleWidth = Math.Clamp(Math.Round(width), TitleMinWidth, TitleMaxDragWidth);
            else if (_limits.TryGetValue(column, out var limits)) _widths[column] = Math.Clamp(Math.Round(width), limits.Min, MaxWidth);
        }
        NotifyAll();
        Save();
    }

    public void Save()
    {
        _changedSinceSave = false;
        _save?.Invoke(Saved());
    }

    /// <summary>Saves when a drag changed a width; a plain click on a handle writes nothing.</summary>
    public void SaveIfChanged()
    {
        if (_changedSinceSave) Save();
    }

    /// <summary>Only the widths moved from their default, so a later default change still reaches the rest.</summary>
    internal Dictionary<string, double> Saved()
    {
        var saved = _widths.Where(p => Math.Abs(p.Value - _limits[p.Key].Default) >= 0.5).ToDictionary(p => p.Key, p => p.Value);
        if (!IsTitleFilling) saved[Title] = _titleWidth;
        return saved;
    }

    /// <summary>Tells the bindings of <paramref name="column"/>'s width that it changed.</summary>
    protected abstract void Notify(string column);

    private void NotifyAll()
    {
        OnPropertyChanged(nameof(TitleMaxWidth));
        foreach (string column in _limits.Keys) Notify(column);
    }
}
