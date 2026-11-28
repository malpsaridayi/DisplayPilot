using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DisplayPilot.Core;

namespace DisplayPilot.Remote.Tests;

internal sealed class ManualClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan span) => _now += span;
}

internal sealed class FakeHost : IRemoteHost
{
    public bool Approve = true;
    public List<string> Applied = [];
    public int Recovered;
    public List<string> Logs = [];
    public string? LastApprovalName;

    public Task<RemoteState> GetStateAsync(string? language) => Task.FromResult(new RemoteState(
        false, "multi", "Multi-Screen", false, true, "1.4.0", "en", true, "mint",
        new Dictionary<string, string> { ["Accent"] = "#67E5C3" },
        [new RemoteDisplay("Left", "Model A", "Left", "DisplayPort", "2560 × 1440 / 165 Hz", "(0, 0)", true, true)],
        [new RemoteProfile("desktop", "Multi-Screen", "desktop", "1 monitor", true), new RemoteProfile("console", "Console", "console", "TV only", false)],
        new RemoteStatus("Info", "READY", "ok"), "Ctrl+Alt+Shift+F12"));

    public Task<RemoteApplyResult> ApplyAsync(string profileId, CancellationToken ct)
    { Applied.Add(profileId); return Task.FromResult(new RemoteApplyResult(true, "Success", "CONFIRMED", profileId)); }

    public Task<RemoteApplyResult> RecoverAsync(CancellationToken ct)
    { Recovered++; return Task.FromResult(new RemoteApplyResult(true, "Recovery", "RESTORED", "")); }

    public Task<bool> ApprovePairingAsync(string deviceName, string remoteAddress, CancellationToken ct)
    { LastApprovalName = deviceName; return Task.FromResult(Approve); }

    public void Log(string kind, string message) => Logs.Add(kind + ": " + message);
}

[TestClass]
public class PairingTests
{
    private static string TempFile() => Path.Combine(Path.GetTempPath(), "dp-remote-" + Guid.NewGuid().ToString("N") + ".json");

    [TestMethod]
    public void StoreHashesTokensValidatesAndRevokes()
    {
        string path = TempFile();
        var store = new PairingStore(path);
        var (device, token) = store.Add("  My\u0007 Phone  ");
        Assert.AreEqual("My Phone", device.Name);
        Assert.DoesNotContain(token, File.ReadAllText(path), "Anahtarın kendisi diske yazılmamalı.");
        Assert.IsNotNull(store.Validate(token));
        Assert.IsNull(store.Validate(token + "x"));
        Assert.IsNull(store.Validate(null));
        // Yeniden yüklenince de geçerli
        Assert.IsNotNull(new PairingStore(path).Validate(token));
        Assert.IsTrue(store.Revoke(device.Id));
        Assert.IsNull(store.Validate(token));
        Assert.IsFalse(store.Revoke(device.Id));
    }

    [TestMethod]
    public void CodeIsSingleUseAndExpires()
    {
        var clock = new ManualClock();
        var sessions = new PairingSessions(clock);
        var (code, _) = sessions.Start();
        Assert.AreEqual(PairingSessions.CodeLength, code.Length);
        Assert.IsFalse(sessions.TryConsume("WRONG123"));
        Assert.IsTrue(sessions.TryConsume(PairingSessions.Format(code).ToLowerInvariant()), "Tire ve büyük/küçük harf yoksayılır.");
        Assert.IsFalse(sessions.TryConsume(code), "Kod yalnızca bir kez kullanılabilir.");

        var (code2, _) = sessions.Start();
        clock.Advance(PairingSessions.Lifetime + TimeSpan.FromSeconds(1));
        Assert.IsFalse(sessions.TryConsume(code2));
    }

    [TestMethod]
    public void TooManyWrongGuessesCancelTheCode()
    {
        var sessions = new PairingSessions(new ManualClock());
        var (code, _) = sessions.Start();
        for (int i = 0; i < PairingSessions.MaxFailures; i++) Assert.IsFalse(sessions.TryConsume("AAAAAAAA"));
        Assert.IsFalse(sessions.TryConsume(code), "Çok sayıda yanlış denemeden sonra doğru kod da çalışmamalı.");
    }

