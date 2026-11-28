using System.Globalization;

namespace DisplayPilot.Core;

/// <summary>Desteklenen arayüz dili: kod (ör. "tr") ve kendi dilindeki adı.</summary>
public sealed record UiLanguage(string Code, string NativeName);

/// <summary>
/// Arayüz metinleri için hafif yerelleştirme. Metinler dile göre <see cref="Strings"/> sözlüklerinden gelir;
/// seçili dilde yoksa İngilizce, o da yoksa Türkçe, o da yoksa anahtar gösterilir.
/// </summary>
public static class Loc
{
    public static IReadOnlyList<UiLanguage> Languages { get; } =
    [
        new("tr", "Türkçe"), new("en", "English"), new("de", "Deutsch"), new("fr", "Français"), new("es", "Español")
    ];

    private static string _current = "tr";
    public static string Current => _current;

    /// <summary>Dil değiştiğinde tetiklenir (arayüz yenilemek için).</summary>
    public static event Action? Changed;

    public static bool IsSupported(string? code) =>
        code is not null && Languages.Any(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Kayıtlı dil yoksa Windows dili desteklenirse o, değilse İngilizce.</summary>
    public static string Detect(string? saved)
    {
        if (IsSupported(saved)) return saved!.ToLowerInvariant();
        string system = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return IsSupported(system) ? system.ToLowerInvariant() : "en";
    }

    public static void Set(string code)
    {
        code = IsSupported(code) ? code.ToLowerInvariant() : "en";
        if (code == _current) return;
        _current = code;
        Changed?.Invoke();
    }

    /// <summary>Olay tetiklemeden dili ayarlar (başlangıçta).</summary>
    public static void SetSilently(string code) => _current = IsSupported(code) ? code.ToLowerInvariant() : "en";

    [ThreadStatic] private static string? _override;

    /// <summary>
    /// Bu iş parçacığında, <c>using</c> bloğu bitene kadar metinleri başka bir dilde üretir (ör. telefon için).
    /// Yalnızca çağıran iş parçacığını etkiler; uygulamanın kendi dili değişmez.
    /// </summary>
    public static IDisposable Use(string? code)
    {
        string? previous = _override;
        if (IsSupported(code)) _override = code!.ToLowerInvariant();
        return new Scope(() => _override = previous);
    }

    private sealed class Scope(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }

    public static string T(string key)
    {
        if (Strings.Tables.TryGetValue(_override ?? _current, out var table) && table.TryGetValue(key, out var value)) return value;
        if (Strings.Tables["en"].TryGetValue(key, out value)) return value;
        if (Strings.Tables["tr"].TryGetValue(key, out value)) return value;
        return key;
    }

    public static string F(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(key), args);
}