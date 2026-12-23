namespace TrayTrigger.Services.Ask;

/// <summary>"What can I ask?": examples by area. Every line here is a phrasing test too (AskPhrasingTests), so it can't drift from what works.</summary>
internal static class AskExamples
{
    internal static readonly (string Area, string[] Lines)[] Areas =
    [
        ("Play", ["play witcher", "play witcher?  (shows what changes first)", "play last game", "play something co-op", "play without changes doom"]),
        ("While playing", ["suspend", "what's changed?", "put back now", "close game"]),
        ("A game's settings", ["profile aggressive for doom", "hdr on for this game", "cores auto for rdr2", "dlss on cyberpunk", "favorite hades", "hide doom"]),
        ("TrayTrigger's settings", ["controller on", "debug on", "theme abyssal", "text size 115", "betas on", "check for updates"]),
        ("System tweaks", ["is hags on?", "hags off", "mouse acceleration off", "game mode on"]),
        ("Questions", ["stats this week", "how long rdr2 this month", "most played", "what changed last night", "is my pc back to normal", "biggest games", "my gpu"]),
        ("Problems", ["my game stutters", "doom won't start", "sound comes out of my tv", "screen looks washed out", "where did my game go"]),
        ("Facts", ["does witcher support hdr", "games with anti-cheat", "which store is doom from"]),
        ("Going places", ["open settings", "play stats", "help hdr", "couch time", "back to desktop"]),
        ("Follow-ups", ["and doom?  (the last command for another game)", "undo", "play it"]),
    ];

    internal static AskReply Reply()
    {
        var r = AskReply.Smart("Here's what you can ask");
        r.Line("Press one to try it, or type your own.", AskTone.Muted);
        foreach (var (area, lines) in Areas)
            r.List(area, lines, fill: true);
        r.Line("Each line says what Enter will do. A setting changes at once, with its switch or other choices there to set it back; force closing or removing a game asks first.", AskTone.Muted);
        return r;
    }
}
