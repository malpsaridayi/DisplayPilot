using System.ComponentModel;
using DisplayPilot.Core;
using N = DisplayPilot.Windows.DisplayConfigNative;

namespace DisplayPilot.Windows;

public sealed class DisplayConfigProposal
{
    internal DisplayConfigProposal(string description, N.PathInfo[] paths, N.ModeInfo[] modes,
        uint topologyFlag, IReadOnlySet<TargetKey> expectedTargets, bool identityConfirmed = true)
    {
        Description = description;
        Paths = paths;
        Modes = modes;
        TopologyFlag = topologyFlag;
        ExpectedTargets = expectedTargets;
        IdentityConfirmed = identityConfirmed;
    }
    public string Description { get; }
    public int ExpectedActiveTargetCount => ExpectedTargets.Count;
    internal N.PathInfo[] Paths { get; }
    internal N.ModeInfo[] Modes { get; }
    internal uint TopologyFlag { get; }
    internal IReadOnlySet<TargetKey> ExpectedTargets { get; }
    internal bool IdentityConfirmed { get; }
}

public sealed class DisplayConfigProposalBuilder
{
    private readonly ProfilePlanner _planner = new();

    public DisplayConfigProposal ForConsole(TopologyCapture current, DisplayProfile console,
        IReadOnlyList<DisplayIdentity> identities)
    {
        if (console.Kind != DisplayProfileKind.Console || console.ActiveScreenIds.Count != 1 ||
            !string.Equals(console.PrimaryScreenId, console.ActiveScreenIds[0], StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Console profile must name exactly one primary target.");
        var plan = _planner.Plan(console, current.DomainSnapshot, identities);
        if (!plan.CanApply) throw new InvalidOperationException(string.Join(" ", plan.Reasons));
        var resolved = new DisplayIdentityResolver().Resolve(current.DomainSnapshot, identities);
        var match = resolved.Single(x => string.Equals(x.ScreenId, console.PrimaryScreenId, StringComparison.OrdinalIgnoreCase));
        var targetObservation = current.DomainSnapshot.Displays[match.ObservationIndex];
        var target = current.Targets.Single(x =>
            x.Observation == targetObservation && x.Observation.TargetAvailable);
        return SingleTargetFromDatabase(current, target, true);
    }

    // Allows SDC_VALIDATE of an unconfirmed candidate; the returned proposal cannot be applied.
    public DisplayConfigProposal CandidateValidationOnly(TopologyCapture current, string exactDevicePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exactDevicePath);
        var target = current.Targets.Single(x =>
            string.Equals(x.Observation.MonitorDevicePath, exactDevicePath, StringComparison.OrdinalIgnoreCase) &&
            x.Observation.TargetAvailable);
        return SingleTargetFromDatabase(current, target, false);
    }

    private static DisplayConfigProposal SingleTargetFromDatabase(TopologyCapture current,
        TargetCandidate target, bool identityConfirmed)
    {
        if (target.Paths.Length == 0) throw new InvalidOperationException("Console target has no Windows path.");
        // QDC_ALL_PATHS can return multiple source/target combinations. Prefer an active source on the same adapter.
        var activeSources = current.ActivePaths
            .Select(x => (x.SourceInfo.AdapterId.HighPart, x.SourceInfo.AdapterId.LowPart, x.SourceInfo.Id))
            .ToHashSet();
        N.PathInfo? candidate = target.Paths
            .Where(x => activeSources.Contains((x.SourceInfo.AdapterId.HighPart, x.SourceInfo.AdapterId.LowPart, x.SourceInfo.Id)))
            .Cast<N.PathInfo?>().FirstOrDefault();
        if (candidate is null)
            throw new InvalidOperationException("No console path can use a current source.");
        var selected = candidate.Value;
        selected.SourceInfo.ModeIndex = uint.MaxValue;
        selected.SourceInfo.StatusFlags = 0;
        selected.TargetInfo.ModeIndex = uint.MaxValue;
        selected.TargetInfo.StatusFlags = 0;
        selected.Flags = N.PATH_ACTIVE;
        return new DisplayConfigProposal("Console topology from Windows persistence database",
            [selected], [], N.SDC_TOPOLOGY_SUPPLIED, new HashSet<TargetKey> { target.Key }, identityConfirmed);
    }

    public DisplayConfigProposal RestoreSavedProfile(TopologyCapture current, SavedNativeTopology saved,
        DisplayProfile desired, IReadOnlyList<DisplayIdentity> identities)
    {
        var (matched, expected) = MatchSavedToCurrent(current, saved, desired, identities);
        return new DisplayConfigProposal($"Restore {desired.Name} native snapshot",
            matched.Paths.ToArray(), matched.Modes.ToArray(),
            N.SDC_USE_SUPPLIED_DISPLAY_CONFIG, expected);
    }

    public DisplayConfigProposal ForMonitorSelection(TopologyCapture current, SavedNativeTopology savedDesktop,
        DisplayProfile selection, IReadOnlyList<DisplayIdentity> identities)
    {
        // Kaç monitör olduğu ve nasıl bağlandıkları donanıma göre değişir; kural yalnızca kayıtlı role bakar.
        var monitorIds = MonitorSelectionRules.ResolveMonitorIds(selection, identities);
        var fullDesktop = new DisplayProfile("Desktop", DisplayProfileKind.Desktop, monitorIds, null);
        var (matched, _) = MatchSavedToCurrent(current, savedDesktop, fullDesktop, identities);
        var plan = _planner.Plan(selection, current.DomainSnapshot, identities);
        if (!plan.CanApply) throw new InvalidOperationException(string.Join(" ", plan.Reasons));
        var resolutions = new DisplayIdentityResolver().Resolve(current.DomainSnapshot, identities);
        var expected = resolutions.Where(r => r.ScreenId is not null &&
            selection.ActiveScreenIds.Contains(r.ScreenId, StringComparer.OrdinalIgnoreCase))
            .Select(r => current.Targets[r.ObservationIndex].Key).ToHashSet();
        var paths = matched.Paths.Where(p => expected.Contains(TargetKey.From(p.TargetInfo))).ToArray();
        if (paths.Length != selection.ActiveScreenIds.Count ||
            paths.Select(p => p.SourceInfo.Id).Distinct().Count() != paths.Length)
            throw new InvalidOperationException("Selected monitor source paths are ambiguous.");
        var modes = matched.Modes.ToArray();
        var sorted = paths.Select(p => (Path: p, Index: SourceModeIndex(p)))
            .OrderBy(x => modes[x.Index].SourceX).ToArray();
        if (sorted.Select(x => x.Index).Distinct().Count() != sorted.Length ||
            sorted.Any(x => modes[x.Index].InfoType != 1 || modes[x.Index].SourceWidth == 0))
            throw new InvalidOperationException("Selected monitor source modes are invalid.");
        int primaryIndex = Array.FindIndex(sorted, x => modes[x.Index].SourceX == 0 && modes[x.Index].SourceY == 0);
        if (primaryIndex < 0) primaryIndex = 0;
        long left = 0;
        var packed = new long[sorted.Length];
        for (int i = 0; i < sorted.Length; i++)
        {
            packed[i] = left;
            left += modes[sorted[i].Index].SourceWidth;
        }
        long origin = packed[primaryIndex];
        for (int i = 0; i < sorted.Length; i++)
        {
            modes[sorted[i].Index].SourceX = checked((int)(packed[i] - origin));
            modes[sorted[i].Index].SourceY = 0;
        }
        return new DisplayConfigProposal("Selected monitors", paths, modes,
            N.SDC_USE_SUPPLIED_DISPLAY_CONFIG, expected);
    }

    private static int SourceModeIndex(N.PathInfo path) => checked((int)(
        (path.Flags & N.PATH_SUPPORT_VIRTUAL_MODE) != 0
            ? path.SourceInfo.ModeIndex >> 16 : path.SourceInfo.ModeIndex));

    private (SavedNativeTopology Matched, HashSet<TargetKey> Expected) MatchSavedToCurrent(
        TopologyCapture current, SavedNativeTopology saved, DisplayProfile desired,
        IReadOnlyList<DisplayIdentity> identities)
    {
        saved.AssertRestorable();
        var plan = _planner.Plan(desired, current.DomainSnapshot, identities);
        if (!plan.CanApply) throw new InvalidOperationException(string.Join(" ", plan.Reasons));
        var resolutions = new DisplayIdentityResolver().Resolve(current.DomainSnapshot, identities);
        var expected = resolutions.Where(r => r.ScreenId is not null &&
            desired.ActiveScreenIds.Contains(r.ScreenId, StringComparer.OrdinalIgnoreCase))
            .Select(r => current.Targets[r.ObservationIndex].Key).ToHashSet();
        if (expected.Count != desired.ActiveScreenIds.Count || saved.Paths.Length != expected.Count ||
            saved.Paths.Select(p => p.TargetInfo.Id).Distinct().Count() != saved.Paths.Length ||
            !saved.Paths.Select(p => p.TargetInfo.Id).ToHashSet().SetEquals(expected.Select(x => x.Id)))
            throw new InvalidOperationException("Saved native snapshot does not match desired confirmed targets.");
        if (expected.SetEquals(saved.TargetKeys)) return (saved, expected);
        var adapters = expected.Select(x => (x.AdapterHigh, x.AdapterLow)).Distinct().ToArray();
        if (adapters.Length != 1 || saved.Paths.Any(p => !current.AllPaths.Any(candidate =>
            candidate.TargetInfo.Id == p.TargetInfo.Id && candidate.SourceInfo.Id == p.SourceInfo.Id &&
            candidate.TargetInfo.AdapterId.HighPart == adapters[0].AdapterHigh &&
            candidate.TargetInfo.AdapterId.LowPart == adapters[0].AdapterLow)))
            throw new InvalidOperationException("Saved monitor paths cannot be mapped to the current adapter.");
        var currentAdapter = new N.Luid { HighPart = adapters[0].AdapterHigh, LowPart = adapters[0].AdapterLow };
        var rebased = saved.RebaseAdapter(currentAdapter);
        if (!expected.SetEquals(rebased.TargetKeys))
            throw new InvalidOperationException("Rebased monitor targets do not match confirmed identities.");
        return (rebased, expected);
    }
}

public sealed class NativeDisplayConfigAdapter
{
    private const uint Awareness = N.SDC_VIRTUAL_MODE_AWARE | N.SDC_VIRTUAL_REFRESH_RATE_AWARE;

