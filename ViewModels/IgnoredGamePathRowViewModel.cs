using TrayTrigger.Models;

namespace TrayTrigger.ViewModels;

/// <summary>One row in Settings' list of permanently-ignored game candidate paths.</summary>
public class IgnoredGamePathRowViewModel : ViewModelBase
{
    public IgnoredGamePath Model { get; }
    public string Name => Model.Name;
    public string DisplayPath => Model.ExePath
        ?? (Model.FolderPath != null ? $"Folder {Model.FolderPath} (and everything under it)" : null)
        ?? (Model.SteamAppId != null ? $"Steam App ID {Model.SteamAppId}" : null)
        ?? (Model.GogGameId != null ? $"GOG GameId {Model.GogGameId}" : null)
        ?? (Model.EaContentId != null ? $"EA ContentId {Model.EaContentId}" : null)
        ?? (Model.EpicAppName != null ? $"Epic AppName {Model.EpicAppName}" : null)
        ?? (Model.UbisoftGameId != null ? $"Ubisoft GameId {Model.UbisoftGameId}" : null)
        ?? (Model.BattleNetUid != null ? $"Battle.net uid {Model.BattleNetUid}" : null)
        ?? (Model.RockstarGameId != null ? $"Rockstar game {Model.RockstarGameId}" : null)
        ?? (Model.AmazonGameId != null ? $"Amazon Games product {Model.AmazonGameId}" : null)
        ?? (Model.ItchGameId != null ? $"itch.io game {Model.ItchGameId}" : null)
        ?? $"Xbox {Model.XboxAumid}";

    public IgnoredGamePathRowViewModel(IgnoredGamePath model)
    {
        Model = model;
    }
}
