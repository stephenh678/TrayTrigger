using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Tests.Fakes;
using TrayTrigger.ViewModels;

namespace TrayTrigger.Tests;

/// <summary>
/// The DLSS Override card: two versions and one switch.
///
/// <para>What these protect is the wording and the switch's meaning. The card's whole job is to
/// tell a user what they will get, not to describe the mechanism.</para>
/// </summary>
public class DlssCardViewModelTests
{
    private const string Exe = @"C:\Games\Test\game.exe";

    private static DlssProbeService.ProbeResult Result(
        IReadOnlyList<DlssProbeService.ShippedRuntime>? shipped = null,
        IReadOnlyList<NgxModelStore.StoredRuntime>? driver = null) => new()
        {
            ShippedRuntimes = shipped ?? Array.Empty<DlssProbeService.ShippedRuntime>(),
            DriverRuntimes = driver ?? Array.Empty<NgxModelStore.StoredRuntime>()
        };

    private static DlssProbeService.ShippedRuntime Ship(string feature, string version) =>
        new(feature, @"bin\nvngx_dlss.dll", version);

    private static NgxModelStore.StoredRuntime Store(string feature, string version, uint encoded) =>
        new(feature, version, encoded, "x.bin", 1);

    private static DlssCardViewModel Card(
        FakeDrsBackend driver, List<DlssSettingRecord> records,
        Action? persist = null, DlssProbeService.ProbeResult? probe = null, GameEntry? game = null) =>
        new(Exe, "Test Game", records, persist, new DlssOverrideService(driver),
            (_, _) => probe ?? Result(shipped: new[] { Ship("Super Resolution", "310.1.0") }),
            game ?? new GameEntry());

    // ---- What it says ------------------------------------------------------------------------

    [Fact]
    public async Task AGameWithNoDlss_KeepsTheCard_AsOneLineSayingSo()
    {
        var card = Card(new FakeDrsBackend(), new List<DlssSettingRecord>(), probe: Result());
        await card.LoadAsync();

        Assert.True(card.IsVisible);
        Assert.True(card.ShowNotAvailable);
        Assert.False(card.ShowFullCard);
        Assert.False(card.CanEnable);
        Assert.Equal("Not available. This game doesn't include DLSS.", card.NotAvailableText);
        // Nothing where the versions would be: the line above is the whole message.
        Assert.Equal(string.Empty, card.VersionLine);

        card.OverrideEnabled = true;
        Assert.False(card.OverrideEnabled);
    }

    [Fact]
    public async Task AGameWithDlss_ShowsTheWholeCard()
    {
        var card = Card(new FakeDrsBackend(), new List<DlssSettingRecord>());
        await card.LoadAsync();

        Assert.True(card.ShowFullCard);
        Assert.False(card.ShowNotAvailable);
    }

    [Fact]
    public async Task AnOverrideStillHeld_KeepsTheWholeCard_SoRestoreCanBeReached()
    {
        // A patch took the game's DLSS away after the override was turned on.
        var records = new List<DlssSettingRecord> { new() { SettingId = 0x10E41E01, ExecutablePath = Exe } };
        var card = Card(new FakeDrsBackend(), records, probe: Result());
        await card.LoadAsync();

        Assert.True(card.ShowFullCard);
        Assert.True(card.CanRestore);
    }

    [Fact]
    public void ADriverWithSomethingNewer_SaysSoInOneSentence()
    {
        var p = DlssCardViewModel.Project(Result(
            shipped: new[] { Ship("Super Resolution", "310.1.0") },
            driver: new[] { Store("Super Resolution", "310.9.0", 20318464) }));

        Assert.True(p.DriverIsNewer);
        Assert.Equal("310.1.0", p.GameVersion);
        Assert.Equal("310.9.0", p.DriverVersion);
    }

    [Fact]
    public void AGameAlreadyOnTheDriversVersion_IsNotOfferedAnUpgrade()
    {
        var p = DlssCardViewModel.Project(Result(
            shipped: new[] { Ship("Super Resolution", "310.9.0") },
            driver: new[] { Store("Super Resolution", "310.9.0", 20318464) }));

        Assert.False(p.DriverIsNewer);
    }

