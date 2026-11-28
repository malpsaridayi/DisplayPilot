using DisplayPilot.Core;

namespace DisplayPilot.Windows.Tests;

[TestClass]
public sealed class WindowsReadOnlyTests
{
    [TestMethod]
    public void CaptureIncludesRestorableNativeModes()
    {
        var capture = new DisplayConfigReader().Capture();
        Assert.IsGreaterThan(0, capture.ActivePathCount);
        Assert.IsGreaterThanOrEqualTo(capture.ActivePathCount, capture.DomainSnapshot.Displays.Count);
        capture.AssertRestorable();
        Assert.HasCount(capture.ActivePathCount, capture.ActiveScreenAnchors);
        Assert.HasCount(capture.ActivePathCount, capture.ActiveDisplayDetails);
        Assert.IsTrue(capture.ActiveDisplayDetails.All(x => x.Width > 0 && x.Height > 0));
        Assert.IsTrue(capture.ActiveScreenAnchors.All(x =>
            !string.IsNullOrWhiteSpace(x.GdiDeviceName) && !string.IsNullOrWhiteSpace(x.MonitorDevicePath)));
    }

    [TestMethod]
    public void SnapshotRoundTripPreservesActivePathsAndRejectsCorruption()
    {
        var capture = new DisplayConfigReader().Capture();
        var saved = SavedNativeTopology.FromCapture(capture);
        string path = Path.Combine(Path.GetTempPath(), "displaypilot-native-" + Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            NativeTopologySnapshotCodec.Write(path, saved);
            var loaded = NativeTopologySnapshotCodec.Read(path);
            Assert.AreEqual(capture.ActivePathCount, loaded.ActivePathCount);
            var bytes = File.ReadAllBytes(path);
            bytes[bytes.Length / 2] ^= 0xFF;
            File.WriteAllBytes(path, bytes);
            Assert.ThrowsExactly<InvalidDataException>(() => NativeTopologySnapshotCodec.Read(path));
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void UnconfirmedTargetCannotProduceConsoleProposal()
    {
        var capture = new DisplayConfigReader().Capture();
        var target = capture.DomainSnapshot.Displays.FirstOrDefault(x => x.State == DisplayState.DetectedInactive);
        if (target is null) { Assert.Inconclusive("No detected inactive display target on this machine."); return; }
        var identity = new DisplayIdentity("screen-tv", target.MonitorDevicePath, null,
            target.EdidManufacturerId, target.EdidProductCodeId, null,
            target.AdapterId, target.TargetId, target.Connection, target.ConnectorInstance, false);
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            new DisplayConfigProposalBuilder().ForConsole(capture, DisplayProfile.Console("screen-tv"), [identity]));
    }

    [TestMethod]
    public void ValidateCurrentDoesNotApply()
    {
        var capture = new DisplayConfigReader().Capture();
        new NativeDisplayConfigAdapter().ValidateCurrent(capture); // SDC_VALIDATE only
        var after = new DisplayConfigReader().Capture();
        Assert.AreEqual(capture.ActivePathCount, after.ActivePathCount);
    }

    [TestMethod]
    public void UnconfirmedHdmiCandidateValidatesButCannotApply()
    {
        var capture = new DisplayConfigReader().Capture();
        var candidate = capture.DomainSnapshot.Displays.SingleOrDefault(x =>
            x.State == DisplayState.DetectedInactive && x.Connection == "HDMI");
        if (candidate is null || candidate.MonitorDevicePath is null)
        {
            Assert.Inconclusive("Exactly one inactive HDMI candidate is required for this machine-specific test.");
            return;
        }
        var proposal = new DisplayConfigProposalBuilder().CandidateValidationOnly(capture, candidate.MonitorDevicePath);
        Assert.IsFalse(proposal.IdentityConfirmed);
        new NativeDisplayConfigAdapter().Validate(proposal); // SDC_VALIDATE only
        Assert.ThrowsExactly<InvalidOperationException>(() => new NativeDisplayConfigAdapter().Apply(proposal));
    }

    [TestMethod]
    public void SimulatedConfirmedIdentitiesCanValidateConsoleTopology()
    {
        var capture = new DisplayConfigReader().Capture();
        var displays = capture.DomainSnapshot.Displays;
        var hdmi = displays.SingleOrDefault(x => x.State == DisplayState.DetectedInactive && x.Connection == "HDMI");
        if (hdmi is null)
        {
            Assert.Inconclusive("No unique inactive HDMI target on this machine.");
            return;
        }
        // Test-only identities. These are never saved as user-confirmed mappings or applied.
        var identities = displays.Select((d, i) => new DisplayIdentity(
            d == hdmi ? "test-tv" : $"test-monitor-{i}", d.MonitorDevicePath, null,
            d.EdidManufacturerId, d.EdidProductCodeId, null, d.AdapterId, d.TargetId,
            d.Connection, d.ConnectorInstance, true)).ToArray();
        var proposal = new DisplayConfigProposalBuilder().ForConsole(capture,
            DisplayProfile.Console("test-tv"), identities);
        Assert.IsTrue(proposal.IdentityConfirmed);
        new NativeDisplayConfigAdapter().Validate(proposal); // SDC_VALIDATE only
    }

    [TestMethod]
    public void ConsoleCanValidateFromEachSingleMonitorWithoutApplying()
    {
        var capture = new DisplayConfigReader().Capture();
        var hdmi = capture.DomainSnapshot.Displays.SingleOrDefault(x =>
            x.State == DisplayState.DetectedInactive && x.Connection == "HDMI");
        var monitors = capture.ActivePaths.Where(x => capture.Targets.Any(t =>
            t.Key == TargetKey.From(x.TargetInfo) &&
            t.Observation.Connection == "DisplayPort external")).ToArray();
        if (hdmi is null || monitors.Length != 3)
        { Assert.Inconclusive("Three active monitors and one detected TV are required."); return; }
        var identities = capture.DomainSnapshot.Displays.Select((d, i) => new DisplayIdentity(
            d == hdmi ? "test-tv" : $"test-monitor-{i}", d.MonitorDevicePath, null,
            d.EdidManufacturerId, d.EdidProductCodeId, null, d.AdapterId, d.TargetId,
            d.Connection, d.ConnectorInstance, true)).ToArray();
        foreach (var monitor in monitors)
        {
            var observations = capture.DomainSnapshot.Displays.Select(d => d with
            {
                State = d.TargetId == monitor.TargetInfo.Id ? DisplayState.Active : DisplayState.DetectedInactive
            }).ToArray();
            var targets = capture.Targets.Select((t, i) =>
                new TargetCandidate(t.Key, observations[i], t.Paths)).ToArray();
            var subset = new TopologyCapture(capture.CapturedAt, [monitor], capture.ActiveModes,
                capture.AllPaths, targets, new DisplaySnapshot(capture.CapturedAt, observations));
            subset.AssertRestorable();
            var proposal = new DisplayConfigProposalBuilder().ForConsole(subset,
                DisplayProfile.Console("test-tv"), identities);
            new NativeDisplayConfigAdapter().Validate(proposal); // SDC_VALIDATE only
        }
        Assert.IsTrue(new NativeDisplayConfigAdapter().MatchesSaved(SavedNativeTopology.FromCapture(capture)));
    }

    [TestMethod]
    public void PreviousSingleMonitorSnapshotMapsToConfirmedIdentity()
    {
        var capture = new DisplayConfigReader().Capture();
        var previous = new SavedNativeTopology([capture.ActivePaths[0]], capture.ActiveModes);
        var profile = DisplayTransitionCoordinator.ProfileForSnapshot(capture, previous,
            ConfirmedTestIdentities(capture));
        Assert.HasCount(1, profile.ActiveScreenIds);
        var proposal = new DisplayConfigProposalBuilder().RestoreSavedProfile(capture,
            previous, profile, ConfirmedTestIdentities(capture));
        // This synthetic snapshot keeps all modes while only one path is selected.
        // It checks identity mapping; Windows may reject it as a native topology.
        Assert.AreEqual(1, proposal.ExpectedActiveTargetCount);
        Assert.IsTrue(new NativeDisplayConfigAdapter().MatchesSaved(SavedNativeTopology.FromCapture(capture)));
    }

    [TestMethod]
    public async Task RecoveryHotkeyRejectsAlreadyActiveLayoutWithoutWriting()
    {
        var reader = new DisplayConfigReader();
        var before = reader.Capture();
        var databaseBefore = reader.ReadSavedDisplayPaths().ToArray();
        var result = await new DisplayTransitionCoordinator().RestorePreviousAsync(
            SavedNativeTopology.FromCapture(before), ConfirmedTestIdentities(before), "not-used.exe");
        Assert.AreEqual(DisplayTransitionOutcome.Rejected, result.Outcome);
        Assert.IsTrue(new NativeDisplayConfigAdapter().MatchesSaved(SavedNativeTopology.FromCapture(before)));
        CollectionAssert.AreEqual(databaseBefore, reader.ReadSavedDisplayPaths().ToArray());
    }

    [TestMethod]
    public void PreviousSessionAdapterCanBeRebasedWithoutApplying()
    {
        var capture = new DisplayConfigReader().Capture();
        var monitors = capture.DomainSnapshot.Displays.Where(x => x.State == DisplayState.Active &&
            x.Connection == "DisplayPort external").ToArray();
        if (capture.ActivePathCount != 3 || monitors.Length != 3)
        { Assert.Inconclusive("Three-monitor Desktop topology is required."); return; }
        var identities = ConfirmedTestIdentities(capture);
        var desktop = new DisplayProfile("Desktop", DisplayProfileKind.Desktop,
            monitors.Select(x => $"test-monitor-{x.TargetId}").ToArray(), null);
        var original = SavedNativeTopology.FromCapture(capture);
        var paths = original.Paths.ToArray();
        var modes = original.Modes.ToArray();
        for (int i = 0; i < paths.Length; i++)
        {
            paths[i].SourceInfo.AdapterId.LowPart ^= 0x12345;
            paths[i].TargetInfo.AdapterId.LowPart ^= 0x12345;
        }
        for (int i = 0; i < modes.Length; i++) modes[i].AdapterId.LowPart ^= 0x12345;
        var stale = new SavedNativeTopology(paths, modes);
        var proposal = new DisplayConfigProposalBuilder().RestoreSavedProfile(capture, stale, desktop, identities);
        new NativeDisplayConfigAdapter().Validate(proposal); // SDC_VALIDATE only
        Assert.IsTrue(new NativeDisplayConfigAdapter().MatchesSaved(original));
    }

    [TestMethod]
    public void MonitorSubsetsValidateWithoutApplying()
    {
        var capture = new DisplayConfigReader().Capture();
        var monitors = capture.DomainSnapshot.Displays.Where(x => x.State == DisplayState.Active &&
            x.Connection == "DisplayPort external").ToArray();
        if (capture.ActivePathCount != 3 || monitors.Length != 3)
        { Assert.Inconclusive("Three-monitor Desktop topology is required."); return; }
        var identities = ConfirmedTestIdentities(capture);
        var original = SavedNativeTopology.FromCapture(capture);
        for (int mask = 1; mask < 8; mask++)
        {
            var selected = monitors.Where((_, index) => (mask & (1 << index)) != 0).ToArray();
            var ids = selected.Select(x => $"test-monitor-{x.TargetId}").ToArray();
            var profile = new DisplayProfile("Selected monitors", DisplayProfileKind.MonitorSelection, ids, ids[0]);
            var proposal = new DisplayConfigProposalBuilder().ForMonitorSelection(
                capture, original, profile, identities);
            Assert.HasCount(ids.Length, proposal.Paths);
            new NativeDisplayConfigAdapter().Validate(proposal); // SDC_VALIDATE only
        }
        Assert.IsTrue(new NativeDisplayConfigAdapter().MatchesSaved(original));
    }

    [TestMethod]
    public async Task BootLayoutSaveRejectsWrongIdentityWithoutWriting()
    {
        var reader = new DisplayConfigReader();
        var before = reader.Capture();
        var databaseBefore = reader.ReadSavedDisplayPaths().ToArray();
        var monitors = before.DomainSnapshot.Displays.Where(x =>
            x.Connection == "DisplayPort external").Take(3).ToArray();
        if (monitors.Length != 3)
        { Assert.Inconclusive("Three detected monitors are required."); return; }
        // Etkin ekranlardan birinin kimliği doğrulanmamış (listede yok) -> kayıt yazmadan reddedilmeli.
        var identities = ConfirmedTestIdentities(before)
            .Where(x => x.ScreenId != $"test-monitor-{monitors[2].TargetId}").ToArray();
        var result = await new DisplayTransitionCoordinator().SaveCurrentBootLayoutAsync(
            identities, "not-used.exe");
        Assert.AreEqual(DisplayTransitionOutcome.Rejected, result.Outcome);
        Assert.IsTrue(new NativeDisplayConfigAdapter().MatchesSaved(SavedNativeTopology.FromCapture(before)));
        CollectionAssert.AreEqual(databaseBefore, reader.ReadSavedDisplayPaths().ToArray());
    }

    private static DisplayIdentity[] ConfirmedTestIdentities(TopologyCapture capture) =>
        capture.DomainSnapshot.Displays.Select(d => new DisplayIdentity(
            d.Connection == "DisplayPort external" ? $"test-monitor-{d.TargetId}" : $"test-other-{d.TargetId}",
            d.MonitorDevicePath, null, d.EdidManufacturerId, d.EdidProductCodeId, null,
            d.AdapterId, d.TargetId, d.Connection, d.ConnectorInstance, true)).ToArray();
}