    [TestMethod]
    public void OnlyPrivateAddressesAreAccepted()
    {
        foreach (var ok in new[] { "127.0.0.1", "::1", "10.1.2.3", "172.16.0.5", "172.31.255.1", "192.168.1.20", "169.254.3.4", "fe80::1", "fd12:3456::1", "::ffff:192.168.0.9" })
            Assert.IsTrue(LocalNetwork.IsPrivateOrLoopback(IPAddress.Parse(ok)), ok);
        foreach (var bad in new[] { "8.8.8.8", "172.32.0.1", "172.15.0.1", "192.169.0.1", "11.0.0.1", "2001:4860:4860::8888", "::ffff:8.8.8.8" })
            Assert.IsFalse(LocalNetwork.IsPrivateOrLoopback(IPAddress.Parse(bad)), bad);
        Assert.IsFalse(LocalNetwork.IsPrivateOrLoopback(null));
    }
}

[TestClass]
public class ServerTests
{
    private sealed class Rig : IAsyncDisposable
    {
        public FakeHost Host = new();
        public PairingStore Store;
        public PairingSessions Sessions = new();
        public RemoteServer Server;
        public HttpClient Client;
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "dp-remote-test-" + Guid.NewGuid().ToString("N"));

        public Rig()
        {
            Directory.CreateDirectory(_dir);
            Store = new PairingStore(Path.Combine(_dir, "devices.json"));
            Server = new RemoteServer(Host, Store, Sessions, new RemoteServerOptions { DataDirectory = _dir, Port = 0, BindAddress = IPAddress.Loopback });
            var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
            Client = new HttpClient(handler);
        }

        public async Task StartAsync()
        {
            await Server.StartAsync();
            Client.BaseAddress = new Uri($"https://127.0.0.1:{Server.Port}");
        }

        public async Task<string> PairAsync(string name = "Test Phone")
        {
            var (code, _) = Sessions.Start();
            var r = await Client.PostAsJsonAsync("/api/pair", new { code, name });
            Assert.AreEqual(HttpStatusCode.OK, r.StatusCode);
            var doc = await r.Content.ReadFromJsonAsync<JsonElement>();
            return doc.GetProperty("token").GetString()!;
        }

