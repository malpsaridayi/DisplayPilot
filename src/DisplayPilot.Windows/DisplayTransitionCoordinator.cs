using DisplayPilot.Core;

namespace DisplayPilot.Windows;

public enum DisplayTransitionOutcome { PreviewValid, AppliedConfirmed, RolledBack, Rejected, RecoveryFailed }
public sealed record DisplayTransitionExecutionResult(DisplayTransitionOutcome Outcome, string Message,
    string? RecoverySnapshotPath = null);

public sealed class DisplayTransitionCoordinator
{
    private readonly DisplayConfigReader _reader = new();
    private readonly DisplayConfigProposalBuilder _builder = new();
    private readonly NativeDisplayConfigAdapter _adapter = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DisplayTransitionExecutionResult Preview(DisplayProfile profile,
        IReadOnlyList<DisplayIdentity> identities, SavedNativeTopology? savedDesktop = null)
    {
        if (!_gate.Wait(0)) return new(DisplayTransitionOutcome.Rejected, "Another transition is in progress.");
        try
        {
            LocalSessionGuard.Check();
            var current = _reader.Capture();
            _adapter.ValidateCurrent(current);
            var proposal = Prepare(current, profile, identities, savedDesktop);
            _adapter.Validate(proposal);
            return new(DisplayTransitionOutcome.PreviewValid,
                $"Windows accepted SDC_VALIDATE for {proposal.Description}. No display change was applied.");
        }
        catch (Exception ex) { return new(DisplayTransitionOutcome.Rejected, ex.Message); }
        finally { _gate.Release(); }
    }

    // Deliberately internal: applying still requires confirmed identities, preflight and an armed watchdog.
    internal async Task<DisplayTransitionExecutionResult> ApplyVerifiedAsync(
        DisplayProfile profile, IReadOnlyList<DisplayIdentity> identities,
        SavedNativeTopology? savedDesktop, string recoveryExecutable,
        Action<string>? onSnapshotReady = null, bool persistToDatabase = true,
        CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
            return new(DisplayTransitionOutcome.Rejected, "Another transition is in progress.");
        NativeSteps? steps = null;
        try
        {
            LocalSessionGuard.Check();
            var current = _reader.Capture();
            _adapter.ValidateCurrent(current);
            var proposal = Prepare(current, profile, identities, savedDesktop);
            steps = new NativeSteps(_adapter, proposal, SavedNativeTopology.FromCapture(current),
                recoveryExecutable, onSnapshotReady, persistToDatabase: persistToDatabase);
            var result = await new SafeTransitionRunner().RunVerifiedAsync(steps, cancellationToken);
            var outcome = result.Outcome switch
            {
                SafeTransitionOutcome.Confirmed => DisplayTransitionOutcome.AppliedConfirmed,
                SafeTransitionOutcome.RolledBack => DisplayTransitionOutcome.RolledBack,
                SafeTransitionOutcome.RecoveryFailed => DisplayTransitionOutcome.RecoveryFailed,
                _ => DisplayTransitionOutcome.Rejected
            };
            return new(outcome, result.Message, steps.SnapshotPath);
        }
        catch (Exception ex)
        {
            return new(DisplayTransitionOutcome.Rejected, ex.Message);
        }
        finally
        {
            steps?.Dispose();
            _gate.Release();
        }
    }

    internal async Task<DisplayTransitionExecutionResult> RestorePreviousAsync(
        SavedNativeTopology previous, IReadOnlyList<DisplayIdentity> identities,
        string recoveryExecutable, bool persistToDatabase = true,
        CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
            return new(DisplayTransitionOutcome.Rejected, "Another transition is in progress.");
        NativeSteps? steps = null;
        try
        {
            LocalSessionGuard.Check();
            var current = _reader.Capture();
            _adapter.ValidateCurrent(current);
            var profile = ProfileForSnapshot(current, previous, identities);
            var proposal = _builder.RestoreSavedProfile(current, previous, profile, identities);
            _adapter.Validate(proposal);
            if (_adapter.Matches(proposal))
                return new(DisplayTransitionOutcome.Rejected, "The previous display layout is already active.");
            steps = new NativeSteps(_adapter, proposal, SavedNativeTopology.FromCapture(current),
                recoveryExecutable, null, persistToDatabase: persistToDatabase);
            var result = await new SafeTransitionRunner().RunVerifiedAsync(steps, cancellationToken);
            var outcome = result.Outcome switch
            {
                SafeTransitionOutcome.Confirmed => DisplayTransitionOutcome.AppliedConfirmed,
                SafeTransitionOutcome.RolledBack => DisplayTransitionOutcome.RolledBack,
                SafeTransitionOutcome.RecoveryFailed => DisplayTransitionOutcome.RecoveryFailed,
                _ => DisplayTransitionOutcome.Rejected
            };
            return new(outcome, result.Message, steps.SnapshotPath);
        }
        catch (Exception ex) { return new(DisplayTransitionOutcome.Rejected, ex.Message); }
        finally
        {
            steps?.Dispose();
            _gate.Release();
        }
    }

