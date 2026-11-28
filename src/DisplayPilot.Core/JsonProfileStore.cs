using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace DisplayPilot.Core;

public sealed class JsonProfileStore : IProfileStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly string _filePath;
    private readonly IReadOnlyList<IProfileSchemaMigration> _migrations;

    public JsonProfileStore(string? filePath = null, IEnumerable<IProfileSchemaMigration>? migrations = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DisplayPilot", "profiles.json");
        _migrations = migrations?.ToArray() ?? [];
    }

    public async Task<ProfileStoreDocument> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_filePath)) return ProfileStoreDocument.Empty;
        string json = await File.ReadAllTextAsync(_filePath, cancellationToken);
        JsonObject root;
        try { root = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("JSON root must be an object."); }
        catch (JsonException ex) { throw new InvalidDataException("Profile JSON is invalid.", ex); }
        if (root["schemaVersion"] is null || !int.TryParse(root["schemaVersion"]!.ToString(), out int version))
            throw new InvalidDataException("Profile schemaVersion is missing or invalid.");
        if (version > ProfileStoreDocument.CurrentSchemaVersion)
            throw new InvalidDataException($"Profile schema {version} is newer than this application supports.");
        while (version < ProfileStoreDocument.CurrentSchemaVersion)
        {
            var migration = _migrations.SingleOrDefault(m => m.FromVersion == version);
            if (migration is null || migration.ToVersion <= version ||
                migration.ToVersion > ProfileStoreDocument.CurrentSchemaVersion)
                throw new InvalidDataException($"No valid migration from profile schema {version}.");
            root = migration.Migrate(root);
            version = migration.ToVersion;
            root["schemaVersion"] = version;
        }
        ProfileStoreDocument document;
        try { document = root.Deserialize<ProfileStoreDocument>(Options) ?? throw new JsonException("Document is null."); }
        catch (JsonException ex) { throw new InvalidDataException("Profile document cannot be read.", ex); }
        Validate(document);
        return document;
    }

    public async Task SaveAsync(ProfileStoreDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        Validate(document);
        string directory = Path.GetDirectoryName(_filePath) ?? throw new InvalidOperationException("Profile path has no directory.");
        Directory.CreateDirectory(directory);
        string temp = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(document, Options), new UTF8Encoding(false), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temp, _filePath, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static void Validate(ProfileStoreDocument document)
    {
        if (document.SchemaVersion != ProfileStoreDocument.CurrentSchemaVersion)
            throw new InvalidDataException($"Expected profile schema {ProfileStoreDocument.CurrentSchemaVersion}.");
        if (document.Identities is null || document.Profiles is null)
            throw new InvalidDataException("Profiles and identities are required.");
        if (document.Identities.Any(x => string.IsNullOrWhiteSpace(x.ScreenId)) ||
            document.Identities.GroupBy(x => x.ScreenId, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            throw new InvalidDataException("Screen IDs must be nonempty and unique.");
        if (document.Profiles.Any(x => string.IsNullOrWhiteSpace(x.Name)) ||
            document.Profiles.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            throw new InvalidDataException("Profile names must be nonempty and unique.");
        foreach (var profile in document.Profiles)
        {
            if (profile.ActiveScreenIds is null || profile.ActiveScreenIds.Count == 0 ||
                profile.ActiveScreenIds.Any(string.IsNullOrWhiteSpace) ||
                profile.ActiveScreenIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != profile.ActiveScreenIds.Count ||
                (profile.PrimaryScreenId is not null &&
                 !profile.ActiveScreenIds.Contains(profile.PrimaryScreenId, StringComparer.OrdinalIgnoreCase)))
                throw new InvalidDataException($"Profile '{profile.Name}' has invalid active/primary screen IDs.");
        }
    }
}
