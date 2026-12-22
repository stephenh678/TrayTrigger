using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using TrayTrigger.Models;
using TrayTrigger.Services;
using TrayTrigger.Views;

namespace TrayTrigger.ViewModels;

/// <summary>Changing a game's executable, icon, cover and Steam id, and fetching its metadata and art.</summary>
public partial class LibraryViewModel
{
    public void RelocateGame(GameCardViewModel card)
    {
        var dialog = new OpenFileDialog
        {
            Title = $"Locate Game Executable for {card.Name}",
            Filter = "Executables (*.exe)|*.exe|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        // The old path may no longer exist, so this opens at the nearest folder above it that does.
        DialogStartLocation.ForFile(dialog, card.Game.ExecutablePath, card.Game.WorkingDirectory);

        if (FileDialogCloak.Show(dialog) == true)
        {
            card.Game.ExecutablePath = dialog.FileName;
            if (string.IsNullOrWhiteSpace(card.Game.WorkingDirectory) || !Directory.Exists(card.Game.WorkingDirectory))
            {
                card.Game.WorkingDirectory = Path.GetDirectoryName(dialog.FileName) ?? string.Empty;
            }

            string newIcon = _iconExtractorService.ExtractAndCacheIcon(card.Game.Id, dialog.FileName, card.Game.Name);
            if (!string.IsNullOrEmpty(newIcon))
            {
                card.Game.IconPath = newIcon;
                card.Game.HasCustomIcon = false;
            }

            card.RefreshProperties();
            SaveLibrary();
            UpdateHotkeys();
            LoggingService.Info("Library", $"'{card.Name}' relocated to '{dialog.FileName}'.");
            StatusMessage = $"Updated the location for \"{card.Name}\".";
        }
    }

    public void ChangeGameIcon(GameCardViewModel card)
    {
        var dialog = new OpenFileDialog
        {
            Title = $"Select Icon for \"{card.Name}\"",
            Filter = "Image & Icon Files (*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.exe)|*.ico;*.png;*.jpg;*.jpeg;*.bmp;*.exe|All Files (*.*)|*.*",
            CheckFileExists = true
        };

        if (FileDialogCloak.Show(dialog) == true)
        {
            string cachedIcon = _iconExtractorService.ExtractAndCacheIcon(card.Game.Id, dialog.FileName, card.Game.Name);
            if (!string.IsNullOrEmpty(cachedIcon))
            {
                var changed = LibraryChanges.DescribeArtChosen(card.Name, "icon", card.Game.HasCustomIcon);
                ActivityService.Add(ActivityLevel.Change, changed.Text, subject: card.Name, detail: changed.Detail);
                card.Game.IconPath = cachedIcon;
                card.Game.HasCustomIcon = true;
                card.RefreshProperties();
                SaveLibrary();
                LoggingService.Info("Library", $"'{card.Name}' icon updated from '{dialog.FileName}'.");
                StatusMessage = $"Updated the icon for \"{card.Name}\".";
            }
        }
    }

    public void ChangeGameCover(GameCardViewModel card)
    {
        var dialog = new OpenFileDialog
        {
            Title = $"Select Poster Artwork for \"{card.Name}\" (600×900 recommended)",
            Filter = "Image Files (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp|All Files (*.*)|*.*",
            CheckFileExists = true
        };

        if (FileDialogCloak.Show(dialog) == true) UseAsCover(card, dialog.FileName);
    }

    /// <summary>Makes a picture the player chose the game's poster, once its crop is settled; cancelling that leaves everything as it was.</summary>
    internal void UseAsCover(GameCardViewModel card, string file)
    {
        string coversDir = _storageService.CoversDirectory;
        string? kept = null;
        try
        {
            if (!Directory.Exists(coversDir)) Directory.CreateDirectory(coversDir);

            string picked = file;
            string? original = null;
            if (IconExtractorService.LoadBitmapSafely(picked) is { } full && ArtCrop.NeedsCrop(full.PixelWidth, full.PixelHeight, ArtCrop.PosterShape))
            {
                if (DialogHost.Current.CropArt(picked, banner: false) is not { } cropped) return;
                original = picked;
                picked = cropped;
            }

            string ext = Path.GetExtension(picked);
            if (string.IsNullOrWhiteSpace(ext)) ext = ".jpg";
            string destFile = Path.Combine(coversDir, $"{card.Game.Id}{ext}");

            // Before the copy: the picture chosen may be the one the poster is about to be written over.
            kept = ArtCrop.KeepOriginal(original, card.Game.CoverOriginalPath, coversDir, card.Game.Id);
            if (!string.Equals(Path.GetFullPath(picked), Path.GetFullPath(destFile), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(picked, destFile, overwrite: true);
            }
            var changed = LibraryChanges.DescribeArtChosen(card.Name, "poster", card.Game.HasCustomPoster);
            ActivityService.Add(ActivityLevel.Change, changed.Text, subject: card.Name, detail: changed.Detail);
            card.Game.CoverImagePath = destFile;
            card.Game.HasCustomPoster = true;
            string? previous = card.Game.CoverOriginalPath;
            card.Game.CoverOriginalPath = kept;
            ArtCrop.LetGo(previous, coversDir, kept, destFile);
            card.ReloadCover();
            SaveLibrary();
            LoggingService.Info("Library", $"'{card.Name}' poster artwork updated from '{file}'.");
            StatusMessage = $"Updated the poster for \"{card.Name}\".";
        }
        catch (Exception ex)
        {
            // The poster is as it was, and so is the picture it was cut from: only this one's copy goes.
            ArtCrop.LetGo(kept, coversDir, card.Game.CoverOriginalPath, card.Game.CoverImagePath);
            LoggingService.Error("Library", $"Failed to set poster artwork for '{card.Name}' from '{file}'", ex);
            DialogHost.Current.ShowWarning(null, "Couldn't Set the Poster", "That picture couldn't be used as the poster.", "It may be damaged, or not a picture Windows can read. The log has the details.");
        }
    }

    public void EditSteamAppId(GameCardViewModel card)
    {
        RequestEditSteamAppId?.Invoke(card);
    }

    private static void RecordSteamIdChange(GameCardViewModel card, string? was, string? now)
    {
        if (LibraryChanges.DescribeSteamIdChange(card.Name, was, now) is { } changed)
            ActivityService.Add(ActivityLevel.Change, changed.Text, subject: card.Name, detail: changed.Detail);
    }

    public async Task UpdateGameSteamAppIdAsync(GameCardViewModel card, string? newAppId)
    {
        string trimmed = newAppId?.Trim() ?? string.Empty;
        string? idBefore = card.Game.SteamAppId;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            RecordSteamIdChange(card, idBefore, null);
            card.Game.SteamAppId = null;
            card.RefreshProperties();
            SaveLibrary();
            LoggingService.Info("Library", $"'{card.Name}' Steam App ID cleared.");
            StatusMessage = $"Cleared the Steam App ID for \"{card.Name}\".";
            return;
        }

        if (!UrlProtocolHelper.IsValidSteamAppId(trimmed))
        {
            DialogHost.Current.ShowWarning(Application.Current?.MainWindow, "Invalid Steam App ID", "A Steam App ID is a number, like 1245620.");
            return;
        }

        RecordSteamIdChange(card, idBefore, trimmed);
        card.Game.SteamAppId = trimmed;
        // IsSteamGame is left alone: a Local game links an App ID purely for metadata and art,
        // and a Steam game set to launch its executable directly (a real path, not steam://)
        // must not be demoted to Local by re-linking its ID.

        StatusMessage = $"Fetching Steam's details for App ID {trimmed}...";
        SteamMetadataService.InvalidateCache(trimmed);
        var details = await _steamMetadataService.GetAppDetailsAsync(trimmed, _getSteamGridDbApiKeyOrNull(), forceRefresh: true);
        if (details != null)
        {
            if (!string.IsNullOrWhiteSpace(details.Name) && (string.IsNullOrWhiteSpace(card.Game.Name) || card.Game.Name.StartsWith("Unnamed", StringComparison.OrdinalIgnoreCase)))
            {
                card.Game.Name = details.Name;
            }
            if (!string.IsNullOrWhiteSpace(details.CoverImagePath))
            {
                card.Game.CoverImagePath = details.CoverImagePath;
                card.Game.HasCustomPoster = false;
            }
            // The same setting and rule as the enrichment pass and Game Details.
            if (_settings.AutoCategorizeFromSteam && LibraryConstants.IsEnrichableCategory(card.Game) &&
                !string.IsNullOrWhiteSpace(details.PrimaryGenre))
            {
                card.Game.Category = details.PrimaryGenre;
            }
            AddAllStoreGenres(card.Game);
            StatusMessage = $"Updated the game info and poster for \"{card.Name}\" (Steam App ID {trimmed}).";
        }
        else
        {
            StatusMessage = $"Linked Steam App ID {trimmed} to \"{card.Name}\".";
        }

        card.RefreshProperties();
        RebuildCategories();
        SaveLibrary();
        LoggingService.Info("Library", $"'{card.Name}' Steam App ID set to {trimmed}{(details != null ? " (metadata refreshed)" : "")}.");
    }

    public async Task RefreshGameMetadataAsync(GameCardViewModel card)
    {
        if (string.IsNullOrWhiteSpace(card.Game.SteamAppId))
        {
            StatusMessage = $"Searching Steam store for \"{card.Name}\"...";
            // A manual refresh re-fetches the RAWG entry too (bypassing the disk cache) before
            // the normal pass, which then serves it from the fresh cache.
            if (card.Game.RawgId > 0)
                await TryEnrichFromRawgAsync(card.Game, forceRefresh: true);
            await EnrichGameWithSteamMetadataAsync(card.Game);
        }
        else
        {
            StatusMessage = $"Refreshing game info for \"{card.Name}\"...";
            SteamMetadataService.InvalidateCache(card.Game.SteamAppId);
            var details = await _steamMetadataService.GetAppDetailsAsync(card.Game.SteamAppId, _getSteamGridDbApiKeyOrNull(), forceRefresh: true);
            // A poster the player chose (Edit Game > Artwork) stays: Refresh brings fresh info, not different art.
            if (details != null && !string.IsNullOrWhiteSpace(details.CoverImagePath) && !card.Game.HasCustomPoster)
            {
                card.Game.CoverImagePath = details.CoverImagePath;
                card.Game.HasCustomPoster = false;
            }
            // The same automatic category as when the game was added, for one still Uncategorized or on its store's name.
            if (details != null && _settings.AutoCategorizeFromSteam && LibraryConstants.IsEnrichableCategory(card.Game)
                && !string.IsNullOrWhiteSpace(details.PrimaryGenre))
            {
                card.Game.Category = details.PrimaryGenre;
            }
            // Same RAWG fallback as the background pass for a still-uncategorized game.
            if (_settings.AutoCategorizeFromSteam && LibraryConstants.IsEnrichableCategory(card.Game))
                await TryEnrichFromRawgAsync(card.Game, forceRefresh: card.Game.RawgId > 0);
        }

        AddAllStoreGenres(card.Game);
        card.RefreshProperties();
        RebuildCategories();
        SaveLibrary();
        StatusMessage = $"Refreshed game info for \"{card.Name}\".";
    }

    /// <summary>
    /// Fetches Steam metadata for an entry that already resolved (or was assigned) a Steam AppId,
    /// or - failing that - tries to resolve a title/AppId match via GameNameExtractor. Shared by
    /// LibraryViewModel (refresh actions) and ImportCoordinator (the import pipelines' enrichment
    /// tail), which is why this stays internal to LibraryViewModel rather than moving wholesale to
    /// ImportCoordinator: both need the same Steam metadata/search service instances.
    /// </summary>
    public async Task EnrichGameWithSteamMetadataAsync(GameEntry entry)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(entry.SteamAppId))
            {
                if (_settings.AutoCategorizeFromSteam || _settings.UseVerticalPosterArt)
                {
                    var details = await _steamMetadataService.GetAppDetailsAsync(entry.SteamAppId, _getSteamGridDbApiKeyOrNull());
                    if (details != null)
                    {
                        if (_settings.AutoCategorizeFromSteam && LibraryConstants.IsEnrichableCategory(entry) && !string.IsNullOrWhiteSpace(details.PrimaryGenre))
                            entry.Category = details.PrimaryGenre;
                        if (string.IsNullOrWhiteSpace(entry.CoverImagePath) && !string.IsNullOrWhiteSpace(details.CoverImagePath))
                        {
                            entry.CoverImagePath = details.CoverImagePath;
                            entry.HasCustomPoster = false;
                        }
                    }

                    // A Steam App ID with no store page (delisted, region-locked) or a page that
                    // lists no genres leaves the category empty - let RAWG fill it.
                    if (_settings.AutoCategorizeFromSteam && LibraryConstants.IsEnrichableCategory(entry))
                        await TryEnrichFromRawgAsync(entry);
                }
                return;
            }

