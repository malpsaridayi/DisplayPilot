using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Input;
using Microsoft.Win32;

namespace DisplayPilot.App;

internal sealed class UiSettings
{
    public int HotkeyKey { get; set; } = (int)Key.F12;
    public int HotkeyModifiers { get; set; } = (int)(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
    public bool StartWithWindows { get; set; }
    /// <summary>Arayüz dili kodu (ör. "tr"); boşsa Windows diline göre seçilir.</summary>
    public string? Language { get; set; }
    /// <summary>Renk teması: "system", "light" veya "dark"; boşsa sistem.</summary>
    public string? Theme { get; set; }
    /// <summary>Vurgu renk paleti kodu (ör. "ocean"); boşsa nane.</summary>
    public string? Palette { get; set; }
    /// <summary>Telefondan uzaktan kontrol (yerel ağ). Varsayılan kapalı.</summary>
    public bool RemoteEnabled { get; set; }
    public int RemotePort { get; set; } = 47831;
    /// <summary>Son başarılı ekran seçimi: desktop, console, custom:ad veya monitor-selection.</summary>
    public string? BootProfileId { get; set; }
    /// <summary>Monitör alt kümesi için doğrulanmış mantıksal ekran kimlikleri.</summary>
    public List<string> BootMonitorIds { get; set; } = [];
    public string? BootPrimaryId { get; set; }
    /// <summary>Son başarılı seçimin kısa açıklaması (arayüzde gösterilir).</summary>
    public string? BootLayoutText { get; set; }
    /// <summary>Uygulama Windows ile başlayınca kayıtlı açılış düzeni kendiliğinden uygulansın mı?</summary>
    public bool BootAutoApply { get; set; } = true;
    /// <summary>DisplayPilot kapatma eylemi Masaüstü'nü kaydeder; normal yeniden başlatma son seçimi korur.</summary>
    public bool DesktopOnPowerOn { get; set; }

    internal string HotkeyLabel => $"{(ModifierKeys)HotkeyModifiers}+{(Key)HotkeyKey}";
}

internal sealed class UiSettingsStore
{
    private readonly string _path;

    internal UiSettingsStore(string? path = null) => _path = path ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DisplayPilot", "ui-settings.json");

    internal UiSettings Load()
    {
        if (!File.Exists(_path)) return new UiSettings();
        try { return JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(_path)) ?? new UiSettings(); }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            LocalEventLog.Write("settings-read-error", ex.GetType().Name + ": " + ex.Message);
            return new UiSettings();
        }
    }

    internal void Save(UiSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, _path, true);
    }

    internal static bool EnsureStartup(bool installedCopy) => StartupRegistration.Ensure(installedCopy);

    internal static void SetStartup(bool enabled) => StartupRegistration.Set(enabled);
}
