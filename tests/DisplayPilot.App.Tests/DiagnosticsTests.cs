using DisplayPilot.App;

namespace DisplayPilot.App.Tests;

[TestClass]
public class DiagnosticsTests
{
    [TestMethod]
    public void CorruptOptionalUiSettingsDoNotPreventStartup()
    {
        string path = Path.Combine(Path.GetTempPath(), "displaypilot-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, "{ malformed json");
            var settings = new UiSettingsStore(path).Load();
            Assert.IsFalse(settings.StartWithWindows);
            Assert.IsTrue(File.Exists(path)); // Preserve the original for diagnosis.
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void PruneRemovesOnlyOldJsonLogs()
    {
        string root = Path.Combine(Path.GetTempPath(), "displaypilot-logs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string oldLog = Path.Combine(root, "2026-01-01.jsonl");
            string freshLog = Path.Combine(root, "2026-11-28.jsonl");
            string other = Path.Combine(root, "keep.txt");
            File.WriteAllText(oldLog, "{}"); File.WriteAllText(freshLog, "{}"); File.WriteAllText(other, "x");
            File.SetLastWriteTimeUtc(oldLog, DateTime.UtcNow.AddDays(-45));
            File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddDays(-45));

            LocalEventLog.Prune(root, 30);

            Assert.IsFalse(File.Exists(oldLog));
            Assert.IsTrue(File.Exists(freshLog));
            Assert.IsTrue(File.Exists(other)); // Yalnız .jsonl günlükleri silinir.
        }
        finally
        {
            string safePrefix = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "displaypilot-logs-");
            if (!Path.GetFullPath(root).StartsWith(safePrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Test cleanup path escaped its designated temporary directory.");
            Directory.Delete(root, recursive: true);
        }
    }
}
