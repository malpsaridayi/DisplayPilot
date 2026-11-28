using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using DisplayPilot.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DisplayPilot.Remote;

public sealed class RemoteServerOptions
{
    public required string DataDirectory { get; init; }
    public int Port { get; init; } = 47831;
    public int PortSearchRange { get; init; } = 10;
    public IPAddress BindAddress { get; init; } = IPAddress.Any;
}

/// <summary>
/// Telefondan kontrol için yerel ağa açılan küçük HTTPS sunucusu. Yalnızca özel ağ adreslerinden gelen isteklere
/// cevap verir; eşleşmemiş cihazlar yalnızca arayüz dosyalarını ve eşleşme uç noktasını görebilir.
/// </summary>
public sealed class RemoteServer : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record PairRequest(string? Code, string? Name);
    private sealed record ApplyRequest(string? ProfileId);

    private readonly IRemoteHost _host;
    private readonly PairingStore _store;
    private readonly PairingSessions _sessions;
    private readonly RemoteServerOptions _options;
    private readonly SemaphoreSlim _pairing = new(1, 1);
    private readonly ConcurrentDictionary<string, (int Fails, DateTimeOffset Until)> _failures = new();
    private WebApplication? _app;
    private RemoteCertificateSet? _certs;

    public RemoteServer(IRemoteHost host, PairingStore store, PairingSessions sessions, RemoteServerOptions options)
    {
        _host = host; _store = store; _sessions = sessions; _options = options;
    }

    public bool IsRunning => _app is not null;
    public int Port { get; private set; }

    /// <summary>Telefonun açacağı adresler (özel IPv4 adresleri).</summary>
    public IReadOnlyList<string> Urls() =>
        LocalNetwork.PrivateIPv4Addresses().Select(ip => $"https://{ip}:{Port}").ToArray();

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_app is not null) return;
        _certs = RemoteCertificate.LoadOrCreate(_options.DataDirectory);
        Exception? last = null;
        int range = _options.Port == 0 ? 1 : Math.Max(1, _options.PortSearchRange);
        for (int i = 0; i < range; i++)
        {
            int port = _options.Port == 0 ? 0 : _options.Port + i;
            var app = Build(port);
            try
            {
                await app.StartAsync(cancellationToken);
                _app = app;
                Port = new Uri(app.Urls.First()).Port;
                return;
            }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or InvalidOperationException)
            {
                last = ex;
                try { await app.DisposeAsync(); } catch { /* yok say */ }
            }
        }
        throw new IOException("Uzaktan kontrol için boş bir bağlantı noktası bulunamadı.", last);
    }

    public async Task StopAsync()
    {
        var app = _app; _app = null;
        if (app is null) return;
        try { await app.StopAsync(TimeSpan.FromSeconds(3)); } catch { /* kapanışta hata önemsiz */ }
        await app.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _certs?.Dispose();
        _pairing.Dispose();
    }

    private WebApplication Build(int port)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 8 * 1024;
            k.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(30);
            k.Listen(_options.BindAddress, port, o => o.UseHttps(_certs!.Server));
        });
        var app = builder.Build();

        // 1) Yalnızca yerel ağ + güvenlik başlıkları + hız sınırı
        app.Use(async (ctx, next) =>
        {
            var remote = ctx.Connection.RemoteIpAddress;
            if (!LocalNetwork.IsPrivateOrLoopback(remote))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            var h = ctx.Response.Headers;
            h["Cache-Control"] = "no-store";
            h["X-Content-Type-Options"] = "nosniff";
            h["Referrer-Policy"] = "no-referrer";
            h["X-Frame-Options"] = "DENY";
            h["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
            if (IsLockedOut(remote!.ToString()))
            {
                ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                return;
            }
            await next();
        });

        // 2) Arayüz dosyaları (herkese açık, gizli bilgi içermez)
        foreach (var (route, resource, type) in new[]
        {
            ("/", "index.html", "text/html; charset=utf-8"),
            ("/index.html", "index.html", "text/html; charset=utf-8"),
            ("/app.js", "app.js", "text/javascript; charset=utf-8"),
            ("/boot.js", "boot.js", "text/javascript; charset=utf-8"),
            ("/app.css", "app.css", "text/css; charset=utf-8"),
            ("/manifest.webmanifest", "manifest.webmanifest", "application/manifest+json"),
            ("/sw.js", "sw.js", "text/javascript; charset=utf-8"),
            ("/logo.png", "logo.png", "image/png"),
            ("/icon-192.png", "icon-192.png", "image/png"),
            ("/icon-512.png", "icon-512.png", "image/png")
        })
        {
            app.MapGet(route, () => Asset(resource, type));
        }

        // Bu bilgisayarın yerel kök sertifikası (yalnızca herkese açık kısım, özel anahtar yok). Telefona "CA sertifikası" olarak kurulursa
        // tarayıcı uyarısı kalkar ve sayfa tam ekran uygulama olarak yüklenebilir; kök yalnızca özel ağ adreslerine izin verir (Name Constraints).
        app.MapGet("/cert.cer", () => _certs is null
            ? Results.NotFound()
            : Results.File(_certs.CaPublicDer, "application/x-x509-ca-cert", "DisplayPilot-certificate.cer"));

        // 3) Herkese açık: dil metinleri ve tema renkleri (eşleşme ekranı bunlarla çizilir)
        app.MapGet("/api/strings", (HttpContext ctx) => Results.Json(StringsFor(ctx.Request.Query["lang"].ToString()), Json));
        app.MapGet("/api/languages", () => Results.Json(new { current = Loc.Current, languages = Loc.Languages.Select(x => new { code = x.Code, name = x.NativeName }) }, Json));
        app.MapGet("/api/hello", () => Results.Json(new { app = "DisplayPilot", language = Loc.Current }, Json));

        // 4) Eşleşme: tek kullanımlık kod + bilgisayarda onay
        app.MapPost("/api/pair", async (PairRequest request, HttpContext ctx) =>
        {
            string ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "?";
            if (!await _pairing.WaitAsync(0)) return Results.StatusCode(StatusCodes.Status409Conflict);
            try
            {
                if (!_sessions.TryConsume(request.Code))
                {
                    RegisterFailure(ip);
                    _host.Log("remote-pair-rejected", $"{ip}: geçersiz veya süresi dolmuş eşleştirme kodu");
                    return Results.StatusCode(StatusCodes.Status410Gone);
                }
                string name = PairingStore.CleanName(request.Name);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
                timeout.CancelAfter(TimeSpan.FromSeconds(60));
                bool allowed;
                try { allowed = await _host.ApprovePairingAsync(name, ip, timeout.Token); }
                catch (OperationCanceledException) { allowed = false; }
                if (!allowed)
                {
                    _host.Log("remote-pair-denied", $"{name} ({ip}) bilgisayarda reddedildi veya yanıtlanmadı");
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }
                var (device, token) = _store.Add(name);
                _host.Log("remote-paired", $"{device.Name} ({ip}) eşleşti");
                return Results.Json(new { token, deviceId = device.Id, deviceName = device.Name }, Json);
            }
            finally { _pairing.Release(); }
        });

        // 5) Kimlik doğrulamalı uç noktalar
        app.MapGet("/api/me", (HttpContext ctx) =>
            Authorize(ctx) is { } d ? Results.Json(new { deviceId = d.Id, deviceName = d.Name }, Json) : Results.Unauthorized());

        app.MapGet("/api/state", async (HttpContext ctx) =>
            Authorize(ctx) is null ? Results.Unauthorized() : Results.Json(await _host.GetStateAsync(ValidLanguage(ctx.Request.Query["lang"].ToString())), Json));

        app.MapPost("/api/apply", async (ApplyRequest request, HttpContext ctx) =>
        {
            var device = Authorize(ctx);
            if (device is null) return Results.Unauthorized();
            string? id = request.ProfileId;
            if (!IsValidProfileId(id)) return Results.BadRequest();
            _host.Log("remote-apply", $"{device.Name}: {id}");
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
            cts.CancelAfter(TimeSpan.FromSeconds(120));
            var result = await _host.ApplyAsync(id!, cts.Token);
            return Results.Json(result, Json);
        });

        app.MapPost("/api/recover", async (HttpContext ctx) =>
        {
            var device = Authorize(ctx);
            if (device is null) return Results.Unauthorized();
            _host.Log("remote-recover", device.Name);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
            cts.CancelAfter(TimeSpan.FromSeconds(120));
            return Results.Json(await _host.RecoverAsync(cts.Token), Json);
        });

        app.MapPost("/api/logout", (HttpContext ctx) =>
        {
            var device = Authorize(ctx);
            if (device is null) return Results.Unauthorized();
            _store.Revoke(device.Id);
            _host.Log("remote-logout", device.Name);
            return Results.NoContent();
        });

        return app;
    }

    internal static bool IsValidProfileId(string? id) =>
        id is "desktop" or "console" ||
        (id is not null && id.StartsWith("custom:", StringComparison.Ordinal) && id.Length is > 7 and <= 7 + 40 &&
         !id.Any(char.IsControl));

    private PairedDevice? Authorize(HttpContext ctx)
    {
        string ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "?";
        string header = ctx.Request.Headers.Authorization.ToString();
        string? token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : null;
        var device = _store.Validate(token);
        if (device is null) RegisterFailure(ip);
        return device;
    }

    private void RegisterFailure(string ip)
    {
        var now = DateTimeOffset.UtcNow;
        _failures.AddOrUpdate(ip, _ => (1, now),
            (_, old) =>
            {
                int fails = old.Until > now.AddMinutes(-1) || old.Fails < 10 ? old.Fails + 1 : 1;
                return fails >= 10 ? (fails, now.AddMinutes(1)) : (fails, old.Until);
            });
    }

    private bool IsLockedOut(string ip)
    {
        if (!_failures.TryGetValue(ip, out var state)) return false;
        if (state.Fails >= 10 && state.Until > DateTimeOffset.UtcNow) return true;
        if (state.Fails >= 10) _failures.TryRemove(ip, out _);
        return false;
    }

    private static IResult Asset(string name, string contentType)
    {
        var assembly = Assembly.GetExecutingAssembly();
        string? resource = assembly.GetManifestResourceNames().FirstOrDefault(x => x.EndsWith("." + name, StringComparison.Ordinal));
        var stream = resource is null ? null : assembly.GetManifestResourceStream(resource);
        return stream is null ? Results.NotFound() : Results.Stream(stream, contentType);
    }

    private static string? ValidLanguage(string? code) => Loc.IsSupported(code) ? code!.ToLowerInvariant() : null;

    private static IReadOnlyDictionary<string, string> StringsFor(string? code)
    {
        string language = ValidLanguage(code) ?? Loc.Current;
        var result = new Dictionary<string, string>(Strings.Tables["en"]);
        foreach (var (key, value) in Strings.Tables[language]) result[key] = value;
        return result;
    }
}