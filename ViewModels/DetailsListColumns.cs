using System.Collections.Generic;
using System.Windows;

namespace TrayTrigger.ViewModels;

/// <summary>
/// The Library's Details List columns (<see cref="ListColumnWidths"/> has how they size): Game Title, Launcher,
/// Category, Profile, Playtime, Last Played and Size. Saved in <c>AppSettings.DetailsColumnWidths</c>
/// (LibraryViewModel attaches the save). One instance, so the XAML can bind the header's and the rows'
/// ColumnDefinitions, which are outside the visual tree, through <c>{x:Static}</c>.
/// </summary>
public sealed class DetailsListColumns : ListColumnWidths
{
    public const string Launcher = "Launcher";
    public const string Category = "Category";
    public const string Profile = "Profile";
    public const string Playtime = "Playtime";
    public const string LastPlayed = "LastPlayed";
    public const string Size = "Size";

    /// <summary>Each fixed column's default and smallest width. The smallest still shows its header at 130% text.</summary>
    internal static readonly IReadOnlyDictionary<string, (double Default, double Min)> Limits = new Dictionary<string, (double, double)>
    {
        [Launcher] = (110, 85),
        [Category] = (135, 80),
        [Profile] = (90, 80),
        [Playtime] = (110, 85),
        [LastPlayed] = (125, 100),
        [Size] = (90, 60),
    };

    /// <summary>The resizable columns from left to right; a drag only ever takes room from the ones after its column.</summary>
    internal static readonly string[] Order = [Title, Launcher, Category, Profile, Playtime, LastPlayed, Size];

    /// <summary>The one the XAML binds. After <see cref="Limits"/> and <see cref="Order"/>: static fields start in the order they are written.</summary>
    public static DetailsListColumns Instance { get; } = new();

    public DetailsListColumns() : base(Limits, Order) { }

    /// <summary>A number, not a GridLength: the column is Auto and its cells (LauncherColumnCell) carry the width.</summary>
    public double LauncherWidthValue => Width(Launcher);
    public GridLength CategoryWidth => new(Width(Category));
    public double ProfileWidth => Width(Profile);
    public GridLength PlaytimeWidth => new(Width(Playtime));
    public GridLength LastPlayedWidth => new(Width(LastPlayed));
    public GridLength SizeWidth => new(Width(Size));

    protected override void Notify(string column) => OnPropertyChanged(column switch
    {
        Launcher => nameof(LauncherWidthValue),
        Category => nameof(CategoryWidth),
        Profile => nameof(ProfileWidth),
        Playtime => nameof(PlaytimeWidth),
        LastPlayed => nameof(LastPlayedWidth),
        _ => nameof(SizeWidth),
    });
}
