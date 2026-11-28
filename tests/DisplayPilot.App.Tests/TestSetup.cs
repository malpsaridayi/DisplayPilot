namespace DisplayPilot.App.Tests;

[TestClass]
public static class TestSetup
{
    // Testler hata kaydı yazarsa bunlar kullanıcının gerçek günlük klasörüne değil, geçici bir klasöre gitsin.
    [AssemblyInitialize]
    public static void RedirectLogs(TestContext _) =>
        Environment.SetEnvironmentVariable("DISPLAYPILOT_LOG_DIR",
            Path.Combine(Path.GetTempPath(), "displaypilot-test-logs"));
}
