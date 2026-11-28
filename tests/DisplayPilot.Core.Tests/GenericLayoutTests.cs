using DisplayPilot.Core;

namespace DisplayPilot.Core.Tests;

/// <summary>Kaç monitör olursa olsun ve hangi bağlantıyla bağlanırsa bağlansın aynı kuralların geçerli olduğunu sınar.</summary>
[TestClass]
public class GenericLayoutTests
{
    private static DisplayIdentity Monitor(string id, uint target, int order, string connection = "DisplayPort external",
        bool confirmed = true) =>
        new(id, $@"\\?\DISPLAY#M#{id}", $@"DISPLAY\M\{id}", 1, (ushort)(100 + target), null, "adapter", target,
            connection, 0, confirmed, id, DisplayRole.Monitor, order);

    private static DisplayIdentity Console(string id, uint target) =>
        new(id, $@"\\?\DISPLAY#T#{id}", $@"DISPLAY\T\{id}", 2, 1, null, "adapter", target, "HDMI", 0, true,
            "TV", DisplayRole.Console, 99);

    private static DisplayObservation Seen(DisplayIdentity identity, DisplayState state) =>
        new(identity.MonitorDevicePath, identity.PnpInstanceId, identity.EdidManufacturerId,
            identity.EdidProductCodeId, null, "adapter", identity.LastTargetId!.Value, identity.LastConnection!,
            0, state, true);

    [TestMethod]
    public void SelectionAcceptsAnyNumberOfMonitorsAndIgnoresConnectionType()
    {
        // İki monitör: biri HDMI ile bağlı olsa bile rolü Monitör olduğu için seçilebilir.
        var two = new[] { Monitor("a", 1, 0, "HDMI"), Monitor("b", 2, 1), Console("tv", 9) };
        var ids = MonitorSelectionRules.ResolveMonitorIds(
            new DisplayProfile("Seçim", DisplayProfileKind.MonitorSelection, ["a"], "a"), two);
        CollectionAssert.AreEqual(new[] { "a", "b" }, ids.ToArray());

        // Beş monitör: eskiden üçle sınırlıydı.
        var five = Enumerable.Range(0, 5).Select(i => Monitor($"m{i}", (uint)i + 1, i)).ToArray();
        var all = MonitorSelectionRules.ResolveMonitorIds(
            new DisplayProfile("Seçim", DisplayProfileKind.MonitorSelection, ["m4", "m0", "m2", "m3"], "m0"), five);
        Assert.HasCount(5, all);
        CollectionAssert.AreEqual(new[] { "m0", "m1", "m2", "m3", "m4" }, all.ToArray());
    }

    [TestMethod]
    public void SelectionRejectsConsoleUnconfirmedUnknownEmptyAndDuplicateScreens()
    {
        var identities = new[] { Monitor("a", 1, 0), Monitor("pending", 2, 1, confirmed: false), Console("tv", 9) };
        DisplayProfile Selection(params string[] ids) =>
            new("Seçim", DisplayProfileKind.MonitorSelection, ids, ids.Length == 0 ? null : ids[0]);

        Assert.ThrowsExactly<InvalidOperationException>(() => MonitorSelectionRules.ResolveMonitorIds(Selection("tv"), identities));
        Assert.ThrowsExactly<InvalidOperationException>(() => MonitorSelectionRules.ResolveMonitorIds(Selection("pending"), identities));
        Assert.ThrowsExactly<InvalidOperationException>(() => MonitorSelectionRules.ResolveMonitorIds(Selection("nope"), identities));
        Assert.ThrowsExactly<InvalidOperationException>(() => MonitorSelectionRules.ResolveMonitorIds(Selection(), identities));
        Assert.ThrowsExactly<InvalidOperationException>(() => MonitorSelectionRules.ResolveMonitorIds(Selection("a", "A"), identities));
        // Yanlış profil türü de reddedilir.
        Assert.ThrowsExactly<InvalidOperationException>(() => MonitorSelectionRules.ResolveMonitorIds(
            new DisplayProfile("Masaüstü", DisplayProfileKind.Desktop, ["a"], null), identities));
    }

    [TestMethod]
    public void NoConfirmedMonitorsMeansNoSelectionIsPossible()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => MonitorSelectionRules.ResolveMonitorIds(
            new DisplayProfile("Seçim", DisplayProfileKind.MonitorSelection, ["tv"], "tv"), [Console("tv", 9)]));
    }

    [TestMethod]
    public void PlannerHandlesDesktopProfilesOfAnySize()
    {
        foreach (int count in new[] { 1, 2, 4, 6 })
        {
            var monitors = Enumerable.Range(0, count).Select(i => Monitor($"m{i}", (uint)i + 1, i)).ToList();
            var tv = Console("tv", 90);
            var identities = monitors.Append(tv).ToArray();
            var snapshot = new DisplaySnapshot(DateTimeOffset.UtcNow,
                monitors.Select(m => Seen(m, DisplayState.Active)).Append(Seen(tv, DisplayState.DetectedInactive)).ToArray());

            var desktop = DisplayProfile.Desktop(monitors.Select(m => m.ScreenId).ToArray());
            var result = new ProfilePlanner().Plan(desktop, snapshot, identities);

            Assert.IsTrue(result.CanApply, $"{count} monitör: " + string.Join(" ", result.Reasons));
            Assert.IsFalse(result.DesiredActiveStates["tv"]);
            Assert.AreEqual(count, result.DesiredActiveStates.Count(x => x.Value));
        }
    }

    [TestMethod]
    public void ConsoleProfileKeepsOnlyTheConsoleScreen()
    {
        var a = Monitor("a", 1, 0); var b = Monitor("b", 2, 1); var tv = Console("tv", 9);
        var snapshot = new DisplaySnapshot(DateTimeOffset.UtcNow,
            [Seen(a, DisplayState.Active), Seen(b, DisplayState.Active), Seen(tv, DisplayState.DetectedInactive)]);
        var result = new ProfilePlanner().Plan(DisplayProfile.Console("tv"), snapshot, [a, b, tv]);
        Assert.IsTrue(result.CanApply, string.Join(" ", result.Reasons));
        Assert.IsTrue(result.DesiredActiveStates["tv"]);
        Assert.IsFalse(result.DesiredActiveStates["a"]);
        Assert.AreEqual("tv", result.PrimaryScreenId);
    }
}