    public void Validate(DisplayConfigProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (proposal.ExpectedActiveTargetCount == 0)
            throw new InvalidOperationException("Cannot validate a proposal with no active target.");
        N.Check(N.SetDisplayConfig((uint)proposal.Paths.Length, proposal.Paths, (uint)proposal.Modes.Length,
            proposal.Modes.Length == 0 ? null : proposal.Modes,
            proposal.TopologyFlag | N.SDC_VALIDATE | (proposal.Modes.Length == 0 ? 0u : Awareness)));
    }

    // Only the armed transaction coordinator may call this. No caller is exposed in Phase 2 preview.
    internal void Apply(DisplayConfigProposal proposal)
    {
        if (!proposal.IdentityConfirmed)
            throw new InvalidOperationException("Unconfirmed display identity cannot be applied.");
        if (proposal.ExpectedActiveTargetCount == 0)
            throw new InvalidOperationException("Cannot apply a proposal with no active target.");
        N.Check(N.SetDisplayConfig((uint)proposal.Paths.Length, proposal.Paths, (uint)proposal.Modes.Length,
            proposal.Modes.Length == 0 ? null : proposal.Modes,
            proposal.TopologyFlag | N.SDC_APPLY | (proposal.Modes.Length == 0 ? 0u : Awareness)));
    }

