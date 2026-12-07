using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NullGlyph;

internal sealed record ReleaseUpdate(Version Version, Uri Download, long Size, byte[] Digest);

internal sealed class ReleaseUpdates
{
    private const long MaxInstallerBytes = 512 * 1024 * 1024;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };
    private static readonly string DownloadDirectory = Path.Combine(InstallProfile.UserDirectory, "Updates");
    private readonly Uri manifest;

    internal static ReleaseUpdates? ForInstalledApp()
    {
        var assembly = typeof(ReleaseUpdates).Assembly;
        string? url = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(metadata => metadata.Key == "UpdateManifestUrl")?.Value;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var manifest) || manifest.Scheme != Uri.UriSchemeHttps ||
            manifest.UserInfo.Length != 0 || manifest.Query.Length != 0 || manifest.Fragment.Length != 0 ||
            !manifest.AbsolutePath.EndsWith("/latest.json", StringComparison.Ordinal) ||
            !File.Exists(Path.Combine(AppContext.BaseDirectory, InstallProfile.FileName)) ||
            !File.Exists(Path.Combine(AppContext.BaseDirectory, "NullGlyph-Uninstall.exe")))
            return null;
        return new ReleaseUpdates(manifest);
    }

    private ReleaseUpdates(Uri manifest) => this.manifest = manifest;

    internal async Task<ReleaseUpdate?> FindAsync(CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        using var response = await OpenAsync(manifest, fresh: true, deadline.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(65536, deadline.Token).ConfigureAwait(false);
        using var release = JsonDocument.Parse(await response.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false));
        return ReadRelease(release.RootElement, manifest, typeof(ReleaseUpdates).Assembly.GetName().Version!);
    }

    internal static ReleaseUpdate? ReadRelease(JsonElement release, Uri manifest, Version installed)
    {
        if (release.ValueKind != JsonValueKind.Object ||
            !release.TryGetProperty("version", out var versionProperty) || versionProperty.ValueKind != JsonValueKind.String)
            return null;
        string versionText = versionProperty.GetString()!;
        if (!Regex.IsMatch(versionText, @"\A(?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4})\z") ||
            !Version.TryParse(versionText, out var version) ||
            version.Major > 65534 || version.Minor > 65534 || version.Build > 65534 ||
            new Version(version.Major, version.Minor, version.Build, 0) <= installed ||
            !release.TryGetProperty("size", out var length) || length.ValueKind != JsonValueKind.Number ||
            !length.TryGetInt64(out long size) || size <= 0 || size > MaxInstallerBytes ||
            !release.TryGetProperty("sha256", out var checksum) || checksum.ValueKind != JsonValueKind.String)
            return null;

        string fileName = $"NullGlyph-Setup-{version}.exe";
        string digest = checksum.GetString()!;
        string? repo = GitHubReleasePrefix(manifest);
        Uri download = repo is null ? new Uri(manifest, fileName) :
            new Uri(manifest, $"{repo}download/v{version}/{fileName}");
        return Regex.IsMatch(digest, @"\A[0-9a-fA-F]{64}\z")
            ? new ReleaseUpdate(version, download, size, Convert.FromHexString(digest))
            : null;
    }

    internal async Task<string> DownloadAsync(ReleaseUpdate update, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        var token = deadline.Token;
        using var response = await OpenAsync(update.Download, fresh: false, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length != update.Size)
            throw new InvalidDataException("The download size does not match the published update.");

        string directory = Path.Combine(DownloadDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"NullGlyph-Setup-{update.Version}.exe");
        try
        {
            using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await CopyVerifiedAsync(input, output, update, token).ConfigureAwait(false);
            return path;
        }
        catch
        {
            TryRemoveDownload(path);
            throw;
        }
    }

    internal static async Task CopyVerifiedAsync(Stream input, Stream output, ReleaseUpdate update, CancellationToken cancellation)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, cancellation).ConfigureAwait(false)) != 0)
        {
            total += count;
            if (total > update.Size) throw new InvalidDataException("The download is larger than the published update.");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), cancellation).ConfigureAwait(false);
        }
        if (total != update.Size || !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), update.Digest))
            throw new InvalidDataException("The update could not be verified. Try again later.");
    }

    private async Task<HttpResponseMessage> OpenAsync(Uri uri, bool fresh, CancellationToken cancellation)
    {
        string? repo = GitHubReleasePrefix(manifest);
        for (int redirect = 0; redirect < 5; redirect++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("NullGlyph");
            if (fresh) request.Headers.CacheControl = new() { NoCache = true };
            var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            using (response)
            {
                Uri? location = response.Headers.Location;
                if (repo is null || location is null || !Uri.TryCreate(uri, location, out var next) ||
                    !AllowsGitHubRedirect(repo, next))
                    throw new InvalidDataException("The update download redirected outside its release host.");
                uri = next;
            }
        }
        throw new InvalidDataException("The update download redirected too many times.");
    }

    internal static bool AllowsGitHubRedirect(string repo, Uri next) =>
        next.Scheme == Uri.UriSchemeHttps && next.IsDefaultPort && next.UserInfo.Length == 0 &&
        (next.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com" ||
            (next.Host == "github.com" && next.AbsolutePath.StartsWith(repo + "download/", StringComparison.OrdinalIgnoreCase)));

    private static string? GitHubReleasePrefix(Uri uri)
    {
        if (uri.Host != "github.com" || !uri.IsDefaultPort) return null;
        var match = Regex.Match(uri.AbsolutePath, @"\A(/[A-Za-z0-9-]+/[A-Za-z0-9_.-]+/releases/)latest/download/latest\.json\z");
        return match.Success ? match.Groups[1].Value : null;
    }

    internal static void TryRemoveDownload(string path)
    {
        try
        {
            File.Delete(path);
            Directory.Delete(Path.GetDirectoryName(path)!);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void RemoveOldDownloads()
    {
        try
        {
            if (!Directory.Exists(DownloadDirectory)) return;
            foreach (var directory in Directory.EnumerateDirectories(DownloadDirectory))
            {
                if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out _) ||
                    (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                    Directory.GetLastWriteTimeUtc(directory) > DateTime.UtcNow.AddDays(-1)) continue;
                foreach (var installer in Directory.EnumerateFiles(directory, "NullGlyph-Setup-*.exe"))
                    TryRemoveDownload(installer);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
