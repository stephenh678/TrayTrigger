using System.Linq;
using System.Windows.Controls;
using TrayTrigger.Views;

namespace TrayTrigger.Tests;

/// <summary>The right-click menus on a game or tool result in Search everything: the first group of the Library's and the
/// Tools page's menus, and never anything that removes or renames.</summary>
public class SearchResultMenuTests
{
    private static ContextMenu Menu(GlobalSearchOverlay overlay, string key) => (ContextMenu)overlay.Resources[key];

    [Fact]
    public void BothMenus_ArePlayOrLaunchFirst_AndCarryNoRemoveOrRename()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var overlay = new GlobalSearchOverlay();
            var game = Menu(overlay, "GameResultMenu").Items.OfType<MenuItem>().Select(m => m.Header?.ToString()).ToList();
            var tool = Menu(overlay, "ToolResultMenu").Items.OfType<MenuItem>().Select(m => m.Header?.ToString()).ToList();

            Assert.Equal("Play", game[0]);
            Assert.Equal("Launch", tool[0]);
            Assert.Contains("Play Without Changes", game);
            Assert.Contains("Game Details", game);
            Assert.Contains("Edit Game...", game);
            Assert.Contains("Edit Tool...", tool);
            Assert.DoesNotContain(game.Concat(tool), h => h != null && (h.Contains("Remove from") && h.Contains("Library") || h.Contains("Remove from Tools") || h.Contains("Rename")));
        });
    }

    [Fact]
    public void AResultThatIsNotACardOrATool_HasNoMenu()
    {
        StartupSmokeTests.WithAppResources(_ =>
        {
            var overlay = new GlobalSearchOverlay
            {
                Search = _ => [new GlobalGroup("Games", [new GlobalHit(GlobalHitKind.Game, "Doom", "Shooter", string.Empty, "doom")])],
            };
            overlay.Open();
            overlay.SetQuery("doom");

            var list = (StackPanel)overlay.FindName("ResultsList");
            var row = list.Children.OfType<Button>().Single();
            Assert.Null(row.ContextMenu);
        });
    }
}
