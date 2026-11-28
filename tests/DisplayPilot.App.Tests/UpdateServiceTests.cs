namespace DisplayPilot.App.Tests;

[TestClass]
public class UpdateServiceTests
{
    private const string Hash = "2e05199fb45aa2ed525f4df8179c0a34933f3bba1c19effb808dc2dfb082c09b";

    private static string Release(string tag, string assetName = "DisplayPilot-1.4.0-setup.exe", string? digest = null, string body = "",
        string url = "https://github.com/malpsaridayi/DisplayPilot/releases/download/v1.4.0/DisplayPilot-1.4.0-setup.exe", bool draft = false, bool pre = false) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            tag_name = tag, draft, prerelease = pre, body, html_url = "https://github.com/x/y/releases/tag/" + tag,
            assets = new[] { new { name = assetName, size = 75000000, browser_download_url = url, digest } }
        });

    [TestMethod]
    public void CompletionMarkerIsReportedOnceAndOnlyWhenVersionReached()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dp-marker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Environment.SetEnvironmentVariable("DISPLAYPILOT_DATA_DIR", dir);
        try
        {
            var current = UpdateService.CurrentVersion();
            File.WriteAllText(Path.Combine(dir, "update-pending.txt"), current.ToString(3));
            Assert.AreEqual(current, UpdateService.TakeCompletedUpdate());
            Assert.IsNull(UpdateService.TakeCompletedUpdate(), "işaret yalnızca bir kez okunmalı");

            File.WriteAllText(Path.Combine(dir, "update-pending.txt"), new Version(current.Major + 1, 0, 0).ToString(3));
            Assert.IsNull(UpdateService.TakeCompletedUpdate(), "sürüm hâlâ eskiyse bildirim gösterilmemeli");
            Assert.IsFalse(File.Exists(Path.Combine(dir, "update-pending.txt")));
        }
        finally
        {
            Environment.SetEnvironmentVariable("DISPLAYPILOT_DATA_DIR", null);
            Directory.Delete(dir, true);
        }
    }

    [TestMethod]
    public void NewerReleaseWithDigestIsOffered()
    {
        var result = UpdateService.Parse(Release("v1.4.0", digest: "sha256:" + Hash), new Version(1, 3, 0));
        Assert.AreEqual(UpdateCheckKind.Available, result.Kind);
        Assert.AreEqual(new Version(1, 4, 0), result.Info!.Latest);
        Assert.AreEqual(Hash, result.Info.Sha256);
    }

    [TestMethod]
    public void HashFallsBackToReleaseNotes()
    {
        string notes = "## SHA-256\n```\n" + Hash + "  DisplayPilot-1.4.0-setup.exe\n" + new string('a', 64) + "  DisplayPilot-1.4.0-portable.zip\n```";
        var result = UpdateService.Parse(Release("v1.4.0", body: notes), new Version(1, 3, 0));
        Assert.AreEqual(UpdateCheckKind.Available, result.Kind);
        Assert.AreEqual(Hash, result.Info!.Sha256);
    }

    [TestMethod]
    public void SameOlderDraftAndPrereleaseAreNotOffered()
    {
        Assert.AreEqual(UpdateCheckKind.UpToDate, UpdateService.Parse(Release("v1.3.0", "DisplayPilot-1.3.0-setup.exe", "sha256:" + Hash), new Version(1, 3, 0)).Kind);
        Assert.AreEqual(UpdateCheckKind.UpToDate, UpdateService.Parse(Release("v1.2.0", "DisplayPilot-1.2.0-setup.exe", "sha256:" + Hash), new Version(1, 3, 0)).Kind);
        Assert.AreEqual(UpdateCheckKind.UpToDate, UpdateService.Parse(Release("v1.4.0", digest: "sha256:" + Hash, draft: true), new Version(1, 3, 0)).Kind);
        Assert.AreEqual(UpdateCheckKind.UpToDate, UpdateService.Parse(Release("v1.4.0", digest: "sha256:" + Hash, pre: true), new Version(1, 3, 0)).Kind);
    }

    [TestMethod]
    public void MissingHashAssetOrBadAddressIsRefused()
    {
        var current = new Version(1, 3, 0);
        Assert.AreEqual("update_err_nohash", UpdateService.Parse(Release("v1.4.0"), current).ErrorKey);
        Assert.AreEqual("update_err_noasset", UpdateService.Parse(Release("v1.4.0", "DisplayPilot-1.4.0-portable.zip", "sha256:" + Hash), current).ErrorKey);
        Assert.AreEqual("update_err_noasset", UpdateService.Parse(Release("v1.5.0", "DisplayPilot-1.4.0-setup.exe", "sha256:" + Hash), current).ErrorKey);
        Assert.AreEqual("update_err_untrusted", UpdateService.Parse(Release("v1.4.0", digest: "sha256:" + Hash, url: "https://evil.example.com/DisplayPilot-1.4.0-setup.exe"), current).ErrorKey);
        Assert.AreEqual("update_err_untrusted", UpdateService.Parse(Release("v1.4.0", digest: "sha256:" + Hash, url: "http://github.com/x/DisplayPilot-1.4.0-setup.exe"), current).ErrorKey);
        Assert.AreEqual("update_err_response", UpdateService.Parse("not json", current).ErrorKey);
        Assert.AreEqual("update_err_response", UpdateService.Parse(Release("nightly"), current).ErrorKey);
    }

    [TestMethod]
    public void OnlyGitHubHttpsAddressesAreTrusted()
    {
        Assert.IsTrue(UpdateService.IsTrustedUrl("https://github.com/o/r/releases/download/v1/x.exe"));
        Assert.IsTrue(UpdateService.IsTrustedUrl("https://objects.githubusercontent.com/abc"));
        Assert.IsFalse(UpdateService.IsTrustedUrl("https://github.com.evil.example/x.exe"));
        Assert.IsFalse(UpdateService.IsTrustedUrl("https://notgithub.com/x.exe"));
        Assert.IsFalse(UpdateService.IsTrustedUrl("ftp://github.com/x.exe"));
        Assert.IsFalse(UpdateService.IsTrustedUrl("not a url"));
    }

    [TestMethod]
    public async Task DownloadVerifiesTheHash()
    {
        byte[] payload = new byte[600_000];
        new Random(7).NextBytes(payload);
        string good = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();

        int port = 49000 + Random.Shared.Next(900);
        using var listener = new System.Net.HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                try
                {
                    var ctx = await listener.GetContextAsync();
                    ctx.Response.ContentLength64 = payload.Length;
                    await ctx.Response.OutputStream.WriteAsync(payload);
                    ctx.Response.Close();
                }
                catch { /* kapanış */ }
            }
        });

        string? previous = Environment.GetEnvironmentVariable("DISPLAYPILOT_UPDATE_FEED");
        Environment.SetEnvironmentVariable("DISPLAYPILOT_UPDATE_FEED", $"http://localhost:{port}/feed");
        try
        {
            var info = new UpdateInfo(new Version(1, 0, 0), new Version(1, 1, 0), "DisplayPilot-1.1.0-setup.exe",
                $"http://localhost:{port}/DisplayPilot-1.1.0-setup.exe", payload.Length, good, "");
            string path = await UpdateService.DownloadAsync(info, new Progress<double>(), CancellationToken.None);
            Assert.IsTrue(File.Exists(path));
            File.Delete(path);

            var tampered = info with { Sha256 = new string('0', 64) };
            var ex = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => UpdateService.DownloadAsync(tampered, new Progress<double>(), CancellationToken.None));
            Assert.AreEqual("hash", ex.Message);
            Assert.IsFalse(File.Exists(Path.Combine(Path.GetTempPath(), "DisplayPilot-update", info.AssetName)), "Doğrulanamayan dosya silinmeli.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("DISPLAYPILOT_UPDATE_FEED", previous);
            listener.Stop();
        }
    }
}