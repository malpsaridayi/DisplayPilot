namespace DisplayPilot.Core;

public enum DisplayState { Disconnected, DetectedInactive, Active, Unknown, Transitioning }
public enum DisplayProfileKind { Desktop, Console, Custom, MonitorSelection }
public enum IdentityResolutionStatus { Resolved, NeedsConfirmation, Ambiguous, Unknown }
public enum ProfileTransitionStatus { Ready, Rejected }

/// <summary>Monitor: Çoklu Ekran Modu'na dahil olur. Console: Konsol Modu'nda tek başına açılan ekran (ör. TV).</summary>
public enum DisplayRole { Monitor, Console }

// ScreenId is a user-confirmed logical name. Adapter/target IDs and GDI names are observations, not permanent keys.
// DisplayName, Role and Order are user-facing metadata; older files without them are upgraded by LegacyIdentityUpgrader.
public sealed record DisplayIdentity(
    string ScreenId,
    string? MonitorDevicePath,
    string? PnpInstanceId,
    ushort? EdidManufacturerId,
    ushort? EdidProductCodeId,
    string? EdidSerialNumber,
    string? LastAdapterId,
    uint? LastTargetId,
    string? LastConnection,
    uint? LastConnectorInstance,
    bool UserConfirmed,
    string? DisplayName = null,
    DisplayRole? Role = null,
    int? Order = null);

public sealed record DisplayObservation(
    string? MonitorDevicePath,
    string? PnpInstanceId,
    ushort? EdidManufacturerId,
    ushort? EdidProductCodeId,
    string? EdidSerialNumber,
    string AdapterId,
    uint TargetId,
    string Connection,
    uint? ConnectorInstance,
    DisplayState State,
    bool TargetAvailable,
    string? FriendlyName = null);

// Domain snapshot only. Phase 2 must separately capture complete native path/mode arrays before any write.
public sealed record DisplaySnapshot(DateTimeOffset CapturedAt, IReadOnlyList<DisplayObservation> Displays);

public sealed record DisplayProfile(
    string Name,
    DisplayProfileKind Kind,
    IReadOnlyList<string> ActiveScreenIds,
    string? PrimaryScreenId)
{
    /// <summary>Çoklu Ekran profili: verilen tüm monitörler (bir veya daha fazla) açık kalır.</summary>
    public static DisplayProfile Desktop(params string[] monitorScreenIds) =>
        new("Desktop", DisplayProfileKind.Desktop, monitorScreenIds, null);

    /// <summary>Konsol profili: yalnız verilen tek konsol (TV) ekranı açık kalır ve birincil olur.</summary>
    public static DisplayProfile Console(string consoleScreenId) =>
        new("Console", DisplayProfileKind.Console, [consoleScreenId], consoleScreenId);
}

public sealed record IdentityResolution(int ObservationIndex, string? ScreenId,
    IdentityResolutionStatus Status, string Evidence);

// This is a calculation, not an application result. No Windows API write is performed in Phase 1.
public sealed record ProfileTransitionResult(
    ProfileTransitionStatus Status,
    string ProfileName,
    IReadOnlyDictionary<string, bool> DesiredActiveStates,
    string? PrimaryScreenId,
    IReadOnlyList<string> Reasons)
{
    public bool CanApply => Status == ProfileTransitionStatus.Ready;
}

public sealed record ProfileStoreDocument(
    int SchemaVersion,
    IReadOnlyList<DisplayIdentity> Identities,
    IReadOnlyList<DisplayProfile> Profiles)
{
    public const int CurrentSchemaVersion = 1;
    public static ProfileStoreDocument Empty => new(CurrentSchemaVersion, [], []);
}
