using System;
using System.Collections.Generic;
using System.Linq;

namespace TrayTrigger.Services;

/// <summary>One key of Fullscreen mode's search keyboard: what it types (null for Backspace), and how many columns it takes.</summary>
public sealed record CouchKey(string? Text, string Label, int Span = 1);

/// <summary>
/// The keys of Fullscreen mode's search keyboard (Views.CouchKeyboard) and which one the controller is on. Left and
/// Right go round the row; Up and Down stop at the top and bottom, and keep the column across the wide keys.
/// </summary>
public sealed class CouchKeyPad
{
    public const int Columns = 10;

    public static IReadOnlyList<IReadOnlyList<CouchKey>> Rows { get; } =
    [
        Letters("1234567890"),
        Letters("qwertyuiop"),
        Letters("asdfghjkl'"),
        Letters("zxcvbnm-.&"),
        [new(" ", "Space", 6), new(null, "Backspace", 4)],
    ];

    private static CouchKey[] Letters(string row) => row.Select(c => new CouchKey(c.ToString(), c.ToString())).ToArray();

    private int _row, _column;

    public CouchKeyPad() => Reset();

    public CouchKey Current => Rows[_row][IndexAt(_row, _column)];

    /// <summary>Back to G, the middle of the letters, as the keyboard opens.</summary>
    public void Reset() => (_row, _column) = (2, 4);

    /// <summary>Onto a key that was clicked, so the controller goes on from it.</summary>
    public void MoveTo(CouchKey key)
    {
        for (int row = 0; row < Rows.Count; row++)
        {
            int column = 0;
            foreach (var k in Rows[row])
            {
                if (ReferenceEquals(k, key)) (_row, _column) = (row, column);
                column += k.Span;
            }
        }
    }

    /// <summary>On to the next key that way; false at the top or bottom, where there is none.</summary>
    public bool Move(PadAction direction)
    {
        switch (direction)
        {
            case PadAction.Up or PadAction.Down:
                int row = _row + (direction == PadAction.Down ? 1 : -1);
                if (row < 0 || row >= Rows.Count) return false;
                _row = row;
                return true;
            case PadAction.Left or PadAction.Right:
                var keys = Rows[_row];
                int index = (IndexAt(_row, _column) + (direction == PadAction.Right ? 1 : -1) + keys.Count) % keys.Count;
                _column = keys.Take(index).Sum(k => k.Span);
                return true;
            default:
                return false;
        }
    }

    private static int IndexAt(int row, int column)
    {
        int index = 0;
        for (int end = Rows[row][0].Span; end <= column; end += Rows[row][index].Span) index++;
        return index;
    }
}
