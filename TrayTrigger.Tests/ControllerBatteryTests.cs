using TrayTrigger.Services;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

public class ControllerBatteryTests
{
    private const ushort DualSense = 0x0CE6, DualShock4 = 0x09CC, Adapter = 0x0BA0;

    private static PadBattery Pad(PadBatteryLevel level, bool charging = false) => new(PadKind.Xbox, level, charging);

    [Theory]
    [InlineData(0, PadBatteryLevel.Empty)]
    [InlineData(1, PadBatteryLevel.Low)]
    [InlineData(2, PadBatteryLevel.Low)]
    [InlineData(3, PadBatteryLevel.Medium)]
    [InlineData(6, PadBatteryLevel.Medium)]
    [InlineData(7, PadBatteryLevel.Full)]
    [InlineData(10, PadBatteryLevel.Full)]
    public void Tenths_fall_into_the_four_steps(int tenths, PadBatteryLevel expected) =>
        Assert.Equal(expected, PadBattery.FromTenths(tenths));

    [Theory]
    [InlineData(0x02, 1, PadBatteryLevel.Low)]    // alkaline
    [InlineData(0x03, 0, PadBatteryLevel.Empty)]  // rechargeable
    [InlineData(0x03, 2, PadBatteryLevel.Medium)]
    [InlineData(0x02, 3, PadBatteryLevel.Full)]
    public void Xbox_battery_on_batteries_has_a_level(byte type, byte level, PadBatteryLevel expected)
    {
        var battery = XInputReader.BatteryFrom(type, level);
        Assert.Equal(new PadBattery(PadKind.Xbox, expected, false), battery);
    }

    [Theory]
    [InlineData(0x00)] // disconnected
    [InlineData(0x01)] // wired
    [InlineData(0xFF)] // unknown: a handheld's built-in controls
    public void Xbox_wired_or_unknown_has_no_battery(byte type) => Assert.Null(XInputReader.BatteryFrom(type, 3));

    [Fact]
    public void Low_only_counts_off_the_charger()
    {
        Assert.True(Pad(PadBatteryLevel.Low).IsLow);
        Assert.True(Pad(PadBatteryLevel.Empty).IsLow);
        Assert.False(Pad(PadBatteryLevel.Medium).IsLow);
        Assert.False(Pad(PadBatteryLevel.Low, charging: true).IsLow);
    }

    [Fact]
    public void Alert_tells_once_when_it_drops_to_low()
    {
        var alert = new LowBatteryAlert();
        Assert.False(alert.Update(Pad(PadBatteryLevel.Medium), gameRunning: false));
        Assert.True(alert.Update(Pad(PadBatteryLevel.Low), gameRunning: false));
        Assert.False(alert.Update(Pad(PadBatteryLevel.Low), gameRunning: false));
        Assert.False(alert.Update(Pad(PadBatteryLevel.Empty), gameRunning: false));
    }

    [Fact]
    public void Alert_waits_for_the_game_to_close()
    {
        var alert = new LowBatteryAlert();
        Assert.False(alert.Update(Pad(PadBatteryLevel.Low), gameRunning: true));
        Assert.True(alert.Update(Pad(PadBatteryLevel.Low), gameRunning: false));
    }

    [Fact]
    public void Alert_rearms_after_charging_or_disconnecting_but_not_on_medium()
    {
        var alert = new LowBatteryAlert();
        Assert.True(alert.Update(Pad(PadBatteryLevel.Low), false));
        // Sitting on the line between Low and Medium doesn't warn twice.
        Assert.False(alert.Update(Pad(PadBatteryLevel.Medium), false));
        Assert.False(alert.Update(Pad(PadBatteryLevel.Low), false));
        // Charged, then run down again: warns again.
        Assert.False(alert.Update(Pad(PadBatteryLevel.Low, charging: true), false));
        Assert.True(alert.Update(Pad(PadBatteryLevel.Low), false));
        // Switched off (gone), then back on low: warns again.
        Assert.False(alert.Update(null, false));
        Assert.True(alert.Update(Pad(PadBatteryLevel.Low), false));
    }

