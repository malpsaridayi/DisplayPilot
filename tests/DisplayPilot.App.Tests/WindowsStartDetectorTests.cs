using DisplayPilot.App;

namespace DisplayPilot.App.Tests;

[TestClass]
public sealed class WindowsStartDetectorTests
{
    private static readonly DateTime Boot = new(2026, 11, 29, 22, 1, 27);
    private static readonly DateTime Stop = Boot.AddSeconds(-21);
    private static readonly DateTime Request = Boot.AddSeconds(-43);

    [TestMethod]
    public void DistinguishesTurkishRestartFromShutdown()
    {
        Assert.AreEqual(WindowsStartKind.Restart,
            WindowsStartDetector.Classify(Boot, Stop, Request, "yeniden başlat"));
        Assert.AreEqual(WindowsStartKind.PowerOn,
            WindowsStartDetector.Classify(Boot, Stop, Request, "kapat"));
    }

    [TestMethod]
    public void UnknownOrStaleEvidenceNeverClaimsRestart()
    {
        Assert.AreEqual(WindowsStartKind.Unknown,
            WindowsStartDetector.Classify(Boot, null, Request, "yeniden başlat"));
        Assert.AreEqual(WindowsStartKind.Unknown,
            WindowsStartDetector.Classify(Boot, Stop, Boot.AddSeconds(1), "yeniden başlat"));
        Assert.AreEqual(WindowsStartKind.Unknown,
            WindowsStartDetector.Classify(Boot, Stop, Request, "other"));
    }
}
