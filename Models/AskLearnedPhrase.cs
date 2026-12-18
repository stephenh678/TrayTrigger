using System;

namespace TrayTrigger.Models;

/// <summary>One piece of wording Smart Search learned on this PC: what was typed, and the line it turned out to mean.</summary>
public sealed class AskLearnedPhrase
{
    /// <summary>The typed words, cleaned (lower case, no punctuation).</summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>A phrase Ask understands that gives the same line ("hdr on the witcher 3 wild hunt").</summary>
    public string Phrase { get; set; } = string.Empty;
    /// <summary>The line's key, so the same line is picked when the phrase gives several.</summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>The line's title when it was learned, for the list in Settings.</summary>
    public string Title { get; set; } = string.Empty;
    public DateTime LearnedUtc { get; set; }
    /// <summary>
    /// How many times it was picked for these words in a row. A line that runs straight away (play, launch) runs on
    /// Enter only from the second; after one pick it comes first as "Did you mean", so one misclick isn't learned.
    /// </summary>
    public int Picks { get; set; }
}
