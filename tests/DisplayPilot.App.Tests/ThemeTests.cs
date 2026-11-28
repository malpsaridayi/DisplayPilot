namespace DisplayPilot.App.Tests;

[TestClass]
public sealed class ThemeTests
{
    [TestMethod]
    public void ParseAndTextRoundTrip()
    {
        Assert.AreEqual(AppTheme.Light, ThemeManager.Parse("light"));
        Assert.AreEqual(AppTheme.Dark, ThemeManager.Parse("DARK"));
        Assert.AreEqual(AppTheme.System, ThemeManager.Parse(null));
        Assert.AreEqual(AppTheme.System, ThemeManager.Parse("unknown"));
        foreach (var mode in Enum.GetValues<AppTheme>())
            Assert.AreEqual(mode, ThemeManager.Parse(ThemeManager.ToText(mode)));
    }
}