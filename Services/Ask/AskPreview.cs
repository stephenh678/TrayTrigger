using System.Collections.Generic;
using System.Linq;
using TrayTrigger.Models;

namespace TrayTrigger.Services.Ask;

/// <summary>
/// "play witcher?": what launching the game changes, as a timeline - before, while playing, after it exits -
/// read from its settings, its profile's tweaks and the tools set to act with games. Nothing runs. A row
/// TrayTrigger doesn't put back says so in its After column.
/// </summary>
internal static class AskPreview
{
    /// <param name="nvidia">Whether this PC has NVIDIA's driver: without it the profile's NVIDIA steps do nothing. Null: as this PC is.</param>
    internal static AskReply For(IAskHost host, AskGame game, bool? nvidia = null)
    {
        bool hasNvidia = nvidia ?? ViewModels.GameCardViewModel.NvidiaDriverPresent;
        var e = game.Entry;
        var s = host.Settings;
        var rows = new List<AskTimelineRow>();

        if (e.PerformanceProfile != PerformanceProfileMode.Off)
        {
            var o = s.OptimizedProfileTweaks;
            if (o.PowerPlanEnabled) rows.Add(new("Power plan", "Yours", "Ultimate Performance", "Yours again"));
            if (o.GpuPreferenceEnabled) rows.Add(new("Graphics card for the game", "Windows decides", "High performance GPU", "Windows decides"));
            if (hasNvidia && o.NvidiaMaxPerformanceEnabled) rows.Add(new("NVIDIA power", "As set", "Prefer maximum performance", "As set"));
            if (o.PowerThrottlingExemptEnabled) rows.Add(new("Power throttling", "On for the game", "Off for the game", "On"));
            if (o.DoNotDisturbEnabled) rows.Add(new("Notifications", "As set", "Do not disturb", "As set"));
            if (o.UnmuteAudioEnabled) rows.Add(new("Sound", "As set", "Unmuted", "As set"));
            if (hasNvidia && o.FrameCapEnabled) rows.Add(new("Frame cap", "None", "Just under your display's refresh rate", "None"));
            if (o.HdrEnabled && e.Hdr == HdrMode.ProfileDefault) rows.Add(new("HDR", "As now", "On", "As before"));
            if (o.AutoHdrEnabled && e.AutoHdr == HdrMode.ProfileDefault) rows.Add(new("Auto HDR", "As now", "On", "As before"));
            if (e.PerformanceProfile == PerformanceProfileMode.Aggressive)
            {
                var a = s.AggressiveProfileTweaks;
                if (a.SystemResponsivenessEnabled) rows.Add(new("Background tasks' share", "Windows' default", "Games first", "Windows' default"));
                if (a.MmcssGamesPriorityEnabled) rows.Add(new("Game scheduling", "Default", "Games priority", "Default"));
                if (a.AboveNormalPriorityEnabled) rows.Add(new("Game priority", "Normal", "Above normal", "Ends with the game", PutBack: true));
                if (a.TimerResolutionEnabled) rows.Add(new("Timer resolution", "Default", "Fine", "Default"));
                if (a.DefenderExclusionEnabled) rows.Add(new("Defender's scan of the game's program", "Scanned", "Skipped", "Scanned"));
                if (hasNvidia && a.ResizableBarEnabled) rows.Add(new("Resizable BAR (NVIDIA profile)", "As set", "On", "As set"));
            }
        }
        if (e.Hdr != HdrMode.ProfileDefault) rows.Add(new("HDR", "As now", e.Hdr == HdrMode.On ? "On" : "Off", "As before"));
        if (e.AutoHdr != HdrMode.ProfileDefault) rows.Add(new("Auto HDR", "As now", e.AutoHdr == HdrMode.On ? "On" : "Off", "As before"));
        if (e.CpuAffinity != CpuAffinityMode.Default) rows.Add(new("CPU cores for the game", "All", AskCatalogue.CoresLabel(e.CpuAffinity), "Ends with the game"));
        if (game.Card is ViewModels.GameCardViewModel { DlssOverrideOn: true }) rows.Add(new("DLSS", "The game's own", "Newest (driver override)", "Stays on for this game", PutBack: false));
        if (!string.IsNullOrEmpty(e.DisplayMonitorId) && e.MakeMainDisplay) rows.Add(new("Main display", "As now", "The game's monitor", "As before"));
        if (e.DisplayWidth > 0 && e.DisplayHeight > 0) rows.Add(new("Resolution", "As now", $"{e.DisplayWidth} × {e.DisplayHeight}" + (e.DisplayRefreshHz > 0 ? $" at {e.DisplayRefreshHz} Hz" : string.Empty), "As before"));
        else if (e.DisplayRefreshHz > 0) rows.Add(new("Refresh rate", "As now", $"{e.DisplayRefreshHz} Hz", "As before"));
        if (e.DimOtherScreens) rows.Add(new("Other screens", "Lit", "Dimmed", "Lit"));
        if (e.KeepMouseOnGameScreen) rows.Add(new("Mouse", "Free", "Kept on the game's screen", "Free"));
        if (!string.IsNullOrEmpty(e.AudioOutputDeviceId)) rows.Add(new("Sound output", "As now", "The device set in Edit Game", "As before"));
        if (!string.IsNullOrEmpty(e.AudioInputDeviceId)) rows.Add(new("Microphone", "As now", "The device set in Edit Game", "As before"));

        foreach (var tool in host.Tools.Select(t => t.Entry).Where(t => ToolCatalog.AppliesToGame(t, e)))
        {
            if (ToolCatalog.ClosesForGames(tool))
                rows.Add(new(tool.Name, "Running", "Closed", tool.ReopenAfterGames ? "Opened again" : "Left closed", PutBack: tool.ReopenAfterGames));
            else if (ToolCatalog.StartsWithGames(tool))
                rows.Add(new(tool.Name, "-", "Started" + (tool.WaitBeforeGame ? $" ({tool.WaitBeforeGameSeconds} s before the game)" : string.Empty), tool.CloseAfterGames ? "Closed" : "Left running", PutBack: tool.CloseAfterGames));
        }
        // The script the launch runs: the game's own, else the default one from Settings.
        bool scriptsOn = s.EnableGameScripts;
        if (scriptsOn && GameScriptService.ResolvePreLaunch(e, s.ScriptDefaults) is { } before) rows.Add(new("Script before launch", "-", System.IO.Path.GetFileName(before.Path), "-", PutBack: false));
        if (scriptsOn && GameScriptService.ResolvePostExit(e, s.ScriptDefaults) is { } after) rows.Add(new("Script after exit", "-", "-", System.IO.Path.GetFileName(after.Path), PutBack: false));
        if (e.CloseLauncherOnExit) rows.Add(new("Store launcher", "As now", "-", "Closed", PutBack: false));
        if (e.RunAsAdmin) rows.Add(new("Runs as administrator", "-", "Yes (Windows asks)", "-", PutBack: false));

        string title = game.IsRunning ? $"What {game.Name} changed" : $"Playing {game.Name}: what changes";
        var reply = AskReply.Game(game.Name, title).Open(() => host.OpenDetails(game));
        reply.Fact("Profile", e.PerformanceProfile.ToString());
        reply.Subject = game;
        if (rows.Count == 0)
        {
            reply.Line("Nothing: it starts as it is, with no profile, display, sound or tool changes.");
        }
        else
        {
            reply.Timeline = rows;
            int kept = rows.Count(r => !r.PutBack);
            reply.Line(kept == 0 ? "Everything is put back when it exits." : $"Everything else is put back when it exits; {EnglishText.Count(kept, "row")} say{(kept == 1 ? "s" : string.Empty)} what stays.", kept == 0 ? AskTone.Good : AskTone.Muted);
        }
        if (!game.IsRunning)
        {
            // Starting a game is a change: only its own link does it, never Enter in the empty box or a yes.
            reply.Button("Play", () => AskCatalogue.PlayItem(host, game, false).Run!());
            reply.Button("Play Without Changes", () => AskCatalogue.PlayItem(host, game, true).Run!());
            reply.AlsoOffer("Its profile", "setting", () => { host.EditGame(game, "Performance"); return null; });
        }
        return reply;
    }
}
