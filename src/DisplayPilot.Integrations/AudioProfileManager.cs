using DisplayPilot.Core;
using System.Text.Json;

namespace DisplayPilot.Integrations;

public sealed record AudioDefaults(string? ConsoleId, string? MultimediaId);
public sealed record AudioActionResult(bool Success, string Message);

public interface IAudioDefaultsStore
{
    AudioDefaults? Load();
    void Save(AudioDefaults defaults);
    void Clear();
}

public sealed class FileAudioDefaultsStore : IAudioDefaultsStore
{
    private readonly string _path;

    public FileAudioDefaultsStore(string? path = null) => _path = path ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "DisplayPilot", "previous-audio-defaults.json");

    public AudioDefaults? Load() => File.Exists(_path)
        ? JsonSerializer.Deserialize<AudioDefaults>(File.ReadAllText(_path))
        : null;

    public void Save(AudioDefaults defaults)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(defaults));
        File.Move(temp, _path, true);
    }

    public void Clear()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }
}

/// <summary>Runs only after the caller has confirmed a display transition.</summary>
public sealed class AudioProfileManager(IAudioEndpoints endpoints, IAudioDefaultsStore store)
{
    public AudioDefaults CaptureBeforeConsole() => new(
        endpoints.GetDefault(AudioRole.Console), endpoints.GetDefault(AudioRole.Multimedia));

    /// <summary>
    /// Konsol (TV) ekranının sesini seçer. Ses çıkışı, ekranın Windows'taki adıyla eşleşen etkin çıkıştır
    /// (HDMI/DisplayPort ses cihazları "ekran adı (ses aygıtı)" biçiminde adlandırılır). Tam olarak bir eşleşme
    /// yoksa mevcut ses ayarı korunur.
    /// </summary>
    public AudioActionResult ApplyConsole(AudioDefaults? before, string? consoleDisplayName)
    {
        if (before is null) return new(false, Loc.T("au_noprev"));
        if (string.IsNullOrWhiteSpace(consoleDisplayName))
            return new(false, Loc.T("au_noname"));
        var matches = endpoints.ActiveOutputs().Where(x =>
            x.Name.Contains(consoleDisplayName.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
            return new(false, matches.Length == 0
                ? Loc.T("au_none")
                : Loc.T("au_multi"));
        AudioDefaults original = store.Load() ?? before;
        store.Save(original); // Persist before the first audio write.
        try
        {
            SetAndVerify(matches[0].Id, AudioRole.Console);
            SetAndVerify(matches[0].Id, AudioRole.Multimedia);
            return new(true, Loc.T("au_selected") + matches[0].Name);
        }
        catch (Exception ex)
        {
            try
            {
                Restore(original);
                store.Clear();
                return new(false, Loc.T("au_setfail") + ex.Message);
            }
            catch (Exception restoreEx)
            {
                return new(false, Loc.T("au_setfail2") + restoreEx.Message);
            }
        }
    }

    public AudioActionResult ApplyDesktop()
    {
        AudioDefaults? previous = store.Load();
        if (previous is null) return new(true, Loc.T("au_noprevrec"));
        try
        {
            Restore(previous);
            store.Clear();
            return new(true, Loc.T("au_restored"));
        }
        catch (Exception ex)
        {
            return new(false, Loc.T("au_restorefail") + ex.Message);
        }
    }

    private void Restore(AudioDefaults previous)
    {
        var activeIds = endpoints.ActiveOutputs().Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string? id in new[] { previous.ConsoleId, previous.MultimediaId })
            if (id is not null && !activeIds.Contains(id))
                throw new InvalidOperationException(Loc.T("au_exc_inactive"));
        if (previous.ConsoleId is not null) SetAndVerify(previous.ConsoleId, AudioRole.Console);
        if (previous.MultimediaId is not null) SetAndVerify(previous.MultimediaId, AudioRole.Multimedia);
    }

    private void SetAndVerify(string id, AudioRole role)
    {
        if (string.Equals(endpoints.GetDefault(role), id, StringComparison.OrdinalIgnoreCase)) return;
        endpoints.SetDefault(id, role);
        if (!string.Equals(endpoints.GetDefault(role), id, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Loc.T("au_exc_verify"));
    }
}
