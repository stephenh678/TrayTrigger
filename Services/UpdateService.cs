using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using TrayTrigger.Models;

namespace TrayTrigger.Services;

public enum UpdateStatus
{
    UpToDate,
    UpdateAvailable,
    NoReleasesFound,
    Error
}

/// <summary>
/// A downloaded release asset could not be verified against the release's SHA256SUMS.txt
/// (manifest missing, no entry for the file, or hash mismatch). Not a transient network error:
/// retrying the download won't help, so callers should offer the GitHub release page instead.
/// </summary>
public sealed class UpdateVerificationException : Exception
{
    public UpdateVerificationException(string message) : base(message) { }
}

public class UpdateCheckResult
{
    public UpdateStatus Status { get; }
    public GitHubReleaseInfo? LatestRelease { get; }
    public string? ErrorMessage { get; }

    public bool IsUpdateAvailable => Status == UpdateStatus.UpdateAvailable;
    public bool IsUpToDate => Status == UpdateStatus.UpToDate;

    public UpdateCheckResult(UpdateStatus status, GitHubReleaseInfo? latestRelease, string? errorMessage)
    {
        Status = status;
        LatestRelease = latestRelease;
        ErrorMessage = errorMessage;
    }
}

public class UpdateService
{
    private static readonly Lazy<UpdateService> _instance = new(() => new UpdateService());
    public static UpdateService Instance => _instance.Value;