    [Theory]
    // The trap: as strings, "310.7.128" sorts after "310.9.0", so a string compare would tell a
    // user their driver is older than the game when it is two releases newer.
    [InlineData("310.9.0", "310.7.128", 1)]
    [InlineData("310.7.128", "310.9.0", -1)]
    [InlineData("310.9.0", "310.9.0", 0)]
    [InlineData("2.3.4", "310.1.0", -1)]
    [InlineData("310.1.0", null, 1)]
    public void VersionsCompareNumerically_NotAsText(string? left, string? right, int expected)
    {
        Assert.Equal(expected, Math.Sign(DlssCardViewModel.Compare(left, right)));
    }

    [Fact]
    public void TheVersionShownIsTheOldestFeature_BecauseThatIsTheOneWithMostToGain()
    {
        var p = DlssCardViewModel.Project(Result(shipped: new[]
        {
            Ship("Super Resolution", "310.7.128"),
            Ship("Frame Generation", "310.1.0")
        }));

        Assert.Equal("310.1.0", p.GameVersion);
    }

    [Fact]
    public async Task TheVersionPairReadsAsBeforeAndAfter_NotAsProse()
    {
        // The whole point of the pair is that it needs no sentence around it. If this ever grows
        // words, the card has started explaining itself again.
        var card = Card(new FakeDrsBackend(), new List<DlssSettingRecord>(),
            probe: Result(
                shipped: new[] { Ship("Super Resolution", "310.1.0") },
                driver: new[] { Store("Super Resolution", "310.9.0", 20318464) }));
        await card.LoadAsync();

        Assert.Equal("310.1.0 → 310.9.0", card.VersionLine);
    }

    [Fact]
    public async Task AGameAlreadyCurrent_SaysSoInsteadOfShowingAnArrowToNowhere()
    {
        var card = Card(new FakeDrsBackend(), new List<DlssSettingRecord>(),
            probe: Result(
                shipped: new[] { Ship("Super Resolution", "310.9.0") },
                driver: new[] { Store("Super Resolution", "310.9.0", 20318464) }));
        await card.LoadAsync();

        Assert.Equal("310.9.0 (already current)", card.VersionLine);
    }

    // ---- What actually loaded last run ---------------------------------------------------------

    private static DlssLastRun Ran(string[] fromNvidia, string[] fromGame, string? gameVersion = "310.1.0") =>
        new() { FromNvidia = fromNvidia.ToList(), FromGame = fromGame.ToList(), GameVersion = gameVersion };

    private static readonly string[] None = Array.Empty<string>();

    private static async Task<DlssCardViewModel> Played(DlssLastRun? lastRun)
    {
        var game = new GameEntry { DlssLastRun = lastRun };
        var card = Card(new FakeDrsBackend(), new List<DlssSettingRecord>(), game: game);
        await card.LoadAsync();
        return card;
    }

    [Fact]
    public async Task BeforeTheGameHasBeenPlayed_TheLastRunLineSaysNotAvailable()
    {
        // Everything else on the card is read off disk. This is the only thing that needs a run,
        // and claiming it early would be inventing a result.
        var card = await Played(null);

        Assert.Equal(DlssCardViewModel.NoLastRun, card.LastRunLine);
    }

    [Fact]
    public async Task ARuntimeLoadedFromNvidia_IsTheWholePayoff()
    {
        var card = await Played(Ran(new[] { "310.9.0" }, None));

        Assert.Equal("Last run: loaded 310.9.0 from NVIDIA.", card.LastRunLine);
    }

    [Fact]
    public async Task TheGamesOwnRuntime_IsReportedWithoutCallingItAFailure()
    {
        // An intermediate load state, someone else's profile, or a genuine refusal all read the
        // same. The line says what was seen and stops.
        var card = await Played(Ran(None, new[] { "310.1.0" }));

        Assert.Equal("Last run: loaded 310.1.0 from the game's own files.", card.LastRunLine);
        Assert.DoesNotContain("fail", card.LastRunLine, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AMixOfSources_NamesBothRatherThanPickingOne()
    {
        var card = await Played(Ran(new[] { "310.9.0" }, new[] { "310.1.0" }));

        Assert.Equal(
            "Last run: loaded 310.9.0 from NVIDIA and 310.1.0 from the game's own files.",
            card.LastRunLine);
    }

    [Fact]
    public async Task AReadingFromBeforeAGamePatch_IsDroppedRatherThanShown()
    {
        // The probe reports the game shipping 310.1.0; the reading was taken when it shipped
        // 309.0.0, so it describes a setup that no longer exists.
        var card = await Played(Ran(new[] { "310.9.0" }, None, gameVersion: "309.0.0"));

        Assert.Equal(DlssCardViewModel.NoLastRun, card.LastRunLine);
    }

    [Fact]
    public async Task AReadingWithNoGameVersionRecorded_IsStillShown()
    {
        // Unknown-versus-known is not a patch. Discarding it would lose the only evidence the
        // override worked.
        var card = await Played(Ran(new[] { "310.9.0" }, None, gameVersion: null));

        Assert.Equal("Last run: loaded 310.9.0 from NVIDIA.", card.LastRunLine);
    }

    [Fact]
    public async Task SwitchingTheOverride_ForgetsWhatTheOldSetupDid()
    {
        var game = new GameEntry { DlssLastRun = Ran(new[] { "310.9.0" }, None) };
        var card = Card(new FakeDrsBackend(), new List<DlssSettingRecord>(), game: game);
        await card.LoadAsync();
        Assert.NotEqual(DlssCardViewModel.NoLastRun, card.LastRunLine);

        card.OverrideEnabled = true;
        await WaitForIdle(card);

        Assert.Equal(DlssCardViewModel.NoLastRun, card.LastRunLine);
        Assert.Null(game.DlssLastRun);
    }

    // ---- The switch --------------------------------------------------------------------------

    [Fact]
    public async Task SwitchingOn_WritesTheOverrideAndSavesImmediately()
    {
        // The right-click menu's card acts at once; the record is saved the moment the driver changes.
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");
        var records = new List<DlssSettingRecord>();
        int persisted = 0;

        var card = Card(driver, records, () => persisted++);
        await card.LoadAsync();
        card.OverrideEnabled = true;
        await WaitForIdle(card);

        Assert.True(card.OverrideEnabled);
        Assert.Equal(DlssProbeService.Settings.Length, records.Count);
        Assert.Equal(1, persisted);
        Assert.True(card.CanRestore);
    }

    [Fact]
    public async Task SwitchingOff_PutsItBack()
    {
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");
        var records = new List<DlssSettingRecord>();

        var card = Card(driver, records);
        await card.LoadAsync();
        card.OverrideEnabled = true;
        await WaitForIdle(card);

        card.OverrideEnabled = false;
        await WaitForIdle(card);

        Assert.False(card.OverrideEnabled);
        Assert.Empty(records);
    }

    [Fact]
    public async Task TheSwitchReflectsWhetherTrayTriggerOwnsAnything()
    {
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");

        var card = Card(driver, new List<DlssSettingRecord>());
        await card.LoadAsync();

        Assert.False(card.OverrideEnabled);
        Assert.False(card.CanRestore);
    }

    [Fact]
    public async Task WhenTheDriverRefuses_NothingIsRecordedAndItIsSaidInTrayTriggersWords()
    {
        var driver = new FakeDrsBackend { SaveError = "NVAPI_ACCESS_DENIED" };
        driver.AddProfile("game.exe", "Test Game");
        var records = new List<DlssSettingRecord>();

        var card = Card(driver, records);
        await card.LoadAsync();
        card.OverrideEnabled = true;
        await WaitForIdle(card);

        Assert.False(card.OverrideEnabled);
        Assert.Empty(records);
        // The driver's own status goes to the log; the card says what didn't happen.
        Assert.Equal("Couldn't apply the DLSS Override. The log has the details.", card.Status);
        Assert.DoesNotContain("NVAPI", card.Status);
    }

    [Fact]
    public async Task WhenTheValuesDoNotReadBack_TheCardDoesNotClaimItWorked()
    {
        var driver = new FakeDrsBackend();
        var profile = driver.AddProfile("game.exe", "Test Game");
        driver.AfterSave = () => profile.Settings.Clear();

        var card = Card(driver, new List<DlssSettingRecord>());
        await card.LoadAsync();
        card.OverrideEnabled = true;
        await WaitForIdle(card);

        Assert.Contains("did not report it back", card.Status);
    }

    [Fact]
    public async Task Restore_PutsBackWhatWasCaptured()
    {
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");
        var records = new List<DlssSettingRecord>();

        var card = Card(driver, records);
        await card.LoadAsync();
        card.OverrideEnabled = true;
        await WaitForIdle(card);

        await ((AsyncRelayCommand)card.RestoreCommand).ExecuteAsync();

        Assert.Empty(records);
        Assert.False(card.HasStatus);   // it worked, and the switch says so
    }

    [Fact]
    public async Task RestoreThatCannotReachTheDriver_KeepsEveryRecord_SoItCanBeTriedAgain()
    {
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");
        var records = new List<DlssSettingRecord>();
        int persisted = 0;

        var card = Card(driver, records, () => persisted++);
        await card.LoadAsync();
        card.OverrideEnabled = true;
        await WaitForIdle(card);
        int held = records.Count;
        Assert.True(held > 0);

        driver.OpenError = "no NVIDIA display driver";
        await ((AsyncRelayCommand)card.RestoreCommand).ExecuteAsync();

        Assert.Equal(held, records.Count);
        Assert.True(card.OverrideEnabled);
        Assert.True(card.HasStatus);

        driver.OpenError = null;
        await ((AsyncRelayCommand)card.RestoreCommand).ExecuteAsync();
        Assert.Empty(records);
    }

    [Fact]
    public async Task APresetChangeThatCannotReachTheDriver_KeepsTheRecordsAndThePreset()
    {
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");
        var records = new List<DlssSettingRecord>();
        var game = new GameEntry();

        var card = Card(driver, records, game: game);
        await card.LoadAsync();
        card.OverrideEnabled = true;
        await WaitForIdle(card);
        int held = records.Count;
        var preset = game.DlssPreset;

        driver.OpenError = "no NVIDIA display driver";
        await card.SetPresetAsync(preset == DlssPresetChoice.Default ? DlssPresetChoice.Recommended : DlssPresetChoice.Default);

        Assert.Equal(held, records.Count);
        Assert.Equal(preset, game.DlssPreset);
    }

    [Fact]
    public async Task AnOverrideStillHeld_CanBeSwitchedOff_EvenThoughTheGameNoLongerShipsDlss()
    {
        // The switch is what the Edit Game card has to take it off with: no Restore button sits beside it.
        var records = new List<DlssSettingRecord> { new() { SettingId = 0x10E41E01, ExecutablePath = Exe } };
        var held = Card(new FakeDrsBackend(), records, probe: Result());
        await held.LoadAsync();
        Assert.False(held.CanEnable);
        Assert.True(held.CanToggleOverride);

        var none = Card(new FakeDrsBackend(), new List<DlssSettingRecord>(), probe: Result());
        await none.LoadAsync();
        Assert.False(none.CanToggleOverride);
    }

    // ---- What the card shows --------------------------------------------------------------------

    [Fact]
    public void WithNoNvidiaDriver_TheCardStaysHidden_WhateverTheGameShips()
    {
        var p = DlssCardViewModel.Project(
            Result(shipped: new[] { Ship("Super Resolution", "310.1.0") }) with { DriverAvailable = false });

        Assert.False(p.HasDriver);
        Assert.False(p.HasDlss);
    }

    [Fact]
    public void TheVersionPair_IsForOneFeature_NotTheOldestOfOneAgainstTheNewestOfAnother()
    {
        var p = DlssCardViewModel.Project(Result(
            shipped: new[] { Ship("Super Resolution", "310.2.0"), Ship("Frame Generation", "310.1.0") },
            driver: new[] { Store("Super Resolution", "310.1.0", 20316416), Store("Frame Generation", "310.4.0", 20317184) }));

        Assert.Equal("310.1.0", p.GameVersion);
        Assert.Equal("310.4.0", p.DriverVersion);

        var srOnly = DlssCardViewModel.Project(Result(
            shipped: new[] { Ship("Super Resolution", "310.2.0") },
            driver: new[] { Store("Super Resolution", "310.1.0", 20316416), Store("Frame Generation", "310.4.0", 20317184) }));

        Assert.Equal("310.1.0", srOnly.DriverVersion);
        Assert.False(srOnly.DriverIsNewer);
    }

    // ---- The switch shows what TrayTrigger holds ------------------------------------------------

    private static uint SrPreset => DlssProbeService.Settings.First(d => d.FeatureCode == "SR" && d.Name.Contains("Preset")).Id;

    private static async Task<(DlssCardViewModel Card, FakeDrsBackend Driver, FakeDrsBackend.FakeProfile Profile, GameEntry Game)> SwitchedOn()
    {
        var driver = new FakeDrsBackend();
        var profile = driver.AddProfile("game.exe", "Test Game");
        var game = new GameEntry();
        var card = Card(driver, game.DlssSettings, game: game);
        await card.LoadAsync();
        card.OverrideEnabled = true;
        await WaitForIdle(card);
        return (card, driver, profile, game);
    }

    /// <summary>The dialog reopened: a new card over the same game and driver.</summary>
    private static async Task<DlssCardViewModel> Reopened(FakeDrsBackend driver, GameEntry game)
    {
        var card = Card(driver, game.DlssSettings, game: game);
        await card.LoadAsync();
        return card;
    }

    [Fact]
    public async Task ReopeningTheDialog_ShowsTheSwitchOn()
    {
        var (_, driver, _, game) = await SwitchedOn();

        Assert.True((await Reopened(driver, game)).OverrideEnabled);
    }

    [Fact]
    public async Task WhenSomethingElseHasChangedASetting_TheSwitchStaysOn_AndUntickingLetsGoOfIt()
    {
        // NVIDIA App turns Frame Generation off for a game that has none. That is not the user
        // switching the override off, so the switch does not move.
        var (_, driver, profile, game) = await SwitchedOn();
        profile.Settings[SrPreset] = (0x0000000D, false);   // NVIDIA App, Profile Inspector...

        var card = await Reopened(driver, game);
        Assert.True(card.OverrideEnabled);

        card.OverrideEnabled = false;
        await WaitForIdle(card);

        Assert.False(card.OverrideEnabled);
        Assert.Empty(game.DlssSettings);
        Assert.Equal(0x0000000Du, profile.Settings[SrPreset].Value);   // theirs, left alone
    }

    [Fact]
    public async Task WhenTheWholeProfileIsGone_TheSwitchStaysOn_BecauseTheNextLaunchPutsItBack()
    {
        var (_, driver, _, game) = await SwitchedOn();
        driver.Profiles.Remove("game.exe");   // a clean driver install

        Assert.True((await Reopened(driver, game)).OverrideEnabled);
    }

    [Fact]
    public async Task Restore_HandsAStrangersSettingsBack_AndLeavesNothingHeld()
    {
        var (_, driver, profile, game) = await SwitchedOn();
        profile.Settings[SrPreset] = (0x0000000D, false);
        var card = await Reopened(driver, game);

        await ((AsyncRelayCommand)card.RestoreCommand).ExecuteAsync();

        Assert.Empty(game.DlssSettings);
        Assert.False(card.OverrideEnabled);
        Assert.False(card.CanRestore);
        Assert.Equal(0x0000000Du, profile.Settings[SrPreset].Value);
    }

    // ---- Last run names the features ----------------------------------------------------------

    [Fact]
    public async Task LastRun_NamesWhichFeatureLoadedFromWhere()
    {
        var last = Ran(new[] { "310.9.0" }, new[] { "310.4.0" });
        last.Runtimes =
        [
            new() { Feature = "Super Resolution", Version = "310.9.0", FromNvidia = true },
            new() { Feature = "Ray Reconstruction", Version = "310.9.0", FromNvidia = true },
            new() { Feature = "Frame Generation", Version = "310.4.0", FromNvidia = false }
        ];

        var card = await Played(last);

        Assert.Equal(
            "Last run: loaded Super Resolution and Ray Reconstruction 310.9.0 from NVIDIA; Frame Generation 310.4.0 from the game's own files.",
            card.LastRunLine);
    }

    [Fact]
    public async Task LastRun_NamesThreeFeaturesTogether_WhenTheyShareASource()
    {
        var last = Ran(new[] { "310.9.0" }, None);
        last.Runtimes =
        [
            new() { Feature = "Super Resolution", Version = "310.9.0", FromNvidia = true },
            new() { Feature = "Ray Reconstruction", Version = "310.9.0", FromNvidia = true },
            new() { Feature = "Frame Generation", Version = "310.9.0", FromNvidia = true }
        ];

        var card = await Played(last);

        Assert.Equal("Last run: loaded Super Resolution, Ray Reconstruction and Frame Generation 310.9.0 from NVIDIA.", card.LastRunLine);
    }

    // ---- The preset choice --------------------------------------------------------------------

    [Fact]
    public async Task ASwitchedOnGame_WritesRecommendedPresets_ByDefault()
    {
        var (card, _, profile, game) = await SwitchedOn();

        Assert.Equal(DlssPresetChoice.Recommended, card.SelectedPreset);
        Assert.Equal(0x00FFFFFFu, profile.Settings[SrPreset].Value);
        Assert.Equal(6, game.DlssSettings.Count);
    }

    [Fact]
    public async Task ChoosingDefaultWhileOn_HandsBackThePresets_AndKeepsTheVersionOverride()
    {
        var (card, _, profile, game) = await SwitchedOn();
        profile.Settings[SrPreset] = (0x00FFFFFF, false);

        await card.SetPresetAsync(DlssPresetChoice.Default);

        Assert.Equal(DlssPresetChoice.Default, game.DlssPreset);
        Assert.False(profile.Settings.ContainsKey(SrPreset));
        Assert.True(card.OverrideEnabled);
        Assert.DoesNotContain(game.DlssSettings, r => r.SettingId == SrPreset);
        Assert.Equal(3, game.DlssSettings.Count);
        Assert.Equal(1u, profile.Settings[0x10E41E01].Value);
    }

    [Fact]
    public async Task ChoosingRecommendedAgain_WritesThePresetsBack()
    {
        var (card, _, profile, game) = await SwitchedOn();
        await card.SetPresetAsync(DlssPresetChoice.Default);

        await card.SetPresetAsync(DlssPresetChoice.Recommended);

        Assert.Equal(0x00FFFFFFu, profile.Settings[SrPreset].Value);
        Assert.Equal(6, game.DlssSettings.Count);
    }

    [Fact]
    public async Task ChoosingDefaultBeforeSwitchingOn_WritesNoPresets()
    {
        var driver = new FakeDrsBackend();
        var profile = driver.AddProfile("game.exe", "Test Game");
        var game = new GameEntry();
        var card = Card(driver, game.DlssSettings, game: game);
        await card.LoadAsync();

        await card.SetPresetAsync(DlssPresetChoice.Default);
        card.OverrideEnabled = true;
        await WaitForIdle(card);

        Assert.True(card.OverrideEnabled);
        Assert.False(profile.Settings.ContainsKey(SrPreset));
        Assert.Equal(3, game.DlssSettings.Count);
    }

    [Fact]
    public async Task ChoosingDefault_WhenAPresetCannotBeHandedBack_KeepsOwningIt()
    {
        var (card, _, profile, game) = await SwitchedOn();
        // The driver refuses to delete this value (NVIDIA holds one of its own beneath ours).
        profile.HiddenPredefined[SrPreset] = 0x00000001;

        await card.SetPresetAsync(DlssPresetChoice.Default);

        // The new apply no longer writes the preset, but the old value is still there and still ours to undo.
        Assert.Contains(game.DlssSettings, r => r.SettingId == SrPreset);
        Assert.Equal(0x00FFFFFFu, profile.Settings[SrPreset].Value);
    }

    [Fact]
    public async Task UndoingADefaultOverride_LeavesAPresetSomeoneElseSet()
    {
        var (card, _, profile, game) = await SwitchedOn();
        await card.SetPresetAsync(DlssPresetChoice.Default);
        profile.Settings[SrPreset] = (0x0000000D, false);   // NVIDIA App, afterwards

        await ((AsyncRelayCommand)card.RestoreCommand).ExecuteAsync();

        Assert.Empty(game.DlssSettings);
        Assert.Equal(0x0000000Du, profile.Settings[SrPreset].Value);
    }

    // ---- Loading -----------------------------------------------------------------------------

    [Fact]
    public void ConstructingTheCard_NeverTouchesTheDriver()
    {
        var card = new DlssCardViewModel(Exe);

        Assert.False(card.IsVisible);
        Assert.Empty(card.VersionLine);
    }

    [Fact]
    public async Task WithNoExecutable_TheCardStaysHidden()
    {
        var card = new DlssCardViewModel(null);

        await card.LoadAsync();

        Assert.False(card.IsVisible);
    }

    /// <summary>
    /// The switch starts its work without awaiting - a property setter cannot - so a test has to
    /// wait for it to settle.
    /// </summary>
    private static async Task WaitForIdle(DlssCardViewModel card)
    {
        for (int i = 0; i < 200 && card.IsBusy; i++) await Task.Delay(5);
        await Task.Yield();
    }

    // ---- Game Details: waits for Save ---------------------------------------------------------

    private static DlssCardViewModel EditorCard(FakeDrsBackend driver, List<DlssSettingRecord> records, GameEntry game, Action? persist = null) =>
        new(Exe, "Test Game", records, persist, new DlssOverrideService(driver),
            (_, _) => Result(shipped: new[] { Ship("Super Resolution", "310.1.0") }), game) { WaitsForSave = true };

    [Fact]
    public async Task InGameDetails_TheSwitchWaitsForSave_AndDiscardLeavesTheDriverAlone()
    {
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");
        var records = new List<DlssSettingRecord>();
        int persisted = 0;
        var card = EditorCard(driver, records, new GameEntry { Id = "g1" }, () => persisted++);
        await card.LoadAsync();

        card.OverrideEnabled = true;

        Assert.True(card.OverrideEnabled);
        Assert.NotEqual(string.Empty, card.PendingState);
        Assert.Empty(records);
        Assert.Equal(0, driver.SaveCount);
        Assert.Equal(0, persisted);

        // Ticked back: nothing is waiting any more.
        card.OverrideEnabled = false;
        Assert.Equal(string.Empty, card.PendingState);
        Assert.Equal(0, driver.SaveCount);
    }

    /// <summary>The preset is only written with the override: greyed out while it is off, still showing what will apply.</summary>
    [Fact]
    public async Task ThePreset_IsGreyedOutWhileTheOverrideIsOff_AndTheLastRunLineHidden()
    {
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");
        var card = EditorCard(driver, new List<DlssSettingRecord>(), new GameEntry { Id = "g9" });
        await card.LoadAsync();

        Assert.False(card.CanChoosePreset);
        Assert.False(card.ShowLastRun);
        Assert.Equal(DlssPresetChoice.Recommended, card.SelectedPreset);
        Assert.StartsWith("Used once the override is on", card.PresetHint);

        card.OverrideEnabled = true;
        Assert.True(card.CanChoosePreset);
        Assert.True(card.ShowLastRun);
        Assert.StartsWith("Uses NVIDIA's preset", card.PresetHint);
    }

    [Fact]
    public async Task InGameDetails_SaveWritesTheOverride_ThenRestoreAndSaveTakesItOff()
    {
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");
        var records = new List<DlssSettingRecord>();
        var game = new GameEntry { Id = "g2" };
        var card = EditorCard(driver, records, game);
        await card.LoadAsync();

        card.SelectedPreset = DlssPresetChoice.Default;
        card.OverrideEnabled = true;
        Assert.Equal(DlssPresetChoice.Recommended, game.DlssPreset);
        await card.CommitAsync();

        Assert.NotEmpty(records);
        Assert.Equal(DlssPresetChoice.Default, game.DlssPreset);
        Assert.Equal(string.Empty, card.PendingState);

        card.RestoreCommand.Execute(null);
        Assert.False(card.OverrideEnabled);
        Assert.NotEmpty(records);
        await card.CommitAsync();

        Assert.Empty(records);
        Assert.False(card.OverrideEnabled);
    }

    [Fact]
    public async Task InGameDetails_ANewCardForTheGame_WaitsForTheSaveStillWriting()
    {
        var driver = new FakeDrsBackend();
        driver.AddProfile("game.exe", "Test Game");
        var records = new List<DlssSettingRecord>();
        var game = new GameEntry { Id = "g3" };
        var card = EditorCard(driver, records, game);
        await card.LoadAsync();
        card.OverrideEnabled = true;

        var saving = card.CommitAsync();
        var next = EditorCard(driver, records, game);
        await next.LoadAsync();
        await saving;

        Assert.True(next.OverrideEnabled);
        Assert.Null(DlssCardViewModel.CommitFor("g3"));
    }

}
