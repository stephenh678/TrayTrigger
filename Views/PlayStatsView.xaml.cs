using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Views;

/// <summary>The Play Stats page. See <see cref="PlayStatsViewModel"/>.</summary>
public partial class PlayStatsView : UserControl
{
    /// <summary>The chart's height, from the view model, so the bars and the grid lines share one scale.</summary>
    public static GridLength ChartRowHeight { get; } = new(PlayStatsViewModel.ChartHeight);

    /// <summary>A grid line's row: room for its label, with the line through the middle.</summary>
    public const double GridLineRowHeight = 24;

    /// <summary>The grid lines' own height: the chart's, and half a row over it for the top line's label.</summary>
    public const double GridLinesHeight = PlayStatsViewModel.ChartHeight + GridLineRowHeight / 2;

    /// <summary>The When You Play charts' bars, from the view model as the chart above's are.</summary>
    public static GridLength HabitRowHeight { get; } = new(PlayStatsViewModel.HabitChartHeight);

    /// <summary>A grid line's height above the chart's foot, as the bottom margin of a row centred on it.</summary>
    public static IValueConverter BottomMargin { get; } = new BottomMarginConverter();

    public PlayStatsView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => SizeHero();
        // The header and the range strip are part of the hero's height: a new text size changes theirs, not the page's.
        PageHeader.SizeChanged += (_, _) => SizeHero();
        RangeBar.SizeChanged += (_, _) => SizeHero();
        HeroArt.IsVisibleChanged += (_, _) => SizeHero();
    }

    /// <summary>The page's margin, which the hero's art reaches past to the page's edges.</summary>
    private const double PageMargin = 18;
    /// <summary>
    /// The hero's art at most this tall: past it the figures, at the hero's foot, drift away from the range above them and leave an
    /// empty band of art. The banner is cropped from its foot instead, where it fades out anyway.
    /// </summary>
    private const double HeroMaxHeight = 300;
    /// <summary>The wide banners' shape (Steam's are about 3.1:1).</summary>
    private const double BannerShape = 3.1;

    /// <summary>
    /// The hero a little taller as the page gets wider, as Game Details' does, so its art keeps about the banners'
    /// shape: at most <see cref="HeroMaxHeight"/>, past which the art is cropped from its foot, where it fades out anyway.
    /// Without a banner the hero is just as tall as what's in it.
    /// </summary>
    private void SizeHero()
    {
        if (!HeroArt.IsVisible || ActualWidth <= 0)
        {
            HeroContent.ClearValue(MinHeightProperty);
            return;
        }
        double art = Math.Min((ActualWidth + PageMargin * 2) / BannerShape, HeroMaxHeight);
        double above = PageMargin + PageHeader.ActualHeight + PageHeader.Margin.Bottom + RangeBar.ActualHeight + RangeBar.Margin.Bottom;
        HeroContent.MinHeight = Math.Max(0, Math.Round(art - above - HeroContent.Margin.Bottom));
    }

    /// <summary>True while the filter is open, so the window can leave Ctrl+Tab to it.</summary>
    public bool IsFilterFlyoutOpen => GameFilter.IsOpen;

    /// <summary>Ctrl+F: opens the filter with the cursor in its box. Nothing to filter, nothing opens.</summary>
    public void OpenFilter()
    {
        if (GameFilter.IsVisible) GameFilter.Open();
    }

    /// <summary>Back to the top, as the other pages do when left.</summary>
    public void ScrollToTop() => PageScroller.ScrollToTop();

    private sealed class BottomMarginConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            new Thickness(0, 0, 0, (value is double d ? d : 0) - GridLineRowHeight / 2);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