    internal void ApplyAndSave(DisplayConfigProposal proposal)
    {
        if (!proposal.IdentityConfirmed || proposal.ExpectedActiveTargetCount == 0 ||
            proposal.TopologyFlag != N.SDC_USE_SUPPLIED_DISPLAY_CONFIG || proposal.Modes.Length == 0)
            throw new InvalidOperationException("Only a confirmed active topology with complete modes can be saved.");
        N.Check(N.SetDisplayConfig((uint)proposal.Paths.Length, proposal.Paths, (uint)proposal.Modes.Length,
            proposal.Modes, N.SDC_USE_SUPPLIED_DISPLAY_CONFIG | N.SDC_APPLY |
            N.SDC_SAVE_TO_DATABASE | Awareness));
    }

    internal void PersistVerifiedCurrent(DisplayConfigProposal expected)
    {
        if (!expected.IdentityConfirmed || !Matches(expected))
            throw new InvalidOperationException("Display topology changed before saving the confirmed mode.");
        var current = new DisplayConfigReader().Capture();
        var actualTargets = current.ActivePaths.Select(x => TargetKey.From(x.TargetInfo)).ToHashSet();
        if (current.ActivePathCount != expected.ExpectedActiveTargetCount ||
            !expected.ExpectedTargets.SetEquals(actualTargets))
            throw new InvalidOperationException("The confirmed targets are no longer active.");
        var saved = new DisplayConfigProposal("Persist confirmed display topology",
            current.ActivePaths.ToArray(), current.ActiveModes.ToArray(),
            N.SDC_USE_SUPPLIED_DISPLAY_CONFIG, actualTargets);
        Validate(saved);
        ApplyAndSave(saved);
        if (!Matches(expected) || !DatabaseMatches(saved))
            throw new InvalidOperationException("The saved Windows display topology did not match the confirmed mode.");
    }

