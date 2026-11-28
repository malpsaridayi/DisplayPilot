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

    internal static void SetStartup(bool enabled)
    {
        string startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        string shortcutPath = Path.Combine(startupFolder, "DisplayPilot Auto Start.lnk");
        if (enabled)
        {
            Directory.CreateDirectory(startupFolder);
            var shellType = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("Windows Başlangıç kısayolu oluşturulamıyor.");
            object shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic shortcut = shellType.InvokeMember("CreateShortcut",
                    System.Reflection.BindingFlags.InvokeMethod, null, shell, [shortcutPath])!;
                try
                {
                    shortcut.TargetPath = Environment.ProcessPath
                        ?? throw new InvalidOperationException("Uygulama yolu bulunamadı.");
                    shortcut.Arguments = "--startup";
                    shortcut.WorkingDirectory = AppContext.BaseDirectory;
                    shortcut.Description = "DisplayPilot tepside başlat";
                    shortcut.Save();
                }
                finally { Marshal.FinalReleaseComObject(shortcut); }
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }
        else if (File.Exists(shortcutPath)) File.Delete(shortcutPath);

        // Remove the older Run registration so a user session starts one instance.
        using var key = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true)
            ?? throw new InvalidOperationException("Windows başlangıç ayarına erişilemiyor.");
        key.DeleteValue("DisplayPilot", throwOnMissingValue: false);
    }
}
