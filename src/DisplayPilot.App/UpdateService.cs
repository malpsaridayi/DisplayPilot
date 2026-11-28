using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using DisplayPilot.Core;

namespace DisplayPilot.App;

internal sealed record UpdateInfo(Version Current, Version Latest, string AssetName, string AssetUrl, long Size, string Sha256, string NotesUrl);

internal enum UpdateCheckKind { UpToDate, Available, Error }

/// <param name="ErrorKey">Hata durumunda <see cref="Loc"/> anahtarı (kullanıcıya gösterilir).</param>
internal sealed record UpdateCheckResult(UpdateCheckKind Kind, UpdateInfo? Info = null, string? ErrorKey = null, string? Detail = null);

/// <summary>
/// Güncelleme denetimi ve kurulumu. Yalnızca kullanıcı sürüm numarasına tıkladığında GitHub'a bağlanır;
/// arka planda hiçbir şey denetlenmez. Kurulum dosyası, sürümde yayınlanan SHA-256 değeriyle doğrulanmadan çalıştırılmaz.
/// </summary>
internal static class UpdateService
{
    internal const string DefaultFeed = "https://api.github.com/repos/malpsaridayi/DisplayPilot/releases/latest";
    private static readonly Regex SetupName = new(@"^DisplayPilot-(\d+\.\d+\.\d+)-setup\.exe$", RegexOptions.Compiled);
    private static readonly HttpClient Http = CreateClient();

