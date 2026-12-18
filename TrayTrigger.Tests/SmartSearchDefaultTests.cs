using TrayTrigger.Models;
using TrayTrigger.Services;

namespace TrayTrigger.Tests;

/// <summary>Smart Search is on by default from 2.3.0, and turned on once for a settings file saved before it.</summary>
public class SmartSearchDefaultTests
{
    [Fact]
    public void SmartSearch_IsOnByDefault()
    {
        Assert.True(new AppSettings().AskEnabled);
    }

    /// <summary>
    /// Every settings file from before 2.3.0 saved "AskEnabled": false, the old default, so 2.3.0 turns it on
    /// once. Once only: a user who turns it off afterwards keeps it off, across a save.
    /// </summary>
    [Fact]
    public void Upgrade_TurnsSmartSearchOnOnce_ThenLeavesTheChoiceAlone()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize(
            "{\"AskEnabled\": false, \"HasTurnedOnToolsFor148\": true, \"HasTurnedOnCompactTrayFor149\": true}",
            AppJsonContext.Default.AppSettings)!;
        Assert.False(settings.HasTurnedOnSmartSearchFor230);

        Assert.True(settings.ApplyOneTimeUpgrades());
        Assert.True(settings.AskEnabled);

        settings.AskEnabled = false;
        string json = System.Text.Json.JsonSerializer.Serialize(settings, AppJsonContext.Default.AppSettings);
        var reloaded = System.Text.Json.JsonSerializer.Deserialize(json, AppJsonContext.Default.AppSettings)!;
        Assert.False(reloaded.ApplyOneTimeUpgrades());
        Assert.False(reloaded.AskEnabled);
    }

    /// <summary>Restoring a backup from before 2.3.0 must not switch Smart Search back on over a later "off".</summary>
    [Fact]
    public void Restore_OfAPre230Backup_KeepsTheSmartSearchUpgradeDone()
    {
        var restored = new AppSettings { AskEnabled = false, HasTurnedOnToolsFor148 = true, HasTurnedOnCompactTrayFor149 = true, HasTurnedOnSmartSearchFor230 = false };
        var current = new AppSettings { AskEnabled = false, HasTurnedOnToolsFor148 = true, HasTurnedOnCompactTrayFor149 = true, HasTurnedOnSmartSearchFor230 = true };

        BackupService.MergeMachineSettings(restored, current, _ => true);

        Assert.True(restored.HasTurnedOnSmartSearchFor230);
        Assert.False(restored.ApplyOneTimeUpgrades());
        Assert.False(restored.AskEnabled);
    }
}
