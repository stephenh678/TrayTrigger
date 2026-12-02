using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>
/// The update dialog lists each release-note bullet's bold title (from the Highlights release.yml copies out of
/// CHANGELOG) rather than every paragraph, and leaves out the folded commit list.
/// </summary>
public class UpdateDialogNotesTests
{
    [Fact]
    public void Titles_AreTheBoldHeadlines_InOrder_WithoutTheCommitList()
    {
        string body = "## Highlights\r\n- **Media tab** - trailers.\r\n\r\n- **More than one category** - tabs.\r\n* **Close only** - prompt.\r\n"
                    + "Plain line\r\n<details><summary>All changes</summary>\r\n- **Not a headline** - a commit\r\n</details>";
        Assert.Equal(["Media tab", "More than one category", "Close only"], UpdateDialog.ReleaseNoteTitles(body));
    }

    [Fact]
    public void NotesWithoutBoldTitles_GiveNone_SoTheFullTextShows()
    {
        Assert.Empty(UpdateDialog.ReleaseNoteTitles("### Highlights:\n• One thing\n• Another"));
    }
}
