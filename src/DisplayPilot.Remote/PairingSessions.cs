using System.Security.Cryptography;
using System.Text;

namespace DisplayPilot.Remote;

/// <summary>
/// Tek kullanımlık, kısa ömürlü eşleştirme kodu. Bilgisayar kodu QR olarak gösterir; telefon okutunca
/// kod bir kez kullanılabilir ve birkaç yanlış denemede iptal olur.
/// </summary>
public sealed class PairingSessions
{
    private const string Alphabet = "ABCDEFGHJKMNPQRSTVWXYZ23456789";
    public const int CodeLength = 8;
    public const int MaxFailures = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(3);

    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private string? _code;
    private DateTimeOffset _expires;
    private int _failures;

    public PairingSessions(TimeProvider? clock = null) => _clock = clock ?? TimeProvider.System;

    /// <summary>Kod kullanıldığında veya iptal edildiğinde tetiklenir.</summary>
    public event Action? Ended;

    public bool IsActive
    {
        get { lock (_gate) return _code is not null && _clock.GetUtcNow() < _expires; }
    }

    public DateTimeOffset? ExpiresUtc
    {
        get { lock (_gate) return _code is null ? null : _expires; }
    }

    /// <summary>Yeni kod üretir; varsa eskisini iptal eder. Kod "XXXX-XXXX" biçiminde gösterilir.</summary>
    public (string Code, DateTimeOffset ExpiresUtc) Start()
    {
        var chars = new char[CodeLength];
        for (int i = 0; i < chars.Length; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        string code = new(chars);
        lock (_gate)
        {
            _code = code;
            _expires = _clock.GetUtcNow() + Lifetime;
            _failures = 0;
            return (code, _expires);
        }
    }

    /// <summary>Kod doğruysa ve süresi dolmadıysa tüketir (bir daha kullanılamaz).</summary>
    public bool TryConsume(string? input)
    {
        string normalized = Normalize(input);
        bool ended = false, ok = false;
        lock (_gate)
        {
            if (_code is null) return false;
            if (_clock.GetUtcNow() >= _expires) { _code = null; ended = true; }
            else if (normalized.Length == CodeLength &&
                CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(_code), Encoding.ASCII.GetBytes(normalized)))
            { _code = null; ok = true; ended = true; }
            else if (++_failures >= MaxFailures) { _code = null; ended = true; }
        }
        if (ended) Ended?.Invoke();
        return ok;
    }

    public void Cancel()
    {
        bool had;
        lock (_gate) { had = _code is not null; _code = null; }
        if (had) Ended?.Invoke();
    }

    public static string Format(string code) => code.Length == CodeLength ? code[..4] + "-" + code[4..] : code;

    internal static string Normalize(string? input) =>
        new((input ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}