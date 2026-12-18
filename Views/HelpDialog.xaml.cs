using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using TrayTrigger.Services;
using TrayTrigger.Services.Theming;

namespace TrayTrigger.Views;

/// <summary>
/// Non-modal "Learn more" window. One instance is reused: opening a second topic while the
/// window is up just swaps its content and brings it forward, so the user can keep clicking
/// links in the main window and read alongside the controls they describe.
/// </summary>
public partial class HelpDialog : Window
{
    private static HelpDialog? _current;

    private HelpDialog()
    {
        InitializeComponent();
        WindowThemeService.PrepareForFirstShow(this);
        Closed += (_, _) =>
        {
            PropertyChangedEventManager.RemoveHandler(ThemeState.Instance, OnThemeVersionChanged, nameof(ThemeState.Version));
            if (ReferenceEquals(_current, this)) _current = null;
        };
        // The text colours are looked up as the page is built, so a theme change while the window
        // is open would leave them as they were; build the page again.
        PropertyChangedEventManager.AddHandler(ThemeState.Instance, OnThemeVersionChanged, nameof(ThemeState.Version));
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
    }

    /// <summary>
    /// Opens a topic. "general/overview#setting-a-hotkey" opens the page at its "Setting a hotkey" heading, so a link
    /// that names one part of a long page lands on that part.
    /// </summary>
    public static void ShowTopic(Window? owner, string topicId)
    {
        string? section = null;
        int hash = topicId.IndexOf('#');
        if (hash >= 0) { section = topicId[(hash + 1)..]; topicId = topicId[..hash]; }
        var topic = HelpContentService.GetTopic(topicId);

        if (_current == null)
        {
            _current = new HelpDialog();
            if (owner != null && !ReferenceEquals(owner, _current))
            {
                _current.Owner = owner;
            }
            _current.Load(topic, topicId);
            _current.Show();
            WindowThemeService.CenterOverOwner(_current);
        }
        else
        {
            _current.Load(topic, topicId);
            if (_current.WindowState == WindowState.Minimized) _current.WindowState = WindowState.Normal;
            _current.Activate();
        }
        _current.ScrollToSection(section);
    }

    /// <summary>A heading's name in a link: "Setting a hotkey" is "setting-a-hotkey".</summary>
    public static string SectionSlug(string heading) =>
        System.Text.RegularExpressions.Regex.Replace(heading.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    /// <summary>Scrolls to the heading the link names, once the page is laid out; the top of the page without one.</summary>
    private void ScrollToSection(string? section)
    {
        BodyScroller.ScrollToTop();
        if (string.IsNullOrEmpty(section)) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            foreach (var child in BodyPanel.Children)
            {
                if (child is TextBlock { Tag: "heading" } heading && SectionSlug(heading.Text) == section)
                {
                    BodyScroller.ScrollToVerticalOffset(heading.TranslatePoint(new Point(0, 0), BodyPanel).Y);
                    return;
                }
            }
        });
    }

    private HelpTopic? _topic;
    private string _topicId = "";

    private void OnThemeVersionChanged(object? sender, PropertyChangedEventArgs e) => Load(_topic, _topicId);

    private void Load(HelpTopic? topic, string topicId)
    {
        _topic = topic;
        _topicId = topicId;
        BodyPanel.Children.Clear();

        if (topic == null)
        {
            Title = "TrayTrigger Help";
            BreadcrumbText.Text = "TRAYTRIGGER HELP";
            TitleText.Text = "Topic not available";
            BodyPanel.Children.Add(HelpBlocks.Paragraph($"No help is bundled for \"{topicId}\" in this build."));
            return;
        }

        Title = $"{topic.Title} - TrayTrigger Help";
        BreadcrumbText.Text = "TRAYTRIGGER HELP  ·  " + HelpContentService.SectionLabel(topic.Id).ToUpperInvariant();
        TitleText.Text = topic.Title;

        bool first = true;
        foreach (var block in topic.Blocks)
        {
            UIElement element = HelpBlocks.Make(block, first);
            BodyPanel.Children.Add(element);
            first = false;
        }
    }

    // The blocks are drawn by HelpBlocks, which Smart Search draws Help answers with too.

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
