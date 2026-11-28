using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DisplayPilot.Remote;

/// <summary>Eşleşmiş bir telefon. Anahtarın kendisi saklanmaz, yalnızca SHA-256 özeti tutulur.</summary>
public sealed record PairedDevice(string Id, string Name, string TokenHash, DateTimeOffset CreatedUtc, DateTimeOffset LastSeenUtc);

/// <summary>Eşleşmiş cihazlar ve erişim anahtarları (remote-devices.json). İş parçacığı güvenlidir.</summary>
public sealed class PairingStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path;
    private readonly object _gate = new();
    private readonly TimeProvider _clock;
    private List<PairedDevice> _devices;
    private DateTimeOffset _lastSave = DateTimeOffset.MinValue;

    public PairingStore(string path, TimeProvider? clock = null)
    {
        _path = path;
        _clock = clock ?? TimeProvider.System;
        _devices = Load();
    }

    /// <summary>Liste değiştiğinde (ekleme / silme) tetiklenir.</summary>
    public event Action? Changed;

    public IReadOnlyList<PairedDevice> List()
    {
        lock (_gate) return _devices.ToArray();
    }

    /// <summary>Yeni cihaz ekler ve yalnızca bir kez gösterilecek erişim anahtarını döndürür.</summary>
    public (PairedDevice Device, string Token) Add(string name)
    {
        string token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var now = _clock.GetUtcNow();
        var device = new PairedDevice(Guid.NewGuid().ToString("N"), CleanName(name), Hash(token), now, now);
        lock (_gate)
        {
            _devices.Add(device);
            Save();
        }
        Changed?.Invoke();
        return (device, token);
    }

    /// <summary>Anahtar geçerliyse cihazı döndürür; sabit sürede karşılaştırır.</summary>
    public PairedDevice? Validate(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 200) return null;
        byte[] candidate = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        lock (_gate)
        {
            PairedDevice? match = null;
            foreach (var device in _devices)
            {
                byte[] stored;
                try { stored = Convert.FromHexString(device.TokenHash); } catch (FormatException) { continue; }
                if (CryptographicOperations.FixedTimeEquals(stored, candidate)) match = device; // erken çıkış yok
            }
            if (match is null) return null;
            var now = _clock.GetUtcNow();
            int index = _devices.FindIndex(x => x.Id == match.Id);
            match = match with { LastSeenUtc = now };
            _devices[index] = match;
            if (now - _lastSave > TimeSpan.FromMinutes(1)) Save();
            return match;
        }
    }

    public bool Revoke(string id)
    {
        bool removed;
        lock (_gate)
        {
            removed = _devices.RemoveAll(x => x.Id == id) > 0;
            if (removed) Save();
        }
        if (removed) Changed?.Invoke();
        return removed;
    }

    public void RevokeAll()
    {
        lock (_gate) { _devices.Clear(); Save(); }
        Changed?.Invoke();
    }

    internal static string CleanName(string? name)
    {
        var chars = (name ?? "").Where(c => !char.IsControl(c)).ToArray();
        string cleaned = new string(chars).Trim();
        if (cleaned.Length > 40) cleaned = cleaned[..40];
        return cleaned.Length == 0 ? "Phone" : cleaned;
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private List<PairedDevice> Load()
    {
        try
        {
            if (!File.Exists(_path)) return [];
            return JsonSerializer.Deserialize<List<PairedDevice>>(File.ReadAllText(_path)) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException) { return []; }
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_devices, Options));
        File.Move(temp, _path, true);
        _lastSave = _clock.GetUtcNow();
    }
}