    internal static DisplayProfile ProfileForSnapshot(TopologyCapture current,
        SavedNativeTopology previous, IReadOnlyList<DisplayIdentity> identities)
    {
        previous.AssertRestorable();
        var resolutions = new DisplayIdentityResolver().Resolve(current.DomainSnapshot, identities);
        var ids = new List<string>();
        foreach (var key in previous.TargetKeys)
        {
            var matchingTargets = current.Targets.Where(x => x.Key.Id == key.Id).ToArray();
            if (matchingTargets.Length != 1)
                throw new InvalidOperationException("Previous display target is missing or ambiguous.");
            var observation = matchingTargets[0].Observation;
            var matches = resolutions.Where(x => x.Status == IdentityResolutionStatus.Resolved &&
                Equals(current.DomainSnapshot.Displays[x.ObservationIndex], observation)).ToArray();
            if (matches.Length != 1 || matches[0].ScreenId is null)
                throw new InvalidOperationException("Previous display identity is not confirmed.");
            ids.Add(matches[0].ScreenId!);
        }
        if (ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != previous.ActivePathCount)
            throw new InvalidOperationException("Previous display layout has duplicate targets.");
        return new DisplayProfile("Previous working layout", DisplayProfileKind.Custom, ids, null);
    }

    /// <summary>
    /// Şu anda çalışan ekran düzenini (kaç monitör açık olursa olsun) Windows açılış düzeni olarak kaydeder.
    /// Ekran yollarını değiştirmez; yalnızca mevcut düzeni kalıcı hale getirir. Tüm etkin ekranların
    /// kimliği doğrulanmış olmalıdır.
    /// </summary>
    internal async Task<DisplayTransitionExecutionResult> SaveCurrentBootLayoutAsync(
        IReadOnlyList<DisplayIdentity> identities, string recoveryExecutable,
        CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
            return new(DisplayTransitionOutcome.Rejected, "Another transition is in progress.");
        NativeSteps? steps = null;
        try
        {
            LocalSessionGuard.Check();
            var current = _reader.Capture();
            _adapter.ValidateCurrent(current);
            var resolved = new DisplayIdentityResolver().Resolve(current.DomainSnapshot, identities);
            var active = resolved.Where(x =>
                current.DomainSnapshot.Displays[x.ObservationIndex].State == DisplayState.Active).ToArray();
            if (active.Length == 0 || active.Any(x => x.Status != IdentityResolutionStatus.Resolved))
                throw new InvalidOperationException("The current layout can be saved for startup only when every active display identity is confirmed.");
            var proposal = new DisplayConfigProposal("Save current layout as Windows boot layout",
                current.ActivePaths.ToArray(), current.ActiveModes.ToArray(),
                DisplayConfigNative.SDC_USE_SUPPLIED_DISPLAY_CONFIG,
                current.ActivePaths.Select(x => TargetKey.From(x.TargetInfo)).ToHashSet());
            steps = new NativeSteps(_adapter, proposal, SavedNativeTopology.FromCapture(current),
                recoveryExecutable, null, persistenceOnly: true);
            var result = await new SafeTransitionRunner().RunVerifiedAsync(steps, cancellationToken);
            var outcome = result.Outcome switch
            {
                SafeTransitionOutcome.Confirmed => DisplayTransitionOutcome.AppliedConfirmed,
                SafeTransitionOutcome.RolledBack => DisplayTransitionOutcome.RolledBack,
                SafeTransitionOutcome.RecoveryFailed => DisplayTransitionOutcome.RecoveryFailed,
                _ => DisplayTransitionOutcome.Rejected
            };
            return new(outcome, result.Message, steps.SnapshotPath);
        }
        catch (Exception ex) { return new(DisplayTransitionOutcome.Rejected, ex.Message); }
        finally
        {
            steps?.Dispose();
            _gate.Release();
        }
    }

