using System.Windows;
using System.Windows.Controls;

namespace TrayTrigger.Views;

/// <summary>
/// Settings' drawing of a controller, each button named as Xbox names it, or as PlayStation does while
/// <see cref="IsPlayStation"/> is set (L1 and R1, L2 and R2, Create and Options; the face buttons' shapes are drawn instead).
/// </summary>
public partial class ControllerDiagram : UserControl
{
    public static readonly DependencyProperty IsPlayStationProperty = DependencyProperty.Register(
        nameof(IsPlayStation), typeof(bool), typeof(ControllerDiagram), new PropertyMetadata(false, (d, _) => ((ControllerDiagram)d).Rename()));

    public static readonly DependencyProperty LeftShoulderProperty = Label(nameof(LeftShoulder), "LB");
    public static readonly DependencyProperty RightShoulderProperty = Label(nameof(RightShoulder), "RB");
    public static readonly DependencyProperty LeftTriggerProperty = Label(nameof(LeftTrigger), "LT");
    public static readonly DependencyProperty RightTriggerProperty = Label(nameof(RightTrigger), "RT");
    public static readonly DependencyProperty ViewNameProperty = Label(nameof(ViewName), "View");
    public static readonly DependencyProperty MenuNameProperty = Label(nameof(MenuName), "Menu");
    public static readonly DependencyProperty ANameProperty = Label(nameof(AName), "A");
    public static readonly DependencyProperty BNameProperty = Label(nameof(BName), "B");
    public static readonly DependencyProperty XNameProperty = Label(nameof(XName), "X");
    public static readonly DependencyProperty YNameProperty = Label(nameof(YName), "Y");

    private static DependencyProperty Label(string name, string initial) =>
        DependencyProperty.Register(name, typeof(string), typeof(ControllerDiagram), new PropertyMetadata(initial));

    public ControllerDiagram() => InitializeComponent();

    public bool IsPlayStation
    {
        get => (bool)GetValue(IsPlayStationProperty);
        set => SetValue(IsPlayStationProperty, value);
    }

    public string LeftShoulder => (string)GetValue(LeftShoulderProperty);
    public string RightShoulder => (string)GetValue(RightShoulderProperty);
    public string LeftTrigger => (string)GetValue(LeftTriggerProperty);
    public string RightTrigger => (string)GetValue(RightTriggerProperty);
    public string ViewName => (string)GetValue(ViewNameProperty);
    public string MenuName => (string)GetValue(MenuNameProperty);
    public string AName => (string)GetValue(ANameProperty);
    public string BName => (string)GetValue(BNameProperty);
    public string XName => (string)GetValue(XNameProperty);
    public string YName => (string)GetValue(YNameProperty);

    private void Rename()
    {
        bool ps = IsPlayStation;
        SetValue(LeftShoulderProperty, ps ? "L1" : "LB");
        SetValue(RightShoulderProperty, ps ? "R1" : "RB");
        SetValue(LeftTriggerProperty, ps ? "L2" : "LT");
        SetValue(RightTriggerProperty, ps ? "R2" : "RT");
        SetValue(ViewNameProperty, ps ? "Create" : "View");
        SetValue(MenuNameProperty, ps ? "Options" : "Menu");
        // PlayStation's shapes are drawn over the buttons (ControllerDiagram.xaml), not typed.
        SetValue(ANameProperty, ps ? "" : "A");
        SetValue(BNameProperty, ps ? "" : "B");
        SetValue(XNameProperty, ps ? "" : "X");
        SetValue(YNameProperty, ps ? "" : "Y");
    }
}