    internal bool DatabaseMatches(DisplayConfigProposal proposal)
    {
        var (paths, _, _) = N.QueryDatabaseCurrent();
        return paths.Length == proposal.ExpectedActiveTargetCount &&
            paths.All(p => (p.Flags & N.PATH_ACTIVE) != 0) &&
            proposal.ExpectedTargets.SetEquals(paths.Select(p => TargetKey.From(p.TargetInfo)));
    }

    public void ValidateCurrent(TopologyCapture current)
    {
        current.AssertRestorable();
        var proposal = new DisplayConfigProposal("Current active topology validation",
            current.ActivePaths.ToArray(), current.ActiveModes.ToArray(),
            N.SDC_USE_SUPPLIED_DISPLAY_CONFIG,
            current.ActivePaths.Select(x => TargetKey.From(x.TargetInfo)).ToHashSet());
        Validate(proposal);
    }

    public bool Matches(DisplayConfigProposal proposal)
    {
        var (paths, modes) = N.Query(N.QDC_ONLY_ACTIVE_PATHS | N.QDC_VIRTUAL_MODE_AWARE | N.QDC_VIRTUAL_REFRESH_RATE_AWARE);
        bool targetsMatch = paths.Length == proposal.ExpectedActiveTargetCount &&
            paths.All(p => p.TargetInfo.TargetAvailable != 0) &&
            proposal.ExpectedTargets.SetEquals(paths.Select(p => TargetKey.From(p.TargetInfo)));
        return targetsMatch && (proposal.TopologyFlag != N.SDC_USE_SUPPLIED_DISPLAY_CONFIG ||
            NativeTopologyComparer.MatchesSaved(paths, modes, proposal.Paths, proposal.Modes));
    }

    internal bool MatchesSaved(SavedNativeTopology snapshot)
    {
        var (paths, modes) = N.Query(N.QDC_ONLY_ACTIVE_PATHS | N.QDC_VIRTUAL_MODE_AWARE | N.QDC_VIRTUAL_REFRESH_RATE_AWARE);
        return NativeTopologyComparer.MatchesSaved(paths, modes, snapshot.Paths, snapshot.Modes);
    }
}

public static class NativeRecoveryExecutor
{
    public static void Restore(SavedNativeTopology snapshot)
    {
        snapshot.AssertRestorable();
        const uint awareness = N.SDC_VIRTUAL_MODE_AWARE | N.SDC_VIRTUAL_REFRESH_RATE_AWARE;
        Exception? last = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                N.Check(N.SetDisplayConfig((uint)snapshot.Paths.Length, snapshot.Paths,
                    (uint)snapshot.Modes.Length, snapshot.Modes,
                    N.SDC_USE_SUPPLIED_DISPLAY_CONFIG | N.SDC_APPLY | awareness));
                var (paths, modes) = N.Query(N.QDC_ONLY_ACTIVE_PATHS | N.QDC_VIRTUAL_MODE_AWARE | N.QDC_VIRTUAL_REFRESH_RATE_AWARE);
                if (NativeTopologyComparer.MatchesSaved(paths, modes, snapshot.Paths, snapshot.Modes))
                    return;
                last = new InvalidOperationException("Rollback verification found different active targets.");
            }
            catch (Exception ex) { last = ex; }
            if (attempt < 2) Thread.Sleep(1000);
        }
        throw new InvalidOperationException("Native rollback failed after three attempts.", last);
    }
}