    private readonly HttpClient _httpClient;
    /// <summary>Bound on the SHA256SUMS.txt fetch: the client itself has no timeout (see the constructor).</summary>
    private static readonly TimeSpan ManifestFetchTimeout = TimeSpan.FromSeconds(30);

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v ?? new Version(1, 0, 0);
        }
    }

    /// <summary>
    /// Full semantic version of the running build, including any pre-release suffix baked in
    /// by the CI build (e.g. "1.3.0-beta.1" from /p:Version=1.3.0-beta.1 lands in
    /// AssemblyInformationalVersion). Falls back to the numeric assembly version.
    /// </summary>
    public static SemanticVersion CurrentSemVer
    {
        get
        {
            string? info = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            return SemanticVersion.TryParse(info) ?? SemanticVersion.FromVersion(CurrentVersion);
        }
    }

    /// <summary>
    /// Whether this check should consider pre-releases. The setting turns it on, and so does
    /// already running a pre-release - otherwise a tester who installs a beta without ticking the
    /// box is pinned to it. GitHub excludes pre-releases from /releases/latest, so the only thing
    /// such a build is ever offered is the older stable, which loses the version comparison and
    /// reports "up to date" indefinitely. It reverts on its own: once a stable release overtakes
    /// the beta the user is no longer on a pre-release, and the setting alone decides again.
    /// </summary>
    internal static bool ShouldIncludePrerelease(bool settingEnabled, SemanticVersion current) =>
        settingEnabled || current.IsPrerelease;

    public static string CurrentVersionDisplay => CurrentSemVer.ToDisplayString();

    public UpdateService()
    {
        // No client-wide Timeout: HttpClient.Timeout governs the whole request including reading
        // the response body (even with ResponseHeadersRead), which would abort a slow-but-still-
        // progressing installer download. Each call below applies its own appropriately-sized
        // per-request timeout instead.
        _httpClient = new HttpClient
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        _httpClient.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("TrayTrigger", CurrentVersionDisplay.TrimStart('v')));
        _httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    /// <summary>
    /// TrayTrigger's GitHub repository: where updates are published, and where About's repository
    /// and issue links go. Fixed, not a setting: an editable value only ever served to stop
    /// updates arriving or point a user somewhere else, and a fork builds its own binary anyway.
    /// </summary>
    public const string Repository = "stephenh678/TrayTrigger";

    /// <summary>
    /// Picks the newest installable release from a list, honouring SemVer pre-release ordering.
    /// Drafts and releases with unparsable tags are ignored; pre-releases are ignored unless
    /// <paramref name="includePrerelease"/> is set. Returns null if nothing qualifies.
    /// </summary>
    public static GitHubReleaseInfo? SelectLatest(IEnumerable<GitHubReleaseInfo> releases, bool includePrerelease)
    {
        GitHubReleaseInfo? best = null;
        SemanticVersion? bestVer = null;

        foreach (var r in releases)
        {
            if (r.Draft) continue;
            var v = r.SemVer;
            if (v == null) continue;
            if (!includePrerelease && (r.Prerelease || v.IsPrerelease)) continue;

            if (bestVer == null || v > bestVer)
            {
                best = r;
                bestVer = v;
            }
        }

        return best;
    }

    /// <summary>
    /// Checks <see cref="Repository"/> on GitHub for the latest release.
    /// When <paramref name="includePrerelease"/> is true, the full releases list is consulted and
    /// the newest version wins even if it is flagged as a pre-release; otherwise GitHub's
    /// /releases/latest endpoint is used, which already excludes pre-releases and drafts.
    /// </summary>
    public async Task<UpdateCheckResult> CheckForUpdatesAsync(bool includePrerelease = false)
    {
        const string targetRepo = Repository;
        includePrerelease = ShouldIncludePrerelease(includePrerelease, CurrentSemVer);

        try
        {
            string url = includePrerelease
                ? $"https://api.github.com/repos/{targetRepo}/releases?per_page=30"
                : $"https://api.github.com/repos/{targetRepo}/releases/latest";
            LoggingService.Info("Update", $"Checking for updates at {url} (prerelease={includePrerelease})");

            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token).ConfigureAwait(false);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                LoggingService.Info("Update", $"No releases found for repository {targetRepo} (HTTP 404).");
                return new UpdateCheckResult(
                    UpdateStatus.NoReleasesFound,
                    null,
                    $"No GitHub releases found for '{targetRepo}'. Once published, updates will appear here.");
            }

            if (!response.IsSuccessStatusCode)
            {
                string statusMsg = $"GitHub API returned {(int)response.StatusCode} {response.ReasonPhrase}";
                LoggingService.Warn("Update", statusMsg);
                return new UpdateCheckResult(UpdateStatus.Error, null, statusMsg);
            }

            string json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);

            GitHubReleaseInfo? release;
            if (includePrerelease)
            {
                var list = JsonSerializer.Deserialize(json, AppJsonContext.Default.ListGitHubReleaseInfo);
                if (list == null)
                {
                    return new UpdateCheckResult(UpdateStatus.Error, null, "Couldn't read the list of releases from GitHub.");
                }
                if (list.Count == 0)
                {
                    LoggingService.Info("Update", $"Release list for {targetRepo} is empty.");
                    return new UpdateCheckResult(
                        UpdateStatus.NoReleasesFound,
                        null,
                        $"No GitHub releases found for '{targetRepo}'. Once published, updates will appear here.");
                }
                release = SelectLatest(list, includePrerelease: true);
            }
            else
            {
                release = JsonSerializer.Deserialize(json, AppJsonContext.Default.GitHubReleaseInfo);
                // "Latest" is whichever release GitHub was told is latest. A files-only release (the Smart Search
                // models) marked that way by mistake has no version, and every stable install would say "up to
                // date" for good: read the list and take the newest stable version instead.
                if (release != null && !string.IsNullOrWhiteSpace(release.TagName) && release.SemVer == null)
                {
                    LoggingService.Warn("Update", $"The latest release on GitHub ({release.TagName}) isn't a TrayTrigger version; looking through the release list instead.");
                    using var listResponse = await _httpClient.GetAsync($"https://api.github.com/repos/{targetRepo}/releases?per_page=30",
                        HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token).ConfigureAwait(false);
                    if (!listResponse.IsSuccessStatusCode)
                        return new UpdateCheckResult(UpdateStatus.Error, null, $"GitHub API returned {(int)listResponse.StatusCode} {listResponse.ReasonPhrase}");
                    var list = JsonSerializer.Deserialize(await listResponse.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false),
                        AppJsonContext.Default.ListGitHubReleaseInfo);
                    release = list == null ? null : SelectLatest(list, includePrerelease: false);
                }
            }

            if (release == null || string.IsNullOrWhiteSpace(release.TagName))
            {
                return new UpdateCheckResult(UpdateStatus.Error, null, "Couldn't read the release information from GitHub.");
            }

            var remoteVersion = release.SemVer;
            var current = CurrentSemVer;
            if (remoteVersion != null && remoteVersion > current)
            {
                LoggingService.Info("Update", $"New release detected: {release.TagName} (Current: {CurrentVersionDisplay}, prerelease={release.Prerelease})");
                return new UpdateCheckResult(UpdateStatus.UpdateAvailable, release, null);
            }

            // Saying "up to date, latest is v1.4.0" while running 1.4.1-beta.1 reads as though the
            // build is behind a release it is in fact ahead of.
            if (remoteVersion != null && current > remoteVersion)
            {
                LoggingService.Info("Update", $"Running {CurrentVersionDisplay}, which is ahead of the latest release on GitHub ({release.TagName}).");
            }
            else
            {
                LoggingService.Info("Update", $"App is up to date. Latest release on GitHub is {release.TagName}.");
            }

            return new UpdateCheckResult(UpdateStatus.UpToDate, release, null);
        }
        catch (HttpRequestException ex)
        {
            LoggingService.Warn("Update", $"Network error checking for updates: {ex.Message}");
            return new UpdateCheckResult(UpdateStatus.Error, null, "Couldn't reach GitHub. Check your internet connection and try again.");
        }
        catch (TaskCanceledException)
        {
            LoggingService.Warn("Update", "Update check timed out.");
            return new UpdateCheckResult(UpdateStatus.Error, null, "Connection timed out while checking for updates.");
        }
        catch (Exception ex)
        {
            LoggingService.Error("Update", "Unexpected error during update check", ex);
            return new UpdateCheckResult(UpdateStatus.Error, null, "Couldn't check for updates. The log has the details.");
        }
    }

    /// <summary>
    /// Downloads an asset (such as an installer executable) to a temporary file, reporting
    /// progress, then verifies it against the release's SHA256SUMS.txt.
    /// </summary>
    /// <param name="checksums">
    /// The release's <see cref="GitHubReleaseInfo.ChecksumsAsset"/>. Required: a release
    /// without one, or a download whose hash doesn't match, throws
    /// <see cref="UpdateVerificationException"/> and the file is deleted. Callers should send
    /// the user to the GitHub release page in that case rather than retrying.
    /// </param>
    /// <param name="checksumsSignature">
    /// The release's <see cref="GitHubReleaseInfo.ChecksumsSignatureAsset"/>. Required once
    /// <see cref="ReleaseManifestVerifier.IsEnforced"/>: the manifest must carry a valid signature
    /// from a key compiled into this build, or the update is refused.
    /// </param>
    /// <param name="releaseTag">
    /// The release's tag. When signatures are enforced the installer must be the one named for this
    /// tag, so an older, genuinely signed release can't be re-published under a newer version.
    /// </param>
    public async Task<string> DownloadAssetAsync(
        GitHubReleaseAsset asset,
        GitHubReleaseAsset? checksums,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default,
        GitHubReleaseAsset? checksumsSignature = null,
        string? releaseTag = null)
    {
        if (string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl))
        {
            throw new InvalidOperationException("Asset download URL is empty.");
        }

        if (checksums == null || string.IsNullOrWhiteSpace(checksums.BrowserDownloadUrl))
        {
            throw new UpdateVerificationException(
                $"The release does not include {GitHubReleaseInfo.ChecksumsAssetName}, so the installer can't be verified.");
        }

        // Fetch the manifest first: if it's unreachable there's no point pulling 50 MB.
        byte[] sumsBytes = await FetchSmallAssetAsync(checksums.BrowserDownloadUrl, GitHubReleaseInfo.ChecksumsAssetName, cancellationToken).ConfigureAwait(false);

        if (ReleaseManifestVerifier.IsEnforced)
        {
            if (checksumsSignature == null || string.IsNullOrWhiteSpace(checksumsSignature.BrowserDownloadUrl))
            {
                throw new UpdateVerificationException(
                    $"The release does not include {GitHubReleaseInfo.ChecksumsSignatureAssetName}, so its checksums can't be trusted.");
            }

            byte[] signature = await FetchSmallAssetAsync(checksumsSignature.BrowserDownloadUrl, GitHubReleaseInfo.ChecksumsSignatureAssetName, cancellationToken).ConfigureAwait(false);
            if (!ReleaseManifestVerifier.Verify(sumsBytes, signature))
            {
                LoggingService.Error("Update", $"{GitHubReleaseInfo.ChecksumsAssetName} is not signed by a TrayTrigger release key.");
                throw new UpdateVerificationException(
                    $"{GitHubReleaseInfo.ChecksumsAssetName} is not signed by a TrayTrigger release key.");
            }
            LoggingService.Info("Update", $"{GitHubReleaseInfo.ChecksumsAssetName} signature verified.");

            if (!IsInstallerNamedForRelease(asset.Name, releaseTag))
            {
                LoggingService.Error("Update", $"Installer '{asset.Name}' is not the one named for release '{releaseTag}'.");
                throw new UpdateVerificationException(
                    $"The installer {asset.Name} does not belong to release {releaseTag}.");
            }
        }

        string sumsText = System.Text.Encoding.UTF8.GetString(sumsBytes);
        string? expectedHash = FindExpectedSha256(sumsText, asset.Name);
        if (expectedHash == null)
        {
            throw new UpdateVerificationException(
                $"{GitHubReleaseInfo.ChecksumsAssetName} has no entry for {asset.Name}.");
        }

        string downloaded = await DownloadAssetCoreAsync(asset, progress, cancellationToken).ConfigureAwait(false);

        string actualHash = await ComputeSha256Async(downloaded, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            LoggingService.Error("Update",
                $"Checksum mismatch for {asset.Name}: expected {expectedHash}, got {actualHash}. Deleting the download.");
            try { File.Delete(downloaded); } catch (Exception ex) { LoggingService.Warn("Update", $"Could not delete unverified download: {ex.Message}"); }
            throw new UpdateVerificationException(
                $"The downloaded {asset.Name} does not match the checksum published with the release.");
        }

        LoggingService.Info("Update", $"Verified {asset.Name} (SHA-256 {actualHash}).");

        string? signatureProblem = CheckInstallerSignature(downloaded);
        if (signatureProblem != null)
        {
            LoggingService.Error("Update", $"{signatureProblem} Deleting the download.");
            try { File.Delete(downloaded); } catch (Exception ex) { LoggingService.Warn("Update", $"Could not delete unverified download: {ex.Message}"); }
            throw new UpdateVerificationException(signatureProblem);
        }

        // Recorded only once every check has passed: the record is what lets LaunchInstallerAndExit run it.
        lock (VerifiedDownloads) { VerifiedDownloads[downloaded] = actualHash; }
        return downloaded;
    }

    /// <summary>
    /// "An update must be signed by whoever signed me." Returns null when the installer is
    /// acceptable, otherwise a user-readable reason. Enforced only when the running exe is
    /// itself Authenticode-signed: an unsigned build (development, or a release from before
    /// signing was set up) has no publisher to compare against and just logs the situation.
    /// SHA256SUMS.txt alone can't catch an attacker who replaces both the installer and the
    /// manifest on the release; a signature from a key they don't hold can.
    /// </summary>
    internal static string? CheckInstallerSignature(string installerPath)
    {
        string? runningExe = Environment.ProcessPath;
        string? expectedSubject = runningExe != null ? AuthenticodeVerifier.GetSignerSubject(runningExe) : null;

        if (string.IsNullOrEmpty(expectedSubject))
        {
            LoggingService.Warn("Update", "Running executable is not code-signed; skipping installer signature enforcement.");
            return null;
        }

        string? actualSubject = AuthenticodeVerifier.GetSignerSubject(installerPath);
        if (actualSubject == null)
        {
            return "The downloaded installer is not code-signed, but this installation is.";
        }

        if (!string.Equals(actualSubject, expectedSubject, StringComparison.Ordinal))
        {
            LoggingService.Error("Update", $"Installer signer '{actualSubject}' does not match running exe signer '{expectedSubject}'.");
            return "The downloaded installer was signed by a different publisher than this installation.";
        }

        if (!AuthenticodeVerifier.IsTrusted(installerPath))
        {
            return "The downloaded installer's digital signature is not valid.";
        }

        // A shared signing certificate (SignPath Foundation signs many open-source projects under
        // one subject) means "same signer" alone would accept another project's installer. The
        // version resource is inside the signed image, so with the signature verified above its
        // product name can be trusted; setup.iss sets it to the app name.
        string? product = GetProductName(installerPath);
        if (!string.Equals(product, ExpectedInstallerProductName, StringComparison.OrdinalIgnoreCase))
        {
            LoggingService.Error("Update", $"Installer product name '{product}' is not '{ExpectedInstallerProductName}'.");
            return "The downloaded installer is signed, but it is not a TrayTrigger installer.";
        }

        LoggingService.Info("Update", $"Installer signature verified: {actualSubject}");
        return null;
    }

    /// <summary>
    /// A signed manifest proves its files are genuine, not that they belong to this release: a whole
    /// older release (installer, manifest, signature) could be re-published under a newer tag to move
    /// users back to a build with known bugs. release.yml names the installer after the tag
    /// (setup.iss OutputBaseFilename), so the name must be exactly that.
    /// </summary>
    internal static bool IsInstallerNamedForRelease(string assetName, string? releaseTag)
    {
        if (string.IsNullOrWhiteSpace(releaseTag)) return false;

        string tag = releaseTag.Trim();
        if (!tag.StartsWith('v') && !tag.StartsWith('V')) tag = "v" + tag;
        return string.Equals(assetName, $"TrayTrigger-{tag}-Setup.exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A kilobyte-sized release asset (the manifest, its signature), fetched whole. Bounded on its
    /// own: a stalled request would otherwise hold the update dialog at 0% until the user cancelled.
    /// </summary>
    private async Task<byte[]> FetchSmallAssetAsync(string url, string assetName, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(ManifestFetchTimeout);
        try
        {
            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxSmallAssetBytes)
            {
                throw new UpdateVerificationException($"{assetName} is larger than expected.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(chunk, cts.Token).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxSmallAssetBytes)
                {
                    throw new UpdateVerificationException($"{assetName} is larger than expected.");
                }
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException($"Timed out fetching {assetName}.");
        }
    }

    private const int MaxSmallAssetBytes = 1024 * 1024;

    /// <summary>VersionInfoProductName in setup.iss.</summary>
    internal const string ExpectedInstallerProductName = "TrayTrigger";

    private static string? GetProductName(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).ProductName?.Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a file that cannot be read has no product name to check */ return null; }
    }

    /// <summary>
    /// Parses a sha256sum-style manifest ("&lt;hex&gt;  &lt;name&gt;" or "&lt;hex&gt; *&lt;name&gt;" per
    /// line) and returns the lower-case hash listed for <paramref name="fileName"/>, or null.
    /// File names compare case-insensitively (GitHub preserves case, Windows doesn't care).
    /// </summary>
    public static string? FindExpectedSha256(string manifest, string fileName)
    {
        if (string.IsNullOrWhiteSpace(manifest) || string.IsNullOrWhiteSpace(fileName)) return null;

        foreach (string rawLine in manifest.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            int split = line.IndexOfAny(new[] { ' ', '\t' });
            if (split <= 0) continue;

            string hash = line.Substring(0, split);
            string name = line.Substring(split).TrimStart(' ', '\t', '*');

            if (hash.Length != 64 || !IsHex(hash)) continue;
            if (name.Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                return hash.ToLowerInvariant();
            }
        }

        return null;

        static bool IsHex(string s)
        {
            foreach (char c in s)
            {
                if (!Uri.IsHexDigit(c)) return false;
            }
            return true;
        }
    }

    /// <summary>Lower-case hex SHA-256 of a file, streamed so a 50 MB installer isn't read into memory.</summary>
    public static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken = default)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        byte[] hash = await System.Security.Cryptography.SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private async Task<string> DownloadAssetCoreAsync(
        GitHubReleaseAsset asset,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {

        string tempFolder = DownloadFolder;
        CleanupDownloadedInstallers();
        Directory.CreateDirectory(tempFolder);

        string safeName = Path.GetFileName(asset.Name);
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "TrayTrigger-Setup.exe";
        }

        string targetPath = Path.Combine(tempFolder, safeName);

        LoggingService.Info("Update", $"Downloading update asset from {asset.BrowserDownloadUrl} to {targetPath}");

        // No extra internal timeout here: the caller (UpdateDialog) already provides a real,
        // user-controlled cancellationToken wired to a visible Cancel button and progress bar, so
        // there's no need for (and real risk of harm from) a silent ceiling that could abort a
        // slow-but-still-progressing ~60MB download on a throttled connection.
        using var response = await _httpClient.GetAsync(
            asset.BrowserDownloadUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        response.EnsureSuccessStatusCode();

        long? totalBytes = response.Content.Headers.ContentLength ?? (asset.Size > 0 ? asset.Size : null);

        using (var sourceStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        using (var destStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            long totalRead = 0;
            int read;

            while ((read = await sourceStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await destStream.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                totalRead += read;

                if (totalBytes.HasValue && totalBytes.Value > 0)
                {
                    double pct = (double)totalRead / totalBytes.Value;
                    progress?.Report(pct);
                }
            }
        }

        LoggingService.Info("Update", $"Download completed: {targetPath}");
        return targetPath;
    }

    /// <summary>Installer path to the SHA-256 it was verified against, for the re-check at launch.</summary>
    private static readonly Dictionary<string, string> VerifiedDownloads = new(StringComparer.OrdinalIgnoreCase);

    internal static string? GetVerifiedSha256(string installerPath)
    {
        lock (VerifiedDownloads) { return VerifiedDownloads.GetValueOrDefault(installerPath); }
    }

    /// <summary>
    /// Where <see cref="DownloadAssetAsync"/> puts installers. The installer's uninstaller
    /// deletes the same folder (see setup.iss RemoveDownloadedInstallers).
    /// </summary>
    public static string DownloadFolder => Path.Combine(Path.GetTempPath(), "TrayTriggerUpdates");

    /// <summary>
    /// Best-effort removal of previously downloaded installers. Called at startup and before
    /// each new download so the folder never accumulates one ~50 MB setup per release. An
    /// installer that is still running (the one that just relaunched us) is locked and simply
    /// survives until the next pass.
    /// </summary>
    public static void CleanupDownloadedInstallers()
    {
        try
        {
            if (!Directory.Exists(DownloadFolder)) return;

            foreach (string file in Directory.EnumerateFiles(DownloadFolder))
            {
                try
                {
                    File.Delete(file);
                    LoggingService.Verbose("Update", $"Removed old installer: {file}");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    LoggingService.Verbose("Update", $"Old installer still in use, skipping: {file} ({ex.Message})");
                }
            }
        }
        catch (Exception ex)
        {
            LoggingService.Warn("Update", $"Installer cleanup failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Inno Setup switches for an in-app update: silent with a progress window, no reboot,
    /// no prompts, and our own /UPDATE marker that tells setup.iss to leave startup
    /// registration and settings.json alone and to relaunch the app when it finishes.
    /// </summary>
    internal const string InstallerUpdateArguments = "/SILENT /NORESTART /SP- /SUPPRESSMSGBOXES /UPDATE";

    /// <summary>ERROR_CANCELLED: what ShellExecute reports when an elevation prompt is declined.</summary>
    private const int ErrorCancelled = 1223;

    /// <summary>
    /// Launches the downloaded installer and gracefully exits TrayTrigger so files can be updated.
    /// </summary>
    /// <param name="verifiedSha256">
    /// The hash <see cref="DownloadAssetAsync"/> verified, from <see cref="GetVerifiedSha256"/>.
    /// </param>
    public static void LaunchInstallerAndExit(string installerPath, string? verifiedSha256 = null)
    {
        verifiedSha256 ??= GetVerifiedSha256(installerPath);

        if (!File.Exists(installerPath))
        {
            throw new FileNotFoundException("Installer executable was not found.", installerPath);
        }

        // Every installer DownloadAssetAsync hands back was verified and recorded. One with no record
        // did not come from it, so it is not run: the re-check below would otherwise be skipped.
        if (string.IsNullOrEmpty(verifiedSha256))
        {
            LoggingService.Error("Update", $"Not launching '{installerPath}': it was not verified by this download.");
            throw new UpdateVerificationException("The installer was not verified, so it was not run.");
        }

        // The file has sat in the user's temp folder since it was verified, for as long as the
        // dialog was open. Check it again, and hold it open (sharing read access only, so it can
        // still be executed but not rewritten or replaced) until the installer process exists.
        using var guard = new FileStream(installerPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        string actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(guard)).ToLowerInvariant();
        if (!string.Equals(actual, verifiedSha256, StringComparison.OrdinalIgnoreCase))
        {
            LoggingService.Error("Update", $"Installer changed after verification: expected {verifiedSha256}, got {actual}.");
            throw new UpdateVerificationException("The downloaded installer changed after it was verified.");
        }

        LoggingService.Info("Update", $"Launching installer: {installerPath} {InstallerUpdateArguments}");

        var psi = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = InstallerUpdateArguments,
            UseShellExecute = true
        };

        try
        {
            Process.Start(psi)?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            // The user declined the installer's elevation prompt. Not a download failure, which is
            // what the dialog's catch-all made of it - "check your internet connection" and a
            // Retry Download button for a file that had downloaded and verified.
            LoggingService.Info("Update", "Installer launch cancelled at the elevation prompt.");
            throw new OperationCanceledException("The installer's elevation prompt was declined.", ex);
        }

        Application.Current?.Dispatcher.Invoke(() =>
        {
            LoggingService.Info("Update", "Shutting down application for update installation...");
            if (Application.Current is App app)
            {
                app.ExitApplication();
            }
            else
            {
                Application.Current.Shutdown();
            }
        });
    }
}
