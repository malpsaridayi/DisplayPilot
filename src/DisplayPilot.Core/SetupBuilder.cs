using System.Security.Cryptography;
using System.Text;

namespace DisplayPilot.Core;

/// <summary>Kurulum penceresinde listelenen, Windows'un algıladığı bir ekran.</summary>
public sealed record SetupDisplay(DisplayObservation Observation, bool IsActive, int? X);

/// <summary>Kullanıcının bir ekran için verdiği karar.</summary>
public sealed record SetupChoice(string MonitorDevicePath, bool Include, string Name, DisplayRole Role);

public enum SetupIssueKind
{
    NothingIncluded, NoMonitor, TooManyConsole, EmptyName, DuplicateName,
    MonitorNotActive, ConsoleActiveWithMonitors
}

/// <param name="IsBlocking">Doğruysa kaydı engeller; değilse yalnızca bilgi/uyarıdır.</param>
public sealed record SetupIssue(SetupIssueKind Kind, string? Subject, bool IsBlocking);

/// <summary>
/// İlk açılış (veya yeniden eşleştirme) kurulumunun donanımdan bağımsız mantığı: kullanıcının kararlarını doğrular ve
/// onaylı kimlikleri ile Çoklu Ekran / Konsol profillerini üretir. Windows'a hiçbir şey yazmaz.
/// </summary>
public static class SetupBuilder
{
    public static IReadOnlyList<SetupIssue> Validate(IReadOnlyList<SetupDisplay> displays, IReadOnlyList<SetupChoice> choices)
    {
        var issues = new List<SetupIssue>();
        var included = Included(displays, choices);
        if (included.Count == 0) { issues.Add(new(SetupIssueKind.NothingIncluded, null, true)); return issues; }

        var monitors = included.Where(x => x.Choice.Role == DisplayRole.Monitor).ToArray();
        var consoles = included.Where(x => x.Choice.Role == DisplayRole.Console).ToArray();
        if (monitors.Length == 0) issues.Add(new(SetupIssueKind.NoMonitor, null, true));
        if (consoles.Length > 1) issues.Add(new(SetupIssueKind.TooManyConsole, null, true));

        foreach (var item in included)
            if (string.IsNullOrWhiteSpace(item.Choice.Name))
                issues.Add(new(SetupIssueKind.EmptyName, item.Display.Observation.MonitorDevicePath, true));
        foreach (var group in included.Where(x => !string.IsNullOrWhiteSpace(x.Choice.Name))
            .GroupBy(x => x.Choice.Name.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            issues.Add(new(SetupIssueKind.DuplicateName, group.Key, true));

        // Çoklu Ekran düzeni, kurulum anında açık olan monitörlerin yerleşimidir; kapalı monitör referans oluşturamaz.
        foreach (var item in monitors.Where(x => !x.Display.IsActive))
            issues.Add(new(SetupIssueKind.MonitorNotActive, item.Choice.Name, true));
        if (consoles.Any(x => x.Display.IsActive) && monitors.Length > 0)
            issues.Add(new(SetupIssueKind.ConsoleActiveWithMonitors, consoles[0].Choice.Name, false));
        return issues;
    }

    /// <summary>
    /// Kimlikleri ve profilleri üretir. Aynı cihaz yoluyla eşleşen eski kimliklerin <c>ScreenId</c> değeri korunur;
    /// o kimlikleri kullanan özel profiller de (tüm ekranları hâlâ varsa) korunur. Dahil edilmeyen veya bağlı
    /// olmayan ekranlar kaldırılır.
    /// </summary>
    public static ProfileStoreDocument Build(IReadOnlyList<SetupDisplay> displays, IReadOnlyList<SetupChoice> choices,
        ProfileStoreDocument? existing = null)
    {
        if (Validate(displays, choices).Any(x => x.IsBlocking))
            throw new InvalidOperationException("Setup choices are not valid.");
        existing ??= ProfileStoreDocument.Empty;
        var included = Included(displays, choices);

        // Monitörler gerçek yerleşimlerine göre soldan sağa, ardından konsol ekranı.
        var ordered = included
            .OrderBy(x => x.Choice.Role == DisplayRole.Console ? 1 : 0)
            .ThenBy(x => x.Display.X ?? int.MaxValue)
            .ThenBy(x => x.Choice.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var identities = new List<DisplayIdentity>();
        for (int i = 0; i < ordered.Length; i++)
        {
            var obs = ordered[i].Display.Observation;
            var old = existing.Identities.FirstOrDefault(x => string.Equals(x.MonitorDevicePath,
                obs.MonitorDevicePath, StringComparison.OrdinalIgnoreCase));
            string id = old?.ScreenId ?? NewScreenId(obs.MonitorDevicePath!, usedIds);
            usedIds.Add(id);
            identities.Add(new DisplayIdentity(id, obs.MonitorDevicePath, obs.PnpInstanceId,
                obs.EdidManufacturerId, obs.EdidProductCodeId, obs.EdidSerialNumber, obs.AdapterId, obs.TargetId,
                obs.Connection, obs.ConnectorInstance, true, ordered[i].Choice.Name.Trim(), ordered[i].Choice.Role, i));
        }

        var profiles = new List<DisplayProfile>
        {
            new("Desktop", DisplayProfileKind.Desktop,
                identities.Where(x => x.Role == DisplayRole.Monitor).Select(x => x.ScreenId).ToArray(), null)
        };
        var console = identities.FirstOrDefault(x => x.Role == DisplayRole.Console);
        if (console is not null)
            profiles.Add(new("Console", DisplayProfileKind.Console, [console.ScreenId], console.ScreenId));

        // Özel profiller yalnızca tüm ekranları hâlâ tanımlıysa korunur.
        var ids = identities.Select(x => x.ScreenId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var custom in existing.Profiles.Where(x => x.Kind == DisplayProfileKind.Custom))
            if (custom.ActiveScreenIds.All(ids.Contains)) profiles.Add(custom);

        return new ProfileStoreDocument(ProfileStoreDocument.CurrentSchemaVersion, identities, profiles);
    }

    /// <summary>Rolsüz ekranlar için varsayılan öneri: HDMI bağlantısı konsol (TV), diğerleri monitör.</summary>
    public static DisplayRole SuggestRole(DisplayObservation observation) =>
        string.Equals(observation.Connection, "HDMI", StringComparison.OrdinalIgnoreCase)
            ? DisplayRole.Console : DisplayRole.Monitor;

    private static List<(SetupDisplay Display, SetupChoice Choice)> Included(
        IReadOnlyList<SetupDisplay> displays, IReadOnlyList<SetupChoice> choices) =>
        choices.Where(c => c.Include)
            .Select(c => (Display: displays.FirstOrDefault(d => string.Equals(d.Observation.MonitorDevicePath,
                c.MonitorDevicePath, StringComparison.OrdinalIgnoreCase)), Choice: c))
            .Where(x => x.Display is not null && !string.IsNullOrWhiteSpace(x.Display.Observation.MonitorDevicePath))
            .Select(x => (x.Display!, x.Choice)).ToList();

    private static string NewScreenId(string devicePath, HashSet<string> used)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(devicePath.ToUpperInvariant())))
            .ToLowerInvariant();
        for (int length = 8; length <= hash.Length; length += 2)
        {
            string id = "screen-" + hash[..length];
            if (!used.Contains(id)) return id;
        }
        throw new InvalidOperationException("Could not create a unique screen ID.");
    }
}
