using DisplayPilot.Core;

namespace DisplayPilot.Core.Tests;

[TestClass]
public class SetupBuilderTests
{
    private static SetupDisplay Display(string name, uint target, bool active, int? x, string connection = "DisplayPort external") =>
        new(new DisplayObservation($@"\\?\DISPLAY#M#{name}", null, 1, (ushort)(10 + target), null, "adapter", target,
            connection, 0, active ? DisplayState.Active : DisplayState.DetectedInactive, true, name), active, x);

    private static SetupChoice Choice(SetupDisplay d, string name, DisplayRole role, bool include = true) =>
        new(d.Observation.MonitorDevicePath!, include, name, role);

    [TestMethod]
    public void BuildsIdentitiesOrderedByLayoutAndProfilesFromRoles()
    {
        var right = Display("B", 2, true, 2560); var left = Display("A", 1, true, -2560);
        var center = Display("C", 3, true, 0); var tv = Display("T", 9, false, null, "HDMI");
        var doc = SetupBuilder.Build([right, left, center, tv],
            [Choice(right, "Sağ", DisplayRole.Monitor), Choice(left, "Sol", DisplayRole.Monitor),
             Choice(center, "Orta", DisplayRole.Monitor), Choice(tv, "TV", DisplayRole.Console)]);

        CollectionAssert.AreEqual(new[] { "Sol", "Orta", "Sağ", "TV" }, doc.Identities.Select(x => x.DisplayName).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, doc.Identities.Select(x => x.Order!.Value).ToArray());
        Assert.IsTrue(doc.Identities.All(x => x.UserConfirmed && x.ScreenId.StartsWith("screen-")));
        Assert.AreEqual(4, doc.Identities.Select(x => x.ScreenId).Distinct().Count());
        var desktop = doc.Profiles.Single(x => x.Kind == DisplayProfileKind.Desktop);
        Assert.HasCount(3, desktop.ActiveScreenIds);
        var console = doc.Profiles.Single(x => x.Kind == DisplayProfileKind.Console);
        Assert.AreEqual(doc.Identities.Single(x => x.DisplayName == "TV").ScreenId, console.PrimaryScreenId);
    }

    [TestMethod]
    public void WorksWithASingleMonitorAndNoConsole()
    {
        var only = Display("A", 1, true, 0);
        var doc = SetupBuilder.Build([only], [Choice(only, "Ekran", DisplayRole.Monitor)]);
        Assert.HasCount(1, doc.Identities);
        Assert.IsFalse(doc.Profiles.Any(x => x.Kind == DisplayProfileKind.Console));
    }

    [TestMethod]
    public void ValidationBlocksBadChoicesAndWarnsAboutActiveConsole()
    {
        var a = Display("A", 1, true, 0); var b = Display("B", 2, false, null); var tv = Display("T", 9, true, 2560, "HDMI");
        var all = new[] { a, b, tv };
        IReadOnlyList<SetupIssue> Check(params SetupChoice[] c) => SetupBuilder.Validate(all, c);

        Assert.IsTrue(Check(Choice(a, "A", DisplayRole.Monitor, false)).Any(x => x.Kind == SetupIssueKind.NothingIncluded));
        Assert.IsTrue(Check(Choice(tv, "TV", DisplayRole.Console)).Any(x => x.Kind == SetupIssueKind.NoMonitor));
        Assert.IsTrue(Check(Choice(a, "A", DisplayRole.Monitor), Choice(b, "A", DisplayRole.Monitor))
            .Any(x => x.Kind == SetupIssueKind.DuplicateName));
        Assert.IsTrue(Check(Choice(a, " ", DisplayRole.Monitor)).Any(x => x.Kind == SetupIssueKind.EmptyName));
        Assert.IsTrue(Check(Choice(a, "A", DisplayRole.Monitor), Choice(b, "B", DisplayRole.Monitor))
            .Any(x => x.Kind == SetupIssueKind.MonitorNotActive && x.IsBlocking));
        Assert.IsTrue(Check(Choice(a, "A", DisplayRole.Console), Choice(tv, "T", DisplayRole.Console))
            .Any(x => x.Kind == SetupIssueKind.TooManyConsole));
        var warn = Check(Choice(a, "A", DisplayRole.Monitor), Choice(tv, "TV", DisplayRole.Console));
        Assert.IsTrue(warn.Any(x => x.Kind == SetupIssueKind.ConsoleActiveWithMonitors && !x.IsBlocking));
        Assert.IsFalse(warn.Any(x => x.IsBlocking));
        Assert.ThrowsExactly<InvalidOperationException>(() => SetupBuilder.Build(all, [Choice(tv, "TV", DisplayRole.Console)]));
    }

    [TestMethod]
    public void RerunKeepsIdsAndCustomProfilesAndDropsMissingScreens()
    {
        var a = Display("A", 1, true, 0); var b = Display("B", 2, true, 2560);
        var first = SetupBuilder.Build([a, b], [Choice(a, "Sol", DisplayRole.Monitor), Choice(b, "Sağ", DisplayRole.Monitor)]);
        string idA = first.Identities.Single(x => x.DisplayName == "Sol").ScreenId;
        string idB = first.Identities.Single(x => x.DisplayName == "Sağ").ScreenId;
        var withCustom = first with
        {
            Profiles = first.Profiles.Concat([
                new DisplayProfile("Yalnız sol", DisplayProfileKind.Custom, [idA], idA),
                new DisplayProfile("İkisi", DisplayProfileKind.Custom, [idA, idB], idA)]).ToArray()
        };

        // İkinci kurulumda yalnız A seçilir ve adı değişir; B kaldırılır.
        var second = SetupBuilder.Build([a, b], [Choice(a, "Ana", DisplayRole.Monitor), Choice(b, "Sağ", DisplayRole.Monitor, false)], withCustom);
        Assert.HasCount(1, second.Identities);
        Assert.AreEqual(idA, second.Identities[0].ScreenId);   // kimlik korunur
        Assert.AreEqual("Ana", second.Identities[0].DisplayName); // ad güncellenir
        Assert.IsTrue(second.Profiles.Any(x => x.Name == "Yalnız sol"));
        Assert.IsFalse(second.Profiles.Any(x => x.Name == "İkisi")); // B yok, profil de kaldırılır
    }

    [TestMethod]
    public void SuggestsConsoleOnlyForHdmi()
    {
        Assert.AreEqual(DisplayRole.Console, SetupBuilder.SuggestRole(Display("T", 1, true, 0, "HDMI").Observation));
        Assert.AreEqual(DisplayRole.Monitor, SetupBuilder.SuggestRole(Display("M", 2, true, 0).Observation));
    }
}
