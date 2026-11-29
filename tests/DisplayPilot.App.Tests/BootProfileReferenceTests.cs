using DisplayPilot.App;
using DisplayPilot.Core;

namespace DisplayPilot.App.Tests;

[TestClass]
public class BootProfileReferenceTests
{
    private static DisplayIdentity Monitor(string id) => new(id, null, null, null, null, null,
        null, null, null, null, true, Role: DisplayRole.Monitor);

    [TestMethod]
    public void LastSelectedModeReplacesPreviousStartupChoice()
    {
        var settings = new UiSettings();
        var desktop = DisplayProfile.Desktop("left", "center", "right");
        var console = DisplayProfile.Console("tv");

        BootProfileReference.Record(settings, console, "Console");
        Assert.AreEqual("console", settings.BootProfileId);

        BootProfileReference.Record(settings, desktop, "Three monitors");
        Assert.AreEqual("desktop", settings.BootProfileId);
        Assert.AreEqual(desktop, BootProfileReference.Resolve(settings, [desktop, console], []));
        Assert.AreEqual("Three monitors", settings.BootLayoutText);
    }

    [TestMethod]
    public void MonitorSubsetSurvivesSettingsRoundTripAndRejectsUnknownScreen()
    {
        var settings = new UiSettings();
        var selected = new DisplayProfile("Selected", DisplayProfileKind.MonitorSelection,
            ["center", "right"], "center");
        var identities = new[] { Monitor("left"), Monitor("center"), Monitor("right") };
        BootProfileReference.Record(settings, selected, "Center and right");

        var loaded = System.Text.Json.JsonSerializer.Deserialize<UiSettings>(
            System.Text.Json.JsonSerializer.Serialize(settings))!;
        var restored = BootProfileReference.Resolve(loaded, [], identities);
        Assert.IsNotNull(restored);
        Assert.AreEqual(DisplayProfileKind.MonitorSelection, restored.Kind);
        CollectionAssert.AreEqual(new[] { "center", "right" }, restored.ActiveScreenIds.ToArray());
        Assert.AreEqual("center", restored.PrimaryScreenId);

        loaded.BootMonitorIds = ["center", "unknown"];
        Assert.IsNull(BootProfileReference.Resolve(loaded, [], identities));
    }

    [TestMethod]
    public void RenamedOrDeletedCustomProfileCannotResolveStaleReference()
    {
        var settings = new UiSettings();
        var custom = new DisplayProfile("Games", DisplayProfileKind.Custom, ["center"], "center");
        BootProfileReference.Record(settings, custom, "Games");

        Assert.AreEqual(custom, BootProfileReference.Resolve(settings, [custom], []));
        Assert.IsNull(BootProfileReference.Resolve(settings, [], []));
    }
}