            if (!_settings.SearchOfficialTitleOnline && !_settings.AutoCategorizeFromSteam && !_settings.UseVerticalPosterArt
                && string.IsNullOrWhiteSpace(_getRawgApiKeyOrNull()))
                return;

            string folder = GameNameExtractor.FindMeaningfulFolderName(entry.ExecutablePath, entry.WorkingDirectory);

            // entry.Name is already an authoritative title for a platform import (GOG/EA/Epic all
            // set it from the platform's own metadata before this runs) - pass it as the known
            // name so the search tries it directly instead of relying solely on a guess derived
            // from the exe filename/folder (e.g. "OMD.exe"/"OrcsMustDie3" missing the real Steam
            // listing that searching "Orcs Must Die! 3" finds immediately). Harmless to pass for a
            // plain folder-scan/manual-drop entry too - it's just whatever guess was already there.
            var res = await GameNameExtractor.ResolveGameMatchAsync(
                entry.ExecutablePath,
                folder,
                preferExe: GameNameExtractor.PreferExeForGameName,
                searchOnline: true,
                steamSearch: _steamSearchService,
                minConfidence: _settings.OnlineMatchConfidenceThreshold,
                knownName: entry.Name);

            if (!string.IsNullOrWhiteSpace(res.ResolvedTitle) && _settings.SearchOfficialTitleOnline)
            {
                entry.Name = res.ResolvedTitle;
            }