        public HttpRequestMessage Req(HttpMethod method, string url, string token, object? body = null)
        {
            var m = new HttpRequestMessage(method, url);
            m.Headers.Authorization = new("Bearer", token);
            if (body is not null) m.Content = JsonContent.Create(body);
            return m;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await Server.DisposeAsync();
            try { Directory.Delete(_dir, true); } catch { /* geçici klasör */ }
        }
    }

    [TestMethod]
    public async Task ServesUiAndStringsWithoutLoginButNothingElse()
    {
        await using var rig = new Rig(); await rig.StartAsync();
        var page = await rig.Client.GetAsync("/");
        Assert.AreEqual(HttpStatusCode.OK, page.StatusCode);
        StringAssert.Contains(await page.Content.ReadAsStringAsync(), "DisplayPilot");
        Assert.IsTrue(page.Headers.Contains("Content-Security-Policy"));
        var strings = await (await rig.Client.GetAsync("/api/strings")).Content.ReadFromJsonAsync<Dictionary<string, string>>();
        Assert.IsTrue(strings!.ContainsKey("nav_home") && strings.ContainsKey("m_pair_title"));
        foreach (var asset in new[] { "/app.js", "/app.css", "/manifest.webmanifest", "/icon-192.png", "/icon-512.png", "/logo.png", "/sw.js" })
            Assert.AreEqual(HttpStatusCode.OK, (await rig.Client.GetAsync(asset)).StatusCode, asset);
        var cert = await rig.Client.GetAsync("/cert.cer");
        Assert.AreEqual(HttpStatusCode.OK, cert.StatusCode);
        var bytes = await cert.Content.ReadAsByteArrayAsync();
        using var parsed = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(bytes);
        Assert.IsFalse(parsed.HasPrivateKey, "Herkese açık sertifika özel anahtar içermemeli.");
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await rig.Client.GetAsync("/api/state")).StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await rig.Client.PostAsJsonAsync("/api/apply", new { profileId = "desktop" })).StatusCode);
        Assert.IsEmpty(rig.Host.Applied);
    }

    [TestMethod]
    public async Task PairingNeedsValidCodeAndPcApproval()
    {
        await using var rig = new Rig(); await rig.StartAsync();
        Assert.AreEqual(HttpStatusCode.Gone, (await rig.Client.PostAsJsonAsync("/api/pair", new { code = "AAAAAAAA", name = "x" })).StatusCode);

        var (code, _) = rig.Sessions.Start();
        rig.Host.Approve = false;
        Assert.AreEqual(HttpStatusCode.Forbidden, (await rig.Client.PostAsJsonAsync("/api/pair", new { code, name = "Evil" })).StatusCode);
        Assert.IsEmpty(rig.Store.List(), "Reddedilen cihaz kaydedilmemeli.");
        Assert.AreEqual(HttpStatusCode.Gone, (await rig.Client.PostAsJsonAsync("/api/pair", new { code, name = "Evil" })).StatusCode, "Kod bir kez harcandı.");

        rig.Host.Approve = true;
        await rig.PairAsync("Pixel 8");
        Assert.HasCount(1, rig.Store.List());
        Assert.AreEqual("Pixel 8", rig.Host.LastApprovalName);
    }

    [TestMethod]
    public async Task PairedPhoneCanReadStateApplyAndRecover()
    {
        await using var rig = new Rig(); await rig.StartAsync();
        string token = await rig.PairAsync();

        var state = await rig.Client.SendAsync(rig.Req(HttpMethod.Get, "/api/state", token));
        Assert.AreEqual(HttpStatusCode.OK, state.StatusCode);
        var doc = await state.Content.ReadFromJsonAsync<JsonElement>();
        Assert.AreEqual("multi", doc.GetProperty("layout").GetString());

        foreach (var id in new[] { "console", "desktop", "custom:Work layout" })
            Assert.AreEqual(HttpStatusCode.OK, (await rig.Client.SendAsync(rig.Req(HttpMethod.Post, "/api/apply", token, new { profileId = id }))).StatusCode);
        CollectionAssert.AreEqual(new[] { "console", "desktop", "custom:Work layout" }, rig.Host.Applied);

        foreach (var bad in new[] { "", "boot", "custom:", "../../x", "CONSOLE", "custom:" + new string('a', 60) })
            Assert.AreEqual(HttpStatusCode.BadRequest, (await rig.Client.SendAsync(rig.Req(HttpMethod.Post, "/api/apply", token, new { profileId = bad }))).StatusCode, bad);
        Assert.HasCount(3, rig.Host.Applied);

        Assert.AreEqual(HttpStatusCode.OK, (await rig.Client.SendAsync(rig.Req(HttpMethod.Post, "/api/recover", token))).StatusCode);
        Assert.AreEqual(1, rig.Host.Recovered);
        Assert.IsTrue(rig.Host.Logs.Any(x => x.StartsWith("remote-apply")));
    }

    [TestMethod]
    public async Task LogoutAndRevokeStopAccess()
    {
        await using var rig = new Rig(); await rig.StartAsync();
        string token = await rig.PairAsync();
        Assert.AreEqual(HttpStatusCode.NoContent, (await rig.Client.SendAsync(rig.Req(HttpMethod.Post, "/api/logout", token))).StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await rig.Client.SendAsync(rig.Req(HttpMethod.Get, "/api/state", token))).StatusCode);

        string token2 = await rig.PairAsync("Second");
        rig.Store.Revoke(rig.Store.List().Single().Id);
        Assert.AreEqual(HttpStatusCode.Unauthorized, (await rig.Client.SendAsync(rig.Req(HttpMethod.Get, "/api/state", token2))).StatusCode);
    }

    [TestMethod]
    public async Task RepeatedBadTokensLockTheClientOut()
    {
        await using var rig = new Rig(); await rig.StartAsync();
        HttpStatusCode last = HttpStatusCode.OK;
        for (int i = 0; i < 14; i++) last = (await rig.Client.SendAsync(rig.Req(HttpMethod.Get, "/api/state", "bad-token-" + i))).StatusCode;
        Assert.AreEqual(HttpStatusCode.TooManyRequests, last);
    }

    [TestMethod]
    public async Task LanguagesAndLocalizedStringsCanBeChosenPerRequest()
    {
        await using var rig = new Rig(); await rig.StartAsync();
        var info = await rig.Client.GetFromJsonAsync<JsonElement>("/api/languages");
        Assert.AreEqual(5, info.GetProperty("languages").GetArrayLength());
        var tr = await rig.Client.GetFromJsonAsync<Dictionary<string, string>>("/api/strings?lang=tr");
        var de = await rig.Client.GetFromJsonAsync<Dictionary<string, string>>("/api/strings?lang=de");
        var bad = await rig.Client.GetFromJsonAsync<Dictionary<string, string>>("/api/strings?lang=xx");
        Assert.AreEqual("Genel Bakış", tr!["nav_home"]);
        Assert.AreEqual("Übersicht", de!["nav_home"]);
        Assert.IsTrue(bad!.ContainsKey("nav_home"), "Geçersiz dilde bilgisayarın diline düşülür.");
    }
}