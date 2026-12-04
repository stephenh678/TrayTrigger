using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace TrayTrigger.Views;

/// <summary>
/// <c>views:LiveText.Announce="True"</c> on a TextBlock has a screen reader read it out each time it shows new
/// text, such as why Save refused what was typed (the FieldErrorText style sets it). WPF's
/// <c>AutomationProperties.LiveSetting</c> only says how urgent the text is; Narrator hears nothing until the
/// element raises LiveRegionChanged, which this does once the text is on screen.
/// </summary>
public static class LiveText
{
    public static readonly DependencyProperty AnnounceProperty = DependencyProperty.RegisterAttached(
        "Announce", typeof(bool), typeof(LiveText), new PropertyMetadata(false, OnAnnounceChanged));

    public static bool GetAnnounce(DependencyObject element) => (bool)element.GetValue(AnnounceProperty);

    public static void SetAnnounce(DependencyObject element, bool value) => element.SetValue(AnnounceProperty, value);

    private static readonly DependencyPropertyDescriptor TextDescriptor =
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));

    private static void OnAnnounceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock text) return;
        if (e.NewValue is true)
        {
            // Hooked while loaded only: the descriptor holds the TextBlock, so it must let go when the dialog closes.
            text.Loaded += Hook;
            text.Unloaded += Unhook;
            text.IsVisibleChanged += OnVisibleChanged;
            if (text.IsLoaded) Hook(text, new RoutedEventArgs());
        }
        else
        {
            Unhook(text, new RoutedEventArgs());
            text.Loaded -= Hook;
            text.Unloaded -= Unhook;
            text.IsVisibleChanged -= OnVisibleChanged;
        }
    }

    private static void Hook(object sender, RoutedEventArgs e) => TextDescriptor.AddValueChanged((TextBlock)sender, OnTextChanged);

    private static void Unhook(object sender, RoutedEventArgs e) => TextDescriptor.RemoveValueChanged((TextBlock)sender, OnTextChanged);

    private static void OnTextChanged(object? sender, EventArgs e)
    {
        if (sender is TextBlock text) Raise(text);
    }

    private static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is TextBlock text) Raise(text);
    }

    private static void Raise(TextBlock text)
    {
        // After layout, so the peer reads the text as it now stands and only while it can be seen.
        text.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!text.IsVisible || string.IsNullOrEmpty(text.Text)) return;
            if (!AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) return;
            UIElementAutomationPeer.CreatePeerForElement(text)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        });
    }
}
