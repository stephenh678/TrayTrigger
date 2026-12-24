using System;
using System.Windows;
using System.Windows.Media;
using TrayTrigger.Services;

namespace TrayTrigger.Views;

public enum DialogIconType
{
    Delete,
    Question,
    Warning,
    Info,
    Power
}

public enum DialogResultOption
{
    Cancel,
    Primary,
    Secondary
}

public partial class ModernDialog : Window
{
    public bool Result { get; private set; }
    public DialogResultOption ChoiceResult { get; private set; } = DialogResultOption.Cancel;

    public ModernDialog(
        string title,
        string message,
        string detail,
        string confirmText,
        string? cancelText,
        DialogIconType iconType)
    {
        InitializeComponent();
        WindowThemeService.PrepareForFirstShow(this);

        Title = title;
        PrimaryMessageText.Text = message;

        if (string.IsNullOrWhiteSpace(detail))
        {
            DetailMessageText.Visibility = Visibility.Collapsed;
        }
        else
        {
            DetailMessageText.Text = detail;
            DetailMessageText.Visibility = Visibility.Visible;
        }

        ConfirmBtn.Content = confirmText;

        if (string.IsNullOrEmpty(cancelText))
        {
            CancelBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            CancelBtn.Content = cancelText;
            CancelBtn.Visibility = Visibility.Visible;
        }

        ConfigureIconAndStyle(iconType);

        Loaded += (s, e) =>
        {
            WindowThemeService.CenterOverOwner(this);
            Activate();
            var target = InitialFocus ?? ConfirmBtn;
            if (target.Visibility == Visibility.Visible)
            {
                target.Focus();
            }
        };

        // Escape reaches an IsCancel button only while it is visible; an information or warning
        // dialog collapses its Cancel, so Escape dismisses it here instead (the same result as
        // its title-bar close).
        PreviewKeyDown += (s, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Escape || CancelBtn.Visibility == Visibility.Visible) return;
            e.Handled = true;
            OnCancelClick(s, e);
        };
    }

    /// <summary>
    /// The button that receives keyboard focus (and Enter) when the dialog opens. Defaults to the
    /// confirm button. Set to the safe choice for a destructive, non-undoable prompt so a key
    /// repeat or reflexive Enter can't confirm it.
    /// </summary>
    private System.Windows.Controls.Button? InitialFocus { get; set; }

    private void ConfigureIconAndStyle(DialogIconType iconType)
    {
        switch (iconType)
        {
            case DialogIconType.Delete:
                IconBadge.Background = AppPalette.Brush("BrushDangerWash");
                IconBadge.BorderBrush = AppPalette.Brush("BrushDangerBorder");
                IconGlyph.Text = Glyphs.Delete;
                IconGlyph.Foreground = AppPalette.Brush("BrushDanger");
                if (Application.Current?.TryFindResource("ModernDangerButton") is Style dangerStyle)
                {
                    ConfirmBtn.Style = dangerStyle;
                }
                break;

            case DialogIconType.Warning:
                IconBadge.Background = AppPalette.Brush("BrushWarningWash");
                IconBadge.BorderBrush = AppPalette.Brush("BrushWarningBorder");
                IconGlyph.Text = Glyphs.Warning;
                IconGlyph.Foreground = AppPalette.Brush("BrushWarning");
                if (Application.Current?.TryFindResource("ModernAccentButton") is Style warnStyle)
                {
                    ConfirmBtn.Style = warnStyle;
                }
                break;

            case DialogIconType.Info:
                IconBadge.Background = AppPalette.Brush("BrushAccentWash");
                IconBadge.BorderBrush = AppPalette.Brush("BrushBorderAccent");
                IconGlyph.Text = Glyphs.Info;
                IconGlyph.Foreground = (Brush)Application.Current.FindResource("BrushAccentText");
                if (Application.Current?.TryFindResource("ModernAccentButton") is Style infoStyle)
                {
                    ConfirmBtn.Style = infoStyle;
                }
                break;

            case DialogIconType.Power:
                IconBadge.Background = AppPalette.Brush("BrushDangerWash");
                IconBadge.BorderBrush = AppPalette.Brush("BrushDangerBorder");
                IconGlyph.Text = Glyphs.PowerButton;
                IconGlyph.Foreground = AppPalette.Brush("BrushDanger");
                if (Application.Current?.TryFindResource("ModernDangerButton") is Style powerDangerStyle)
                {
                    ConfirmBtn.Style = powerDangerStyle;
                }
                break;

            case DialogIconType.Question:
            default:
                IconBadge.Background = AppPalette.Brush("BrushAccentWash");
                IconBadge.BorderBrush = AppPalette.Brush("BrushBorderAccent");
                IconGlyph.Text = Glyphs.Unknown;
                IconGlyph.Foreground = (Brush)Application.Current.FindResource("BrushAccentText");
                if (Application.Current?.TryFindResource("ModernAccentButton") is Style questStyle)
                {
                    ConfirmBtn.Style = questStyle;
                }
                break;
        }
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        Result = true;
        ChoiceResult = DialogResultOption.Primary;
        DialogResult = true;
        Close();
    }

    private void OnSecondaryClick(object sender, RoutedEventArgs e)
    {
        Result = false;
        ChoiceResult = DialogResultOption.Secondary;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Result = false;
        ChoiceResult = DialogResultOption.Cancel;
        DialogResult = false;
        Close();
    }

    /// <summary>
    /// Three-way prompt for a destructive choice that has a safe middle option: a danger-styled
    /// <paramref name="primaryText"/> button (→ <see cref="DialogResultOption.Primary"/>), an
    /// outline <paramref name="secondaryText"/> button that takes initial focus and Enter
    /// (→ <see cref="DialogResultOption.Secondary"/>), and a ghost <paramref name="cancelText"/>
    /// button that Esc and the title-bar close also map to (→ <see cref="DialogResultOption.Cancel"/>).
    /// </summary>
    public static DialogResultOption PromptChoice(
        Window? owner,
        string title,
        string message,
        string detail,
        string primaryText,
        string secondaryText,
        string cancelText,
        DialogIconType iconType = DialogIconType.Delete)
    {
        var activeOwner = owner ?? WindowHelper.ActiveOwner();
        var dialog = new ModernDialog(title, message, detail, primaryText, cancelText, iconType);

        dialog.SecondaryBtn.Content = secondaryText;
        dialog.SecondaryBtn.Visibility = Visibility.Visible;

        // Enter and initial focus go to the safe choice, never the destructive one.
        dialog.ConfirmBtn.IsDefault = false;
        dialog.SecondaryBtn.IsDefault = true;
        dialog.InitialFocus = dialog.SecondaryBtn;

        if (activeOwner != null)
        {
            dialog.Owner = activeOwner;
        }

        dialog.ShowDialog();
        return dialog.ChoiceResult;
    }

    /// <summary>
    /// Leaving an editor with unsaved changes, the way Windows and every major app ask it: Save (the accent
    /// button, Enter) → <see cref="DialogResultOption.Primary"/>, Don't Save → <see cref="DialogResultOption.Secondary"/>,
    /// Cancel (Esc, the title-bar close) → <see cref="DialogResultOption.Cancel"/>. The likely wish, keeping the
    /// change, is one press away; throwing it away takes a deliberate choice.
    /// </summary>
    public static DialogResultOption PromptSaveChanges(Window? owner, string subject)
    {
        var dialog = CreateSaveChangesPrompt(subject);
        var activeOwner = owner ?? WindowHelper.ActiveOwner();
        if (activeOwner != null)
        {
            dialog.Owner = activeOwner;
        }

        LoggingService.Shown("Dialog", $"\"{dialog.Title}\" - {dialog.PrimaryMessageText.Text}");
        dialog.ShowDialog();
        LoggingService.Verbose("UI", $"Dialog \"{dialog.Title}\" answered: {dialog.ChoiceResult switch
        {
            DialogResultOption.Primary => "Save",
            DialogResultOption.Secondary => "Don't Save",
            _ => "Cancel",
        }}.");
        return dialog.ChoiceResult;
    }

    /// <summary>Builds the unsaved-changes prompt without showing it - also used by tests and the dev screenshot mode.</summary>
    internal static ModernDialog CreateSaveChangesPrompt(string subject)
    {
        string message = string.IsNullOrWhiteSpace(subject)
            ? "Save your changes?"
            : $"Save your changes to {subject.Trim()}?";
        var dialog = new ModernDialog("Unsaved Changes", message,
            "You changed settings that haven't been saved yet.", "Save", "Cancel", DialogIconType.Question);
        dialog.SecondaryBtn.Content = "Don't Save";
        dialog.SecondaryBtn.Visibility = Visibility.Visible;
        return dialog;
    }

    public static DialogResultOption PromptExitAction(Window? owner)
    {
        var activeOwner = owner ?? WindowHelper.ActiveOwner();
        var dialog = new ModernDialog(
            "Exit TrayTrigger",
            "Exit or Minimize to Tray?",
            "Minimized, your hotkeys and the tray menu keep working.",
            "Exit",
            "Cancel",
            DialogIconType.Power);

        dialog.SecondaryBtn.Content = "Minimize to Tray";
        dialog.SecondaryBtn.Visibility = Visibility.Visible;
        if (Application.Current?.TryFindResource("ModernAccentButton") is Style accentStyle)
        {
            dialog.SecondaryBtn.Style = accentStyle;
        }

        if (activeOwner != null)
        {
            dialog.Owner = activeOwner;
        }

        dialog.ShowDialog();
        return dialog.ChoiceResult;
    }

    public static bool ConfirmDelete(
        Window? owner,
        string title,
        string message,
        string detail = "",
        string confirmText = "Remove",
        string cancelText = "Cancel")
    {
        return ShowModal(owner, title, message, detail, confirmText, cancelText, DialogIconType.Delete);
    }

    public static bool Confirm(
        Window? owner,
        string title,
        string message,
        string detail = "",
        string confirmText = "Yes",
        string cancelText = "No")
    {
        return ShowModal(owner, title, message, detail, confirmText, cancelText, DialogIconType.Question);
    }

    public static void ShowInfo(
        Window? owner,
        string title,
        string message,
        string detail = "")
    {
        ShowModal(owner, title, message, detail, "OK", null, DialogIconType.Info);
    }

    public static bool PromptRestart(Window? owner, string detail)
    {
        return Confirm(
            owner,
            "Restart Required",
            "This change needs a restart to take effect.",
            $"{detail} If you choose \"Restart Now\", Windows will restart in 30 seconds - run \"shutdown /a\" from a command prompt to cancel it.",
            confirmText: "Restart Now",
            cancelText: "Restart Later");
    }

    public static bool PromptOptimizedProfileMigration(Window? owner)
    {
        return ShowModal(
            owner,
            "New: Game-Level Performance Profiles",
            "The Optimized profile is now TrayTrigger's recommended default for every game - it's the standard we apply automatically to any game you add from here on.",
            "Your existing games predate this feature and are currently set to Off. Optimized only applies its tweaks (power plan, GPU preference) while that specific game is actually running, and puts everything back the moment it closes - low risk, and the same profile new games get by default. You can always change any individual game's profile later from Edit Game.",
            confirmText: "Set All Existing Games to Optimized",
            cancelText: "Leave As-Is",
            DialogIconType.Info);
    }

    /// <summary>
    /// The one-time SteamGridDB / RAWG reminder (see MainWindow.MaybeShowMetadataSourcesReminder),
    /// worded for whichever of the two isn't set up yet. True when the user picks "Open Settings".
    /// </summary>
    public static bool PromptMetadataSourcesReminder(Window? owner, bool needsSteamGridDb, bool needsRawg)
    {
        var activeOwner = owner ?? WindowHelper.ActiveOwner();
        var dialog = CreateMetadataSourcesReminder(needsSteamGridDb, needsRawg);
        if (activeOwner != null)
        {
            dialog.Owner = activeOwner;
        }

        bool? res = dialog.ShowDialog();
        return res == true && dialog.Result;
    }

    /// <summary>Builds the reminder without showing it - also used by the dev screenshot mode.</summary>
    internal static ModernDialog CreateMetadataSourcesReminder(bool needsSteamGridDb, bool needsRawg)
    {
        (string message, string detail) = (needsSteamGridDb, needsRawg) switch
        {
            (true, false) => (
                "A free SteamGridDB API key finds poster art Steam doesn't have.",
                "It's optional and fills in posters for games Steam has none for. Add it in Settings > Library & Art."),
            (false, true) => (
                "A free RAWG API key adds game info for games that aren't on Steam.",
                "It's optional and covers Game Pass, Epic exclusives and other non-Steam games. Add it in Settings > Library & Art."),
            _ => (
                "Two free API keys give your library better poster art and game info.",
                "SteamGridDB fills in missing posters. RAWG adds details for Game Pass, Epic and other non-Steam games. Both are optional. Add them in Settings > Library & Art."),
        };

        return new ModernDialog("Better Art and Game Info", message, detail, "Open Settings", "Not Now", DialogIconType.Info);
    }

    public static void ShowWarning(
        Window? owner,
        string title,
        string message,
        string detail = "")
    {
        ShowModal(owner, title, message, detail, "OK", null, DialogIconType.Warning);
    }

    private static bool ShowModal(
        Window? owner,
        string title,
        string message,
        string detail,
        string confirmText,
        string? cancelText,
        DialogIconType iconType)
    {
        var activeOwner = owner ?? WindowHelper.ActiveOwner();
        var dialog = new ModernDialog(title, message, detail, confirmText, cancelText, iconType);

        if (activeOwner != null)
        {
            dialog.Owner = activeOwner;
        }

        // What was asked and what was answered: a dialog is the one place the user decides
        // something, and a log that skips it cannot say why what followed happened.
        LoggingService.Shown("Dialog", $"\"{title}\" - {message}{(string.IsNullOrWhiteSpace(detail) ? string.Empty : " " + detail)}");
        bool? res = dialog.ShowDialog();
        bool confirmed = res == true && dialog.Result;
        if (cancelText != null)
            LoggingService.Verbose("UI", $"Dialog \"{title}\" answered: {(confirmed ? confirmText : cancelText)}.");
        return confirmed;
    }
}
