using DisplayPilot.Core;
using N = DisplayPilot.Windows.DisplayConfigNative;

namespace DisplayPilot.Windows;

public sealed class DisplayConfigReader : IDisplayTopologyReader
{
    private const uint QueryAwareness = N.QDC_VIRTUAL_MODE_AWARE | N.QDC_VIRTUAL_REFRESH_RATE_AWARE;

    public IReadOnlyList<string> ReadSavedDisplayPaths()
    {
        var (paths, _, topologyId) = N.QueryDatabaseCurrent();
        return paths.Select(path =>
            $"topology={topologyId} active={(path.Flags & N.PATH_ACTIVE) != 0} " +
            $"adapter={N.Adapter(path.TargetInfo.AdapterId)} target={path.TargetInfo.Id} " +
            $"name={N.Clean(N.TargetName(path.TargetInfo)?.MonitorFriendlyDeviceName) ?? "?"}")
            .ToArray();
    }

    public Task<DisplaySnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Capture().DomainSnapshot);
    }

    public TopologyCapture Capture()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            throw new PlatformNotSupportedException("Windows 11 is required for virtual refresh rate awareness.");
        var (active, modes) = N.Query(N.QDC_ONLY_ACTIVE_PATHS | QueryAwareness);
        var (all, _) = N.Query(N.QDC_ALL_PATHS | QueryAwareness);
        var activeKeys = active.Select(p => TargetKey.From(p.TargetInfo)).ToHashSet();
        var activeFromAll = all.Where(p => (p.Flags & N.PATH_ACTIVE) != 0)
            .Select(p => TargetKey.From(p.TargetInfo)).ToHashSet();
        if (!activeKeys.SetEquals(activeFromAll))
            throw new InvalidOperationException("Display topology changed between active/all-path queries; retry.");
        var observations = new List<DisplayObservation>();
        var targets = new List<TargetCandidate>();
        foreach (var group in all.Where(p => p.TargetInfo.TargetAvailable != 0)
            .GroupBy(p => TargetKey.From(p.TargetInfo)))
        {
            var path = group.First();
            var name = N.TargetName(path.TargetInfo);
            string? devicePath = name is null ? null : N.Clean(name.Value.MonitorDevicePath);
            if (devicePath is null) continue;
            bool isActive = activeKeys.Contains(group.Key);
            var observation = new DisplayObservation(
                devicePath, null,
                name is not null && (name.Value.Flags & 4) != 0 ? name.Value.EdidManufactureId : null,
                name is not null && (name.Value.Flags & 4) != 0 ? name.Value.EdidProductCodeId : null,
                null, N.Adapter(path.TargetInfo.AdapterId), path.TargetInfo.Id,
                Connection(path.TargetInfo.OutputTechnology),
                name?.ConnectorInstance,
                isActive ? DisplayState.Active : DisplayState.DetectedInactive,
                true,
                name is null ? null : N.Clean(name.Value.MonitorFriendlyDeviceName));
            observations.Add(observation);
            targets.Add(new TargetCandidate(group.Key, observation, group.ToArray()));
        }
        if (activeKeys.Any(key => !targets.Any(t => t.Key == key)))
            throw new InvalidOperationException("An active display target could not be named; fail closed.");
        var anchors = new List<ActiveDisplayAnchor>();
        var details = new List<ActiveDisplayDetail>();
        foreach (var path in active)
        {
            string? gdi = N.SourceName(path.SourceInfo);
            string? devicePath = N.TargetName(path.TargetInfo) is { } targetName
                ? N.Clean(targetName.MonitorDevicePath) : null;
            if (gdi is null || devicePath is null)
                throw new InvalidOperationException("An active display lacks a GDI/device-path mapping.");
            anchors.Add(new ActiveDisplayAnchor(gdi, devicePath, path.TargetInfo.Id));
            uint sourceIndex = (path.Flags & N.PATH_SUPPORT_VIRTUAL_MODE) != 0
                ? path.SourceInfo.ModeIndex >> 16 : path.SourceInfo.ModeIndex;
            if (sourceIndex >= modes.Length)
                throw new InvalidOperationException("Active source mode index is outside the native snapshot.");
            var sourceMode = modes[sourceIndex];
            double hz = path.TargetInfo.RefreshRate.Denominator == 0 ? 0 :
                (double)path.TargetInfo.RefreshRate.Numerator / path.TargetInfo.RefreshRate.Denominator;
            details.Add(new ActiveDisplayDetail(gdi, devicePath, sourceMode.SourceWidth,
                sourceMode.SourceHeight, sourceMode.SourceX, sourceMode.SourceY, hz));
        }
        var capture = new TopologyCapture(DateTimeOffset.Now, active, modes, all, targets,
            new DisplaySnapshot(DateTimeOffset.Now, observations), anchors, details);
        capture.AssertRestorable();
        return capture;
    }

    private static string Connection(uint technology) => technology switch
    {
        0 => "VGA", 4 => "DVI", 5 => "HDMI", 10 => "DisplayPort external",
        11 => "DisplayPort embedded", 15 => "Miracast", 16 => "Indirect wired",
        17 => "Indirect virtual", 18 => "DisplayPort USB tunnel", _ => $"Other ({technology})"
    };
}

