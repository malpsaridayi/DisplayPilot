using System.Text.Json.Nodes;

namespace DisplayPilot.Core.Tests;

[TestClass]
public sealed class IdentityTests
{
    [TestMethod]
    public void TwinModelsResolveByExactPnPId()
    {
        var snapshot = Fixtures.Snapshot();
        var results = new DisplayIdentityResolver().Resolve(snapshot, Fixtures.Identities());
        Assert.HasCount(4, results);
        Assert.AreEqual("screen-left", results[1].ScreenId);
        Assert.AreEqual("screen-right", results[2].ScreenId);
        Assert.IsTrue(results.All(x => x.Status == IdentityResolutionStatus.Resolved));
    }

    [TestMethod]
    public void UnconfirmedTelevisionCannotResolve()
    {
        var identities = Fixtures.Identities().Select(x =>
            x.ScreenId == "screen-tv" ? x with { UserConfirmed = false } : x).ToArray();
        var result = new DisplayIdentityResolver().Resolve(Fixtures.Snapshot(), identities);
        Assert.AreEqual(IdentityResolutionStatus.NeedsConfirmation, result[3].Status);
        Assert.IsNull(result[3].ScreenId);
    }

    [TestMethod]
    public void DuplicatePnPObservationIsAmbiguous()
    {
        var displays = Fixtures.Snapshot().Displays.ToList();
        displays.Add(displays[1] with { TargetId = 999 });
        var result = new DisplayIdentityResolver().Resolve(new(DateTimeOffset.UtcNow, displays), Fixtures.Identities());
        Assert.AreEqual(IdentityResolutionStatus.Ambiguous, result[1].Status);
        Assert.AreEqual(IdentityResolutionStatus.Ambiguous, result[4].Status);
    }

    [TestMethod]
    public void MatchingModelAndTargetNumberAloneNeverResolve()
    {
        var observed = Fixtures.Snapshot().Displays[1] with
        {
            PnpInstanceId = null, MonitorDevicePath = null, EdidSerialNumber = null
        };
        var result = new DisplayIdentityResolver().Resolve(new(DateTimeOffset.UtcNow, [observed]), Fixtures.Identities());
        Assert.AreEqual(IdentityResolutionStatus.Unknown, result[0].Status);
    }

    [TestMethod]
    public void ConflictingEdidSerialRejectsReusedPnPId()
    {
        var saved = Fixtures.Identities()[1] with { EdidManufacturerId = 123, EdidProductCodeId = 456, EdidSerialNumber = "SERIAL-A" };
        var observed = Fixtures.Snapshot().Displays[1] with { EdidManufacturerId = 123, EdidProductCodeId = 456, EdidSerialNumber = "SERIAL-B" };
        var result = new DisplayIdentityResolver().Resolve(new(DateTimeOffset.UtcNow, [observed]), [saved]);
        Assert.AreEqual(IdentityResolutionStatus.Unknown, result[0].Status);
    }
}

[TestClass]
public sealed class ProfilePlannerTests
{
    [TestMethod]
    public void ConsolePlanRequiresConfirmedAvailableTv()
    {
        var result = new ProfilePlanner().Plan(DisplayProfile.Console("screen-tv"), Fixtures.Snapshot(), Fixtures.Identities());
        Assert.IsTrue(result.CanApply);
        Assert.AreEqual("screen-tv", result.PrimaryScreenId);
        Assert.IsTrue(result.DesiredActiveStates["screen-tv"]);
        Assert.IsFalse(result.DesiredActiveStates["screen-center"]);
    }

    [TestMethod]
    public void ConsolePlanAcceptsOnlyCenterMonitorCurrentlyActive()
    {
        var displays = Fixtures.Snapshot().Displays.Select(d => d with
        {
            State = d.TargetId == 256 ? DisplayState.Active : DisplayState.DetectedInactive
        }).ToArray();
        var result = new ProfilePlanner().Plan(DisplayProfile.Console("screen-tv"),
            new DisplaySnapshot(DateTimeOffset.UtcNow, displays), Fixtures.Identities());
        Assert.IsTrue(result.CanApply, string.Join(" ", result.Reasons));
        Assert.IsTrue(result.DesiredActiveStates["screen-tv"]);
        Assert.IsFalse(result.DesiredActiveStates["screen-center"]);
    }