            if (!string.IsNullOrWhiteSpace(res.SteamAppId))
            {
                entry.SteamAppId = res.SteamAppId;

                var details = await _steamMetadataService.GetAppDetailsAsync(res.SteamAppId, _getSteamGridDbApiKeyOrNull());
                if (details != null)
                {
                    if (_settings.AutoCategorizeFromSteam && LibraryConstants.IsEnrichableCategory(entry) && !string.IsNullOrWhiteSpace(details.PrimaryGenre))
                        entry.Category = details.PrimaryGenre;
                    if (string.IsNullOrWhiteSpace(entry.CoverImagePath) && !string.IsNullOrWhiteSpace(details.CoverImagePath))
                    {
                        entry.CoverImagePath = details.CoverImagePath;
                        entry.HasCustomPoster = false;
                    }
                }
                return;
            }

            // No Steam App ID resolved (Roblox, Fortnite, Game Pass exclusives, obscure indies):
            // RAWG is the peer source here - resolve (and remember) its match and let its genre
            // fill the category. Then SteamGridDB poster art by name, searched with RAWG's
            // canonical title first since the scanner's folder-derived name often misses.
            string? rawgTitle = await TryEnrichFromRawgAsync(entry);
            await TryFetchGridArtByNameAsync(entry, rawgTitle);
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Library", $"Enrichment error for {entry.Name}: {ex.Message}");
        }
        // No store genres here: the startup pass re-runs this for games it couldn't finish, and would bring back a genre
        // the player took off. New games (ImportCoordinator.FinalizeNewEntryAsync) and the refreshes add them.
    }

    /// <summary>
    /// SteamGridDB-by-name poster fetch for an entry with no Steam App ID. A no-op unless vertical
    /// art is enabled, a SteamGridDB key is set, and the cover is currently empty. The community
    /// autocomplete can return a loosely-related game, so the art is applied only when the matched
    /// title actually resembles the game's name (same guard as the Steam title match) - otherwise
    /// a search for "Roblox" grabbing some unrelated poster would stick.
    /// </summary>
    internal async Task TryFetchGridArtByNameAsync(GameEntry entry, string? preferredName = null, bool replaceExisting = false)
    {
        if (!_settings.UseVerticalPosterArt
            || (!replaceExisting && !string.IsNullOrWhiteSpace(entry.CoverImagePath))
            || string.IsNullOrWhiteSpace(entry.Name)
            // The ID becomes a file name under Covers, so it must not be able to walk out of it.
            || !GameDataCleanup.IsSafeKey(entry.Id))
            return;

        string? key = _getSteamGridDbApiKeyOrNull();
        if (string.IsNullOrWhiteSpace(key))
            return;

        // RAWG's canonical title first (when we have one and it differs), then the entry's own
        // name. Either way the result must resemble the entry's name before it sticks.
        var queries = new List<string>();
        if (!string.IsNullOrWhiteSpace(preferredName) && !preferredName.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))
            queries.Add(preferredName);
        queries.Add(entry.Name);

        foreach (string query in queries)
        {
            var art = await _steamMetadataService.DownloadGridArtByNameAsync(query, key);
            if (art == null)
                continue;

            double similarity = Math.Max(
                SteamSearchService.CalculateSimilarity(entry.Name, art.Value.MatchedName),
                SteamSearchService.CalculateSimilarity(query, art.Value.MatchedName));
            if (similarity >= _settings.OnlineMatchConfidenceThreshold)
            {
                try
                {
                    entry.CoverImagePath = await SteamMetadataService.WritePosterFileSafelyAsync(
                        Path.Combine(_storageService.CoversDirectory, $"{entry.Id}.jpg"), art.Value.Poster);
                    entry.HasCustomPoster = false;
                    LoggingService.Info("Library", $"Applied SteamGridDB poster for '{entry.Name}' (searched '{query}', matched '{art.Value.MatchedName}', similarity {similarity:F2}).");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    LoggingService.Warn("Library", $"Couldn't save the SteamGridDB poster for '{entry.Name}': {ex.Message}");
                }
                return;
            }

            LoggingService.Verbose("Library", $"Rejected SteamGridDB poster for '{entry.Name}' (searched '{query}'): matched title '{art.Value.MatchedName}' too dissimilar (similarity {similarity:F2} < {_settings.OnlineMatchConfidenceThreshold:F2}).");
        }
    }

    /// <summary>
    /// Settings' Refresh All Game Info, for one game: fresh Steam details (or RAWG's, for a game Steam doesn't list),
    /// the automatic category for a game still without one, and every store genre with that setting on. Its posters,
    /// banner and icon are never touched, and a category the player chose stays. True when the store answered.
    /// </summary>
    internal async Task<bool> RefreshGameInfoAsync(GameEntry entry)
    {
        try
        {
            bool found = false;
            bool onSteam = !string.IsNullOrWhiteSpace(entry.SteamAppId);
            if (onSteam)
            {
                // Fresh details, but the poster already saved stays: this is not Refresh All Game Posters.
                var details = await _steamMetadataService.GetAppDetailsAsync(entry.SteamAppId!, _getSteamGridDbApiKeyOrNull(), forceRefresh: true, keepPoster: true);
                if (details != null)
                {
                    found = true;
                    if (_settings.AutoCategorizeFromSteam && LibraryConstants.IsEnrichableCategory(entry) && !string.IsNullOrWhiteSpace(details.PrimaryGenre))
                        entry.Category = details.PrimaryGenre;
                }
            }
            // RAWG for a game Steam doesn't list, one Steam didn't answer for but RAWG matched, and - as a game's own
            // Refresh does - one Steam left still uncategorized.
            bool askRawg = !onSteam || (!found && entry.RawgId > 0)
                || (_settings.AutoCategorizeFromSteam && LibraryConstants.IsEnrichableCategory(entry));
            if (askRawg && await TryEnrichFromRawgAsync(entry, forceRefresh: entry.RawgId > 0) != null)
            {
                found = true;
            }
            AddAllStoreGenres(entry);
            return found;
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Library", $"Refreshing game info for {entry.Name} failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Settings > Launchers "Add every store genre as a category": the genres Steam (or RAWG) lists for the game,
    /// from the details just saved, join its categories after the ones it has, so its first category stays first.
    /// Runs as a game is added and on the refreshes (never the startup pass), so a genre taken off comes back only when
    /// you refresh that game.
    /// </summary>
    internal void AddAllStoreGenres(GameEntry entry)
    {
        if (!_settings.AutoCategorizeFromSteam || !_settings.AddAllStoreGenres) return;
        if (StoreGenres.For(entry) is not { } genres) return;
        var current = LibraryConstants.CategoriesOf(entry)
            .Where(c => !string.Equals(c, LibraryConstants.Uncategorized, StringComparison.OrdinalIgnoreCase));
        // A genre named like one of the player's collections is left out, as Change Category refuses it: a category
        // tab and a collection chip must never read as one thing.
        var collections = CollectionNames();
        var genresToAdd = genres.Genres.Where(g => !collections.Any(c => string.Equals(c, g, StringComparison.OrdinalIgnoreCase)));
        LibraryConstants.SetCategories(entry, current.Concat(genresToAdd));
    }

    /// <summary>
    /// RAWG enrichment for an entry with no Steam App ID: resolves (and remembers) the RAWG
    /// match, and fills the category from RAWG's primary genre under the same
    /// "auto-categorize" setting and Uncategorized-only rule as Steam. A no-op unless RAWG is
    /// enabled with a key. Returns RAWG's canonical title for the poster search, or null.
    /// </summary>
    private async Task<string?> TryEnrichFromRawgAsync(GameEntry entry, bool forceRefresh = false)
    {
        string? key = _getRawgApiKeyOrNull();
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(entry.Name))
            return null;

        RawgLookupResult result;
        if (entry.RawgId > 0)
        {
            result = await _rawgService.GetByIdAsync(entry.RawgId, key, forceRefresh);
            if (result.Status == RawgLookupStatus.NoMatch)
            {
                entry.RawgId = 0;
                result = await _rawgService.LookUpByNameAsync(entry.Name, key, _settings.OnlineMatchConfidenceThreshold);
            }
        }
        else
        {
            result = await _rawgService.LookUpByNameAsync(entry.Name, key, _settings.OnlineMatchConfidenceThreshold);
        }

        if (result.Details is not { } details)
            return null;

        if (entry.RawgId != details.RawgId)
        {
            entry.RawgId = details.RawgId;
            LoggingService.Info("Library", $"'{entry.Name}' matched RAWG entry '{details.Name}' (id {details.RawgId}).");
        }

        if (_settings.AutoCategorizeFromSteam && LibraryConstants.IsEnrichableCategory(entry) && !string.IsNullOrWhiteSpace(details.PrimaryGenre))
        {
            entry.Category = details.PrimaryGenre;
            LoggingService.Info("Library", $"'{entry.Name}' categorized as '{details.PrimaryGenre}' from RAWG.");
        }

        return details.Name;
    }
}