    /// <summary>Test ve destek için: DISPLAYPILOT_UPDATE_FEED güncelleme akışı adresini değiştirir.</summary>
    internal static string Feed => Environment.GetEnvironmentVariable("DISPLAYPILOT_UPDATE_FEED") is { Length: > 0 } f ? f : DefaultFeed;
    private static bool FeedOverridden => Feed != DefaultFeed;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DisplayPilot/" + CurrentVersion());
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    internal static Version CurrentVersion()
    {
        var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>Bu kopya kurulum sihirbazıyla mı kurulmuş (yanında kaldırıcı var mı)?</summary>
    internal static bool IsInstalledCopy() => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    internal static async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var response = await Http.GetAsync(Feed, timeout.Token);
            if (!response.IsSuccessStatusCode)
                return new(UpdateCheckKind.Error, ErrorKey: "update_err_response", Detail: ((int)response.StatusCode).ToString());
            return Parse(await response.Content.ReadAsStringAsync(timeout.Token), CurrentVersion());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return new(UpdateCheckKind.Error, ErrorKey: "update_err_network", Detail: ex.Message);
        }
    }

    /// <summary>GitHub "latest release" yanıtını çözer; yeni sürüm yoksa UpToDate döner.</summary>
    internal static UpdateCheckResult Parse(string json, Version current)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("draft", out var draft) && draft.GetBoolean()) return new(UpdateCheckKind.UpToDate);
            if (root.TryGetProperty("prerelease", out var pre) && pre.GetBoolean()) return new(UpdateCheckKind.UpToDate);
            string tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest))
                return new(UpdateCheckKind.Error, ErrorKey: "update_err_response");
            latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
            if (latest <= current) return new(UpdateCheckKind.UpToDate);

            string body = root.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
            string notes = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                string name = asset.GetProperty("name").GetString() ?? "";
                var match = SetupName.Match(name);
                if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var assetVersion) || assetVersion != latest) continue;
                string url = asset.GetProperty("browser_download_url").GetString() ?? "";
                long size = asset.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
                string? hash = null;
                if (asset.TryGetProperty("digest", out var digest) && digest.ValueKind == JsonValueKind.String &&
                    digest.GetString() is { } d && d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    hash = d[7..];
                hash ??= HashFromNotes(body, name);
                if (hash is null || !Regex.IsMatch(hash, "^[0-9a-fA-F]{64}$"))
                    return new(UpdateCheckKind.Error, ErrorKey: "update_err_nohash");
                if (!IsTrustedUrl(url))
                    return new(UpdateCheckKind.Error, ErrorKey: "update_err_untrusted");
                return new(UpdateCheckKind.Available, new UpdateInfo(current, latest, name, url, size, hash.ToLowerInvariant(), notes));
            }
            return new(UpdateCheckKind.Error, ErrorKey: "update_err_noasset");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return new(UpdateCheckKind.Error, ErrorKey: "update_err_response", Detail: ex.Message);
        }
    }

    /// <summary>Sürüm notundaki "&lt;64 hex&gt;  dosya-adı" satırından özet değerini bulur.</summary>
    internal static string? HashFromNotes(string notes, string assetName)
    {
        var m = Regex.Match(notes, @"(?im)^\s*([0-9a-f]{64})\s+\*?" + Regex.Escape(assetName) + @"\s*$");
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>Yalnızca GitHub'ın HTTPS adreslerine güvenilir (test akışında yerel adrese de).</summary>
    internal static bool IsTrustedUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (FeedOverridden && uri.IsLoopback) return true;
        return uri.Scheme == Uri.UriSchemeHttps &&
               (uri.Host == "github.com" || uri.Host.EndsWith(".github.com", StringComparison.Ordinal) ||
                uri.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal));
    }

    /// <summary>Kurulum dosyasını geçici klasöre indirir ve özetini doğrular; doğrulanamazsa dosyayı siler.</summary>
    internal static async Task<string> DownloadAsync(UpdateInfo info, IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (!IsTrustedUrl(info.AssetUrl)) throw new InvalidDataException("untrusted");
        string folder = Path.Combine(Path.GetTempPath(), "DisplayPilot-update");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, info.AssetName);
        try
        {
            using var response = await Http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? info.Size;
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var target = File.Create(path))
            {
                var buffer = new byte[81920];
                long read = 0;
                int n;
                while ((n = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, n), cancellationToken);
                    hasher.AppendData(buffer, 0, n);
                    read += n;
                    if (total > 0) progress.Report(Math.Min(1.0, (double)read / total));
                }
            }
            string actual = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
            if (!string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
                throw new InvalidDataException("hash");
            }
            return path;
        }
        catch
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { }
            throw;
        }
    }

    /// <summary>
    /// Kurulumu uygulama kapandıktan hemen sonra sessizce başlatır ve bitince DisplayPilot'u yeniden açar.
    /// Çağıran, bu çağrıdan sonra uygulamayı kapatmalıdır.
    /// </summary>
    internal static void LaunchInstaller(string setupPath, Version? target = null)
    {
        if (target is not null) WriteCompletionMarker(target);
        string extra = Environment.GetEnvironmentVariable("DISPLAYPILOT_UPDATE_ARGS") ?? "";
        // /VERYSILENT: kurulum penceresi hiç görünmez; bitince uygulama yeniden açılır (/RELAUNCH=1).
        string args = $"/d /c ping -n 4 127.0.0.1 >nul & start \"\" \"{setupPath}\" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH=1 {extra}";
        Process.Start(new ProcessStartInfo("cmd.exe", args) { CreateNoWindow = true, UseShellExecute = false });
    }

    private static string MarkerPath => Path.Combine(
        Environment.GetEnvironmentVariable("DISPLAYPILOT_DATA_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplayPilot"),
        "update-pending.txt");

    private static void WriteCompletionMarker(Version target)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
            File.WriteAllText(MarkerPath, target.ToString(3));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* bildirim gösterilmez, güncelleme yine de çalışır */ }
    }

    /// <summary>
    /// Önceki çalıştırmada başlatılan güncelleme bu sürümde tamamlandıysa sürümü döner ve işareti siler.
    /// Sürüm hâlâ eskiyse (kurulum başarısız oldu) işareti siler ve null döner.
    /// </summary>
    internal static Version? TakeCompletedUpdate()
    {
        try
        {
            if (!File.Exists(MarkerPath)) return null;
            string text = File.ReadAllText(MarkerPath).Trim();
            File.Delete(MarkerPath);
            return Version.TryParse(text, out var target) && CurrentVersion() >= target ? target : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}