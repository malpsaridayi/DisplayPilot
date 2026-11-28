using System.Text.Json.Nodes;

namespace DisplayPilot.Core;

public interface IDisplayTopologyReader
{
    Task<DisplaySnapshot> ReadAsync(CancellationToken cancellationToken = default);
}

public interface IDisplayIdentityResolver
{
    IReadOnlyList<IdentityResolution> Resolve(DisplaySnapshot snapshot, IReadOnlyList<DisplayIdentity> identities);
}

public interface IProfileStore
{
    Task<ProfileStoreDocument> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(ProfileStoreDocument document, CancellationToken cancellationToken = default);
}

public interface IProfileSchemaMigration
{
    int FromVersion { get; }
    int ToVersion { get; }
    JsonObject Migrate(JsonObject document);
}