    // A DualSense over USB, report 0x01: status at byte 53.
    [Theory]
    [InlineData(0x08, PadBatteryLevel.Full, false)]    // 8 tenths, on battery
    [InlineData(0x02, PadBatteryLevel.Low, false)]
    [InlineData(0x14, PadBatteryLevel.Medium, true)]   // charging, 4 tenths
    [InlineData(0x2A, PadBatteryLevel.Full, true)]     // fully charged
    public void DualSense_usb_battery(byte status, PadBatteryLevel level, bool charging)
    {
        var r = new byte[64];
        r[0] = 0x01;
        r[53] = status;
        Assert.Equal(new PadBattery(PadKind.PlayStation, level, charging), PlayStationReader.ParseBattery(r, DualSense, bluetooth: false));
    }

    [Fact]
    public void DualSense_bluetooth_full_report_battery_is_one_byte_on()
    {
        var r = new byte[78];
        r[0] = 0x31;
        r[54] = 0x01;
        Assert.Equal(new PadBattery(PadKind.PlayStation, PadBatteryLevel.Low, false), PlayStationReader.ParseBattery(r, DualSense, bluetooth: true));
    }

    [Fact]
    public void DualSense_error_state_and_short_bluetooth_report_have_no_battery()
    {
        var usb = new byte[64];
        usb[0] = 0x01;
        usb[53] = 0xF5; // charging error
        Assert.Null(PlayStationReader.ParseBattery(usb, DualSense, bluetooth: false));

        var simple = new byte[78];
        simple[0] = 0x01;
        Assert.Null(PlayStationReader.ParseBattery(simple, DualSense, bluetooth: true));
    }

    [Theory]
    [InlineData(0x01, 30, 0x07, PadBatteryLevel.Full, false)]   // USB, on battery
    [InlineData(0x01, 30, 0x12, PadBatteryLevel.Low, true)]     // USB, on the cable and charging
    [InlineData(0x01, 30, 0x1B, PadBatteryLevel.Full, false)]   // USB, on the cable and full (11)
    [InlineData(0x11, 32, 0x02, PadBatteryLevel.Low, false)]    // Bluetooth full report
    public void DualShock4_battery(byte id, int at, byte status, PadBatteryLevel level, bool charging)
    {
        var r = new byte[78];
        r[0] = id;
        r[at] = status;
        Assert.Equal(new PadBattery(PadKind.PlayStation, level, charging), PlayStationReader.ParseBattery(r, DualShock4, bluetooth: id == 0x11));
    }

    [Fact]
    public void Wireless_adapter_with_no_controller_has_no_battery()
    {
        var r = new byte[64];
        r[0] = 0x01;
        r[30] = 0x05;
        r[31] = 0x04;
        Assert.Null(PlayStationReader.ParseBattery(r, Adapter, bluetooth: false));
    }

    [Fact]
    public void Fullscreen_bar_shows_battery_only_in_fullscreen_and_names_low()
    {
        var bar = new CouchBarViewModel(withClock: false);
        bar.Battery = Pad(PadBatteryLevel.Low);
        Assert.False(bar.ShowBattery);
        bar.IsActive = true;
        Assert.True(bar.ShowBattery);
        Assert.True(bar.BatteryIsLow);
        Assert.Equal("Low", bar.BatteryWords);

        bar.Battery = Pad(PadBatteryLevel.Medium);
        Assert.False(bar.BatteryIsLow);
        Assert.Equal(string.Empty, bar.BatteryWords);

        bar.Battery = null;
        Assert.False(bar.ShowBattery);
    }

    [Fact]
    public void Every_state_has_its_own_glyph()
    {
        var glyphs = new HashSet<string>();
        foreach (PadBatteryLevel level in Enum.GetValues<PadBatteryLevel>())
            foreach (bool charging in new[] { false, true })
                Assert.True(glyphs.Add(new PadBattery(PadKind.Xbox, level, charging).Glyph));
    }
}
