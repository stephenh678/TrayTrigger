using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger;

public partial class App
{
    /// <summary>
    /// The controller's battery: shown beside the clock in Fullscreen mode, and a notification when it runs low. It
    /// comes with the controller, with no setting of its own: on while "Use a game controller in the Library" is, or
    /// Fullscreen mode is up, and never read during a game (a battery that ran low then is told about once it closes).
    /// </summary>
    private void StartControllerBatteryWatch()
    {
        var main = _mainViewModel;
        var watch = new ControllerBatteryWatch(
            gameRunning: () => _launcherService.GetActiveSessions().Count > 0,
            tellLow: battery => ShowTrayNotification(
                "Controller battery is low",
                $"Your {(battery.Kind == PadKind.PlayStation ? "PlayStation" : "Xbox")} controller's battery is {(battery.Level == PadBatteryLevel.Empty ? "almost empty" : "low")}. Charge it before your next game."));
        watch.Changed += battery => CouchBarViewModel.Instance.Battery = battery;
        _controllerBattery = watch;

        void Apply() => watch.Set(main.SettingsVM.ControllerNavigation || main.IsFullScreenLibrary, main.IsFullScreenLibrary);
        main.SettingsVM.PropertyChanged += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.ControllerNavigation)) Apply();
        };
        main.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsFullScreenLibrary)) Apply();
        };
        _launcherService.SessionEnded += _ => Dispatcher.BeginInvoke(watch.LookNow);
        Apply();
    }
}