internal readonly record struct TargetKey(int AdapterHigh, uint AdapterLow, uint Id)
{
    internal static TargetKey From(N.TargetInfo target) =>
        new(target.AdapterId.HighPart, target.AdapterId.LowPart, target.Id);
}

internal sealed record TargetCandidate(TargetKey Key, DisplayObservation Observation, N.PathInfo[] Paths);

public sealed record ActiveDisplayAnchor(string GdiDeviceName, string MonitorDevicePath, uint TargetId);
public sealed record ActiveDisplayDetail(string GdiDeviceName, string MonitorDevicePath,
    uint Width, uint Height, int X, int Y, double RefreshHz)
{
    public bool IsPrimary => X == 0 && Y == 0;
}

public sealed class TopologyCapture
{
    internal TopologyCapture(DateTimeOffset capturedAt, N.PathInfo[] activePaths, N.ModeInfo[] activeModes,
        N.PathInfo[] allPaths, IReadOnlyList<TargetCandidate> targets, DisplaySnapshot domainSnapshot,
        IReadOnlyList<ActiveDisplayAnchor>? activeScreenAnchors = null,
        IReadOnlyList<ActiveDisplayDetail>? activeDisplayDetails = null)
    {
        CapturedAt = capturedAt;
        ActivePaths = activePaths;
        ActiveModes = activeModes;
        AllPaths = allPaths;
        Targets = targets;
        DomainSnapshot = domainSnapshot;
        ActiveScreenAnchors = activeScreenAnchors ?? [];
        ActiveDisplayDetails = activeDisplayDetails ?? [];
    }

    public DateTimeOffset CapturedAt { get; }
    public DisplaySnapshot DomainSnapshot { get; }
    public IReadOnlyList<ActiveDisplayAnchor> ActiveScreenAnchors { get; }
    public IReadOnlyList<ActiveDisplayDetail> ActiveDisplayDetails { get; }
    public int ActivePathCount => ActivePaths.Length;
    public IReadOnlyList<string> PathDiagnostics => AllPaths.Select(p =>
        $"source={N.Adapter(p.SourceInfo.AdapterId)}/{p.SourceInfo.Id}, sourceMode=0x{p.SourceInfo.ModeIndex:X8}, sourceStatus=0x{p.SourceInfo.StatusFlags:X8}, " +
        $"target={N.Adapter(p.TargetInfo.AdapterId)}/{p.TargetInfo.Id}, targetMode=0x{p.TargetInfo.ModeIndex:X8}, targetStatus=0x{p.TargetInfo.StatusFlags:X8}, " +
        $"technology={p.TargetInfo.OutputTechnology}, available={p.TargetInfo.TargetAvailable}, flags=0x{p.Flags:X8}").ToArray();
    internal N.PathInfo[] ActivePaths { get; }
    internal N.ModeInfo[] ActiveModes { get; }
    internal N.PathInfo[] AllPaths { get; }
    internal IReadOnlyList<TargetCandidate> Targets { get; }

    public void AssertRestorable()
    {
        if (ActivePaths.Length == 0) throw new InvalidOperationException("No active display path to restore.");
        foreach (var path in ActivePaths)
        {
            if ((path.Flags & N.PATH_ACTIVE) == 0 || path.TargetInfo.TargetAvailable == 0)
                throw new InvalidOperationException("An active path is unavailable; snapshot is unsafe.");
            bool virtualMode = (path.Flags & N.PATH_SUPPORT_VIRTUAL_MODE) != 0;
            uint sourceIndex = virtualMode ? path.SourceInfo.ModeIndex >> 16 : path.SourceInfo.ModeIndex;
            uint targetIndex = virtualMode ? path.TargetInfo.ModeIndex >> 16 : path.TargetInfo.ModeIndex;
            if (!ValidMode(sourceIndex, 1, path.SourceInfo.AdapterId, path.SourceInfo.Id) ||
                !ValidMode(targetIndex, 2, path.TargetInfo.AdapterId, path.TargetInfo.Id))
                throw new InvalidOperationException("Native snapshot has an invalid source or target mode index.");
        }
    }

    private bool ValidMode(uint index, uint type, N.Luid adapter, uint id)
    {
        if (index == uint.MaxValue || index == ushort.MaxValue || index >= ActiveModes.Length) return false;
        var mode = ActiveModes[index];
        return mode.InfoType == type && mode.Id == id &&
            mode.AdapterId.LowPart == adapter.LowPart && mode.AdapterId.HighPart == adapter.HighPart;
    }
}
