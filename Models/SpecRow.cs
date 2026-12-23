using System.ComponentModel;

namespace TrayTrigger.Models;

/// <summary>
/// One line of a Hardware Specs card: what it is ("BIOS"), its value ("4301 (Apr 29, 2025)"), and, where the value can
/// be right or wrong and is right, the words after a tick ("its rated speed"; "On", with no value, is a tick and On). What is wrong is a warning under the rows.
/// </summary>
public sealed class SpecRow(string label, string value, string check = "") : INotifyPropertyChanged
{
    private string _value = value;

    public string Label { get; } = label;
    /// <summary>Settable for the readings that change while the page is open (a graphics card's load and memory in use).</summary>
    public string Value
    {
        get => _value;
        set
        {
            if (_value == value) return;
            _value = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }
    }
    public string Check { get; } = check;
    public bool HasValue => Value.Length > 0;
    public bool HasCheck => Check.Length > 0;

    public event PropertyChangedEventHandler? PropertyChanged;

    public override string ToString() => Value.Length == 0 ? $"{Label}: {Check}" : HasCheck ? $"{Label}: {Value} ({Check})" : $"{Label}: {Value}";
}
