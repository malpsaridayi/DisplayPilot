using DisplayPilot.Core;

namespace DisplayPilot.Core.Tests;

[TestClass]
public class LegacyUpgradeTests
{
    private static DisplayIdentity Identity(string id, string connection, DisplayRole? role = null, string? name = null, int? order = null) =>
        new(id, $@"\\?\DISPLAY#X#{id}", $@"DISPLAY\X\{id}", 1, 2, null, "adapter", 1, connection, 0, true, name, role, order);

    private static ProfileStoreDocument Doc(params DisplayIdentity[] identities) =>
        new(ProfileStoreDocument.CurrentSchemaVersion, identities, []);

    [TestMethod]
    public void RoleIsInferredFromHdmiOnlyWhenMissing()
    {
        Assert.AreEqual(DisplayRole.Console, Identity("a", "HDMI").EffectiveRole());
        Assert.AreEqual(DisplayRole.Monitor, Identity("b", "DisplayPort external").EffectiveRole());
        // Açıkça yazılmış rol, bağlantı türüne rağmen korunur.
        Assert.AreEqual(DisplayRole.Monitor, Identity("c", "HDMI", DisplayRole.Monitor).EffectiveRole());
        Assert.AreEqual(DisplayRole.Console, Identity("d", "DisplayPort external", DisplayRole.Console).EffectiveRole());
    }

    [TestMethod]
    public void UpgradeFillsMissingMetadataAndKeepsExistingValues()
    {
        var (upgraded, changed) = LegacyIdentityUpgrader.Upgrade(Doc(
            Identity("screen-center", "DisplayPort external"),
            Identity("screen-tv", "HDMI"),
            Identity("my-own-screen", "DisplayPort external", DisplayRole.Monitor, "Masa", 7)));

        Assert.IsTrue(changed);
        var center = upgraded.Identities.Single(x => x.ScreenId == "screen-center");
        Assert.IsNull(center.DisplayName); // ad çıkarımı yapılmaz; kullanıcı verir
        Assert.AreEqual(DisplayRole.Monitor, center.Role);
        Assert.IsNotNull(center.Order);
        var tv = upgraded.Identities.Single(x => x.ScreenId == "screen-tv");
        Assert.AreEqual(DisplayRole.Console, tv.Role);
        // Kullanıcının verdiği ad ve sıra asla ezilmez.
        var own = upgraded.Identities.Single(x => x.ScreenId == "my-own-screen");
        Assert.AreEqual("Masa", own.DisplayName);
        Assert.AreEqual(7, own.Order);
    }

    [TestMethod]
    public void UpgradeOfCompleteDocumentChangesNothing()
    {
        var doc = Doc(Identity("x", "DisplayPort external", DisplayRole.Monitor, "Sol", 0));
        var (same, changed) = LegacyIdentityUpgrader.Upgrade(doc);
        Assert.IsFalse(changed);
        Assert.AreSame(doc, same);
    }
}
