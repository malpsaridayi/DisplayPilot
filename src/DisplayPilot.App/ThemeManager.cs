using System.Windows;
using Microsoft.Win32;

namespace DisplayPilot.App;

internal enum AppTheme { System, Light, Dark }

/// <summary>
/// Renk temasını (sistem / açık / koyu) uygular. Kaynak sözlüğündeki fırçaların rengi yerinde değiştirilir;
/// böylece tüm pencereler ve şablonlar yeniden açılmadan güncellenir.
/// </summary>
internal static class ThemeManager
{
    private static readonly Dictionary<string, string> Dark = new()
    {
        ["AppBackground"] = "#0B1220", ["Surface"] = "#141F30", ["SurfaceRaised"] = "#1B2A40", ["SurfaceHover"] = "#253A54",
        ["Stroke"] = "#344860", ["ControlStroke"] = "#5B7594", ["TextPrimary"] = "#F3F7FC", ["TextSecondary"] = "#BDCADD",
        ["Accent"] = "#67E5C3", ["AccentDark"] = "#0D312A", ["AccentSoft"] = "#12342F", ["Warning"] = "#FFD38A",
        ["Danger"] = "#FF8F97", ["DangerSoft"] = "#3A1E2A", ["InputBackground"] = "#0D1929", ["SidebarBackground"] = "#0A1728",
        ["NavHover"] = "#14233A", ["ScrollThumb"] = "#3F5878", ["ScrollThumbHover"] = "#6C88AB",
        ["ScreenOffFill"] = "#0C1524", ["BezelBrush"] = "#2A3B55", ["BezelOffBrush"] = "#5B7594"
    };

    private static readonly Dictionary<string, string> Light = new()
    {
        ["AppBackground"] = "#F1F5F9", ["Surface"] = "#FFFFFF", ["SurfaceRaised"] = "#EDF2F7", ["SurfaceHover"] = "#E0E8F1",
        ["Stroke"] = "#CBD5E1", ["ControlStroke"] = "#74869E", ["TextPrimary"] = "#0F1A2A", ["TextSecondary"] = "#435569",
        ["Accent"] = "#0B7A62", ["AccentDark"] = "#FFFFFF", ["AccentSoft"] = "#D3F0E7", ["Warning"] = "#9A5B00",
        ["Danger"] = "#C4283A", ["DangerSoft"] = "#FBE4E8", ["InputBackground"] = "#FFFFFF", ["SidebarBackground"] = "#E7EDF4",
        ["NavHover"] = "#DCE5EF", ["ScrollThumb"] = "#B3C0D1", ["ScrollThumbHover"] = "#8497B0",
        ["ScreenOffFill"] = "#D6DFEA", ["BezelBrush"] = "#5F738F", ["BezelOffBrush"] = "#9FB0C5"
    };

    /// <summary>Vurgu renkleri: koyu (renk, üstündeki yazı, yumuşak zemin) ve açık (renk, üstündeki yazı, yumuşak zemin).</summary>
    internal sealed record Palette(string Code, string NameKey, string DarkAccent, string DarkOn, string DarkSoft, string LightAccent, string LightOn, string LightSoft);

    internal static readonly IReadOnlyList<Palette> Palettes =
    [
        new("mint", "pal_mint", "#67E5C3", "#0D312A", "#12342F", "#0B7A62", "#FFFFFF", "#D3F0E7"),
        new("ocean", "pal_ocean", "#6CB6FF", "#08243F", "#11304D", "#0B62B8", "#FFFFFF", "#D6E8FA"),
        new("violet", "pal_violet", "#B79CFF", "#22134A", "#2A1F4F", "#6A3FD1", "#FFFFFF", "#E6DEFA"),
        new("sunset", "pal_sunset", "#FFAA6B", "#3F1D05", "#43281A", "#B4500B", "#FFFFFF", "#FBE3D1"),
        new("rose", "pal_rose", "#FF8FB1", "#45101F", "#4A1F2E", "#C2185B", "#FFFFFF", "#FADCE7"),
        new("graphite", "pal_graphite", "#C9D4E3", "#1A2330", "#2A3441", "#36485F", "#FFFFFF", "#DEE5EE")
    ];

    internal static Palette CurrentPalette { get; private set; } = Palettes[0];

    internal static Palette FindPalette(string? code) =>
        Palettes.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase)) ?? Palettes[0];

    /// <summary>Her zaman koyu zeminli tanıma katmanı için paletin koyu vurgu rengi.</summary>
    internal static System.Drawing.Color DarkAccentDrawing
    {
        get
        {
            var c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(CurrentPalette.DarkAccent);
            return System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        }
    }

    internal static AppTheme Mode { get; private set; } = AppTheme.Dark;
    internal static bool IsDark { get; private set; } = true;
    /// <summary>Şu an uygulanan renkler (anahtar → #RRGGBB); telefon arayüzü bunları yansıtır.</summary>
    internal static IReadOnlyDictionary<string, string> CurrentColors { get; private set; } = new Dictionary<string, string>();

    /// <summary>Tema uygulandıktan sonra tetiklenir (başlıkları, tepsi menüsünü vb. yenilemek için).</summary>
    internal static event Action? Changed;

    internal static AppTheme Parse(string? value) => value?.ToLowerInvariant() switch
    {
        "light" => AppTheme.Light,
        "dark" => AppTheme.Dark,
        _ => AppTheme.System
    };

    internal static string ToText(AppTheme mode) => mode.ToString().ToLowerInvariant();

    internal static bool SystemUsesDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception) { return true; }
    }

    internal static void SetPalette(string? code) => Apply(Mode, code);

    internal static void Apply(AppTheme mode, string? paletteCode = null)
    {
        Mode = mode;
        if (paletteCode is not null) CurrentPalette = FindPalette(paletteCode);
        IsDark = mode == AppTheme.Dark || (mode == AppTheme.System && SystemUsesDark());
        var palette = new Dictionary<string, string>(IsDark ? Dark : Light)
        {
            ["Accent"] = IsDark ? CurrentPalette.DarkAccent : CurrentPalette.LightAccent,
            ["AccentDark"] = IsDark ? CurrentPalette.DarkOn : CurrentPalette.LightOn,
            ["AccentSoft"] = IsDark ? CurrentPalette.DarkSoft : CurrentPalette.LightSoft
        };
        CurrentColors = palette;
        var resources = System.Windows.Application.Current.Resources;
        foreach (var (key, hex) in palette)
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            // Yeni fırça atanır: DynamicResource kullanan her öğe kendiliğinden yenilenir (donmuş fırçalar sorun çıkarmaz).
            var brush = new System.Windows.Media.SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }
        Changed?.Invoke();
    }

    /// <summary>"Sistem" seçiliyken Windows teması değişirse uygulamayı da günceller.</summary>
    internal static void WatchSystem()
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (Mode != AppTheme.System || e.Category != UserPreferenceCategory.General) return;
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => Apply(AppTheme.System)));
        };
    }
}