    private DisplayConfigProposal Prepare(TopologyCapture current, DisplayProfile profile,
        IReadOnlyList<DisplayIdentity> identities, SavedNativeTopology? savedDesktop)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(identities);
        return profile.Kind switch
        {
            DisplayProfileKind.Console when savedDesktop is not null =>
                _builder.RestoreSavedProfile(current, savedDesktop, profile, identities),
            DisplayProfileKind.Console => _builder.ForConsole(current, profile, identities),
            DisplayProfileKind.Desktop when savedDesktop is not null =>
                _builder.RestoreSavedProfile(current, savedDesktop, profile, identities),
            DisplayProfileKind.Custom when savedDesktop is not null =>
                _builder.RestoreSavedProfile(current, savedDesktop, profile, identities),
            DisplayProfileKind.MonitorSelection when savedDesktop is not null =>
                _builder.ForMonitorSelection(current, savedDesktop, profile, identities),
            DisplayProfileKind.Desktop => throw new InvalidOperationException("A saved working Desktop native snapshot is required."),
            DisplayProfileKind.Custom => throw new InvalidOperationException("A saved working Custom native snapshot is required."),
            DisplayProfileKind.MonitorSelection => throw new InvalidOperationException("A saved three-monitor Desktop snapshot is required."),
            _ => throw new NotSupportedException("This profile kind is not supported.")
        };
    }

    private sealed class NativeSteps : ISafeTransitionSteps, IDisposable
    {
        private readonly NativeDisplayConfigAdapter _adapter;
        private readonly DisplayConfigProposal _proposal;
        private readonly SavedNativeTopology _before;
        private readonly string _recoveryExecutable;
        private readonly Action<string>? _onSnapshotReady;
        private readonly bool _persistenceOnly;
        private readonly bool _persistToDatabase;
        private RecoveryGuard? _guard;

        internal NativeSteps(NativeDisplayConfigAdapter adapter, DisplayConfigProposal proposal,
            SavedNativeTopology before, string recoveryExecutable,
            Action<string>? onSnapshotReady, bool persistenceOnly = false,
            bool persistToDatabase = true)
        {
            _adapter = adapter;
            _proposal = proposal;
            _before = before;
            _recoveryExecutable = recoveryExecutable;
            _onSnapshotReady = onSnapshotReady;
            _persistenceOnly = persistenceOnly;
            _persistToDatabase = persistToDatabase;
        }
        internal string? SnapshotPath => _guard?.SnapshotPath;
        public Task ValidateAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _adapter.Validate(_proposal);
            return Task.CompletedTask;
        }
        public async Task ArmIndependentRecoveryAsync(CancellationToken cancellationToken)
        {
            _guard = await RecoveryGuard.StartAsync(_recoveryExecutable, _before, cancellationToken);
            if (!_adapter.MatchesSaved(_before))
                throw new InvalidOperationException("Active topology changed during recovery preparation.");
            _onSnapshotReady?.Invoke(_guard.SnapshotPath);
            _guard.Arm();
        }
        public Task ApplyAsync()
        {
            if (!_persistenceOnly) _adapter.Apply(_proposal);
            _guard!.MarkApplied();
            return Task.CompletedTask;
        }
        public Task<bool> VerifyAsync() => Task.FromResult(_guard?.IsAlive == true &&
            _adapter.Matches(_proposal));
        public Task<bool> RequestUserConfirmationAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("This transition has no visual confirmation step.");
        public Task CommitConfirmationAsync()
        {
            // Politika izin veriyorsa yalnız doğrulanmış geçiş açılış kaydına yazılır.
            // Kaydetme başarısızsa bağımsız kurtarma hâlâ devrededir.
            if (_persistToDatabase) _adapter.PersistVerifiedCurrent(_proposal);
            _guard!.Confirm();
            return Task.CompletedTask;
        }
        public Task<bool> RollbackAsync() => _guard!.RollbackAsync(_before);
        public void Dispose() => _guard?.Dispose();
    }
}
