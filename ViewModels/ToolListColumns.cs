using System.Collections.Generic;
using System.Windows;

namespace TrayTrigger.ViewModels;

/// <summary>
/// The Tools page's List view columns, sized as the Library's Details List is (<see cref="ListColumnWidths"/>): Tool,
/// Type, Category, With Games, Last Used and Hotkey. Type and Hotkey leave a narrow window (ToolsView's
/// ToolTypeColumnCell and ToolHotkeyColumnCell), so they are Auto columns whose cells carry the width. Saved in
/// <c>AppSettings.ToolsColumnWidths</c> (ToolsViewModel attaches the save). One instance, bound through <c>{x:Static}</c>.
/// </summary>
public sealed class ToolListColumns : ListColumnWidths
{
    public const string Type = "Type";
    public const string Category = "Category";
    public const string WithGames = "WithGames";
    public const string LastUsed = "LastUsed";
    public const string Hotkey = "Hotkey";

    /// <summary>Each column's default and smallest width. The smallest still shows its header at 130% text.</summary>
    internal static readonly IReadOnlyDictionary<string, (double Default, double Min)> Limits = new Dictionary<string, (double, double)>
    {
        [Type] = (100, 70),
        [Category] = (135, 90),
        [WithGames] = (150, 120),
        [LastUsed] = (125, 105),
        [Hotkey] = (120, 85),
    };

    internal static readonly string[] Order = [Title, Type, Category, WithGames, LastUsed, Hotkey];

    public static ToolListColumns Instance { get; } = new();

    public ToolListColumns() : base(Limits, Order) { }

    public double TypeWidthValue => Width(Type);
    public GridLength CategoryWidth => new(Width(Category));
    public GridLength WithGamesWidth => new(Width(WithGames));
    public GridLength LastUsedWidth => new(Width(LastUsed));
    public double HotkeyWidthValue => Width(Hotkey);

    protected override void Notify(string column) => OnPropertyChanged(column switch
    {
        Type => nameof(TypeWidthValue),
        Category => nameof(CategoryWidth),
        WithGames => nameof(WithGamesWidth),
        LastUsed => nameof(LastUsedWidth),
        _ => nameof(HotkeyWidthValue),
    });
}