    [TestMethod]
    public void MissingTvRejectsConsolePlanWithoutDisablingMonitors()
    {
        var displays = Fixtures.Snapshot().Displays.Take(3).ToArray();
        var result = new ProfilePlanner().Plan(DisplayProfile.Console("screen-tv"),
            new(DateTimeOffset.UtcNow, displays), Fixtures.Identities());
        Assert.IsFalse(result.CanApply);
        Assert.IsTrue(result.Reasons.Any(x => x.Contains("screen-tv", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void UnknownActiveTargetRejectsSwitch()
    {
        var displays = Fixtures.Snapshot().Displays.ToList();
        displays.Add(new(null, null, null, null, null, "adapter", 500, "HDMI", null, DisplayState.Active, true));
        var result = new ProfilePlanner().Plan(DisplayProfile.Console("screen-tv"),
            new(DateTimeOffset.UtcNow, displays), Fixtures.Identities());
        Assert.IsFalse(result.CanApply);
    }

    [TestMethod]
    public void EmptyProfileAndInactivePrimaryAreRejected()
    {
        var planner = new ProfilePlanner();
        Assert.IsFalse(planner.Plan(new("Empty", DisplayProfileKind.Custom, [], null),
            Fixtures.Snapshot(), Fixtures.Identities()).CanApply);
        Assert.IsFalse(planner.Plan(new("Bad", DisplayProfileKind.Custom, ["screen-center"], "screen-tv"),
            Fixtures.Snapshot(), Fixtures.Identities()).CanApply);
    }

    [TestMethod]
    public void DesktopProfileKeepsAllMonitorsAndCurrentPrimary()
    {
        var result = new ProfilePlanner().Plan(DisplayProfile.Desktop(
            "screen-center", "screen-left", "screen-right"),
            Fixtures.Snapshot(), Fixtures.Identities());
        Assert.IsTrue(result.CanApply);
        Assert.AreEqual(3, result.DesiredActiveStates.Values.Count(x => x));
        Assert.IsNull(result.PrimaryScreenId);
    }

    [TestMethod]
    public void UnavailableTvAndConcurrentTransitionRejectConsolePlan()
    {
        var displays = Fixtures.Snapshot().Displays.ToArray();
        displays[3] = displays[3] with { TargetAvailable = false };
        Assert.IsFalse(new ProfilePlanner().Plan(DisplayProfile.Console("screen-tv"),
            new(DateTimeOffset.UtcNow, displays), Fixtures.Identities()).CanApply);
        displays[3] = displays[3] with { TargetAvailable = true, State = DisplayState.Transitioning };
        Assert.IsFalse(new ProfilePlanner().Plan(DisplayProfile.Console("screen-tv"),
            new(DateTimeOffset.UtcNow, displays), Fixtures.Identities()).CanApply);
    }
}

[TestClass]
public sealed class ProfileStoreTests
{
    [TestMethod]
    public async Task RoundTripPreservesProfilesAndIdentities()
    {
        string path = TempPath();
        try
        {
            var store = new JsonProfileStore(path);
            var document = new ProfileStoreDocument(1, Fixtures.Identities(),
                [DisplayProfile.Desktop("screen-center", "screen-left", "screen-right"),
                 DisplayProfile.Console("screen-tv")]);
            await store.SaveAsync(document);
            StringAssert.Contains(await File.ReadAllTextAsync(path), "\"kind\": \"Console\"");
            var loaded = await store.LoadAsync();
            Assert.HasCount(4, loaded.Identities);
            Assert.HasCount(2, loaded.Profiles);
            Assert.AreEqual("screen-tv", loaded.Profiles[1].PrimaryScreenId);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public async Task UnsupportedFutureSchemaIsRejected()
    {
        string path = TempPath();
        try
        {
            await File.WriteAllTextAsync(path, """{"schemaVersion":99,"identities":[],"profiles":[]}""");
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => new JsonProfileStore(path).LoadAsync());
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public async Task RegisteredMigrationUpgradesOlderDocument()
    {
        string path = TempPath();
        try
        {
            await File.WriteAllTextAsync(path, """{"schemaVersion":0,"identities":[],"profiles":[]}""");
            var document = await new JsonProfileStore(path, [new TestMigration()]).LoadAsync();
            Assert.AreEqual(1, document.SchemaVersion);
        }
        finally { File.Delete(path); }
    }

    private static string TempPath() => Path.Combine(Path.GetTempPath(), "displaypilot-test-" + Guid.NewGuid().ToString("N") + ".json");
    private sealed class TestMigration : IProfileSchemaMigration
    {
        public int FromVersion => 0;
        public int ToVersion => 1;
        public JsonObject Migrate(JsonObject document) => document;
    }
}

internal static class Fixtures
{
    public static DisplaySnapshot Snapshot() => new(DateTimeOffset.UtcNow,
    [
        Observation("DISPLAY\\TST0A01\\UID256", 256, DisplayState.Active),
        Observation("DISPLAY\\TST0B02\\UID260", 260, DisplayState.Active),
        Observation("DISPLAY\\TST0B02\\UID264", 264, DisplayState.Active),
        Observation("DISPLAY\\TST0C03\\UID268", 268, DisplayState.DetectedInactive, "HDMI")
    ]);

    public static DisplayIdentity[] Identities() =>
    [
        Identity("screen-center", "DISPLAY\\TST0A01\\UID256", 256),
        Identity("screen-left", "DISPLAY\\TST0B02\\UID260", 260),
        Identity("screen-right", "DISPLAY\\TST0B02\\UID264", 264),
        Identity("screen-tv", "DISPLAY\\TST0C03\\UID268", 268, "HDMI")
    ];

    private static DisplayObservation Observation(string pnp, uint target, DisplayState state, string connection = "DisplayPort") =>
        new(null, pnp, null, null, null, "adapter", target, connection, null, state, true);
    private static DisplayIdentity Identity(string screenId, string pnp, uint target, string connection = "DisplayPort") =>
        new(screenId, null, pnp, null, null, null, "adapter", target, connection, null, true);
}

[TestClass]
public sealed class SafeTransitionRunnerTests
{
    [TestMethod]
    public async Task VerifiedFlowSavesWithoutWaitingForImageConfirmation()
    {
        var steps = new FakeSteps { Confirm = false, HangAtConfirmation = true };
        var result = await new SafeTransitionRunner().RunVerifiedAsync(steps);
        Assert.AreEqual(SafeTransitionOutcome.Confirmed, result.Outcome);
        CollectionAssert.AreEqual(new[] { "validate", "arm", "apply", "verify", "verify", "commit" }, steps.Calls);
    }

    [TestMethod]
    public async Task VerifiedFlowRollsBackOnCommitFailure()
    {
        var steps = new FakeSteps { FailAt = "commit" };
        var result = await new SafeTransitionRunner().RunVerifiedAsync(steps);
        Assert.AreEqual(SafeTransitionOutcome.RolledBack, result.Outcome);
        CollectionAssert.DoesNotContain(steps.Calls, "confirm");
        Assert.AreEqual("rollback", steps.Calls.Last());
    }

    [TestMethod]
    public async Task SuccessfulFlowValidatesArmsAppliesVerifiesAndConfirms()
    {
        var steps = new FakeSteps();
        var result = await new SafeTransitionRunner().RunAsync(steps, TimeSpan.FromSeconds(1));
        Assert.AreEqual(SafeTransitionOutcome.Confirmed, result.Outcome);
        CollectionAssert.AreEqual(new[] { "validate", "arm", "apply", "verify", "confirm", "verify", "commit" }, steps.Calls);
    }

    [TestMethod]
    public async Task FailedValidationNeverArmsOrApplies()
    {
        var steps = new FakeSteps { FailAt = "validate" };
        var result = await new SafeTransitionRunner().RunAsync(steps, TimeSpan.FromSeconds(1));
        Assert.AreEqual(SafeTransitionOutcome.Rejected, result.Outcome);
        CollectionAssert.AreEqual(new[] { "validate" }, steps.Calls);
    }

    [TestMethod]
    public async Task FailedApplyAndVerificationBothRollback()
    {
        foreach (string stage in new[] { "apply", "verify" })
        {
            var steps = new FakeSteps { FailAt = stage };
            var result = await new SafeTransitionRunner().RunAsync(steps, TimeSpan.FromSeconds(1));
            Assert.AreEqual(SafeTransitionOutcome.RolledBack, result.Outcome);
            Assert.AreEqual("rollback", steps.Calls.Last());
        }
    }

    [TestMethod]
    public async Task MissingUserConfirmationRollsBack()
    {
        var steps = new FakeSteps { Confirm = false };
        var result = await new SafeTransitionRunner().RunAsync(steps, TimeSpan.FromSeconds(1));
        Assert.AreEqual(SafeTransitionOutcome.RolledBack, result.Outcome);
        Assert.AreEqual("rollback", steps.Calls.Last());
    }

    [TestMethod]
    public async Task FailedPersistenceAfterConfirmationRollsBack()
    {
        var steps = new FakeSteps { FailAt = "commit" };
        var result = await new SafeTransitionRunner().RunAsync(steps, TimeSpan.FromSeconds(1));
        Assert.AreEqual(SafeTransitionOutcome.RolledBack, result.Outcome);
        CollectionAssert.AreEqual(new[] { "validate", "arm", "apply", "verify", "confirm",
            "verify", "commit", "rollback" }, steps.Calls);
    }

    [TestMethod]
    public async Task UnresponsiveConfirmationTimesOutAndRollsBack()
    {
        var steps = new FakeSteps { HangAtConfirmation = true };
        var result = await new SafeTransitionRunner().RunAsync(steps, TimeSpan.FromMilliseconds(80));
        Assert.AreEqual(SafeTransitionOutcome.RolledBack, result.Outcome);
        Assert.AreEqual("rollback", steps.Calls.Last());
        CollectionAssert.DoesNotContain(steps.Calls, "commit");
    }

    [TestMethod]
    public async Task RollbackFailureIsReported()
    {
        var steps = new FakeSteps { FailAt = "apply", RollbackWorks = false };
        var result = await new SafeTransitionRunner().RunAsync(steps, TimeSpan.FromSeconds(1));
        Assert.AreEqual(SafeTransitionOutcome.RecoveryFailed, result.Outcome);
    }

    [TestMethod]
    public async Task ConfirmationWindowAllowsRoadmapMaximumButRejectsLongerWait()
    {
        var result = await new SafeTransitionRunner().RunAsync(new FakeSteps(), TimeSpan.FromSeconds(20));
        Assert.AreEqual(SafeTransitionOutcome.Confirmed, result.Outcome);
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
            new SafeTransitionRunner().RunAsync(new FakeSteps(), TimeSpan.FromSeconds(21)));
    }

    private sealed class FakeSteps : ISafeTransitionSteps
    {
        public List<string> Calls { get; } = [];
        public string? FailAt { get; init; }
        public bool Confirm { get; init; } = true;
        public bool RollbackWorks { get; init; } = true;
        public bool HangAtConfirmation { get; init; }
        private void Call(string name)
        {
            Calls.Add(name);
            if (FailAt == name) throw new InvalidOperationException("Simulated " + name + " failure.");
        }
        public Task ValidateAsync(CancellationToken cancellationToken) { Call("validate"); return Task.CompletedTask; }
        public Task ArmIndependentRecoveryAsync(CancellationToken cancellationToken) { Call("arm"); return Task.CompletedTask; }
        public Task ApplyAsync() { Call("apply"); return Task.CompletedTask; }
        public Task<bool> VerifyAsync() { Call("verify"); return Task.FromResult(true); }
        public Task<bool> RequestUserConfirmationAsync(CancellationToken cancellationToken)
        {
            Call("confirm");
            return HangAtConfirmation ? WaitForever(cancellationToken) : Task.FromResult(Confirm);
        }
        private static async Task<bool> WaitForever(CancellationToken token)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return true;
        }
        public Task CommitConfirmationAsync() { Call("commit"); return Task.CompletedTask; }
        public Task<bool> RollbackAsync() { Call("rollback"); return Task.FromResult(RollbackWorks); }
    }
}
