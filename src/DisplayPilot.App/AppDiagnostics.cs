using System.IO;
using System.Text.Json;

namespace DisplayPilot.App;

/// <summary>
/// Hataları ve önemli olayları yalnızca bu bilgisayarda, kullanıcı klasöründe günlük dosyalarına yazar.
/// Hiçbir şey ağa gönderilmez. Günlük yazma hiçbir zaman ekran geri almayı kesmez.
/// </summary>
internal static class LocalEventLog
{
    private static readonly object Gate = new();
    // Testler günlüğü kullanıcının gerçek klasörüne yazmasın diye DISPLAYPILOT_LOG_DIR ile yönlendirilebilir.
    private static readonly string DirectoryPath =
        Environment.GetEnvironmentVariable("DISPLAYPILOT_LOG_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DisplayPilot", "logs");

    internal static string Folder => DirectoryPath;

    internal static void Write(string kind, string message)
    {
        try
        {
            var record = new { atUtc = DateTimeOffset.UtcNow, kind, message };
            lock (Gate)
            {
                Directory.CreateDirectory(DirectoryPath);
                string path = Path.Combine(DirectoryPath, DateTime.UtcNow.ToString("yyyy-MM-dd") + ".jsonl");
                File.AppendAllText(path, JsonSerializer.Serialize(record) + Environment.NewLine);
            }
        }
        catch { /* Logging cannot interrupt display recovery. */ }
    }

    /// <summary>Eski günlük dosyalarını siler; günlük klasörü sınırsız büyümesin.</summary>
    internal static void PruneOld(int keepDays = 30) => Prune(DirectoryPath, keepDays);

    internal static void Prune(string directory, int keepDays)
    {
        try
        {
            if (!Directory.Exists(directory)) return;
            var cutoff = DateTime.UtcNow.AddDays(-keepDays);
            foreach (string file in Directory.EnumerateFiles(directory, "*.jsonl"))
                if (File.GetLastWriteTimeUtc(file) < cutoff) File.Delete(file);
        }
        catch { /* Temizlik başarısız olursa sessizce geç. */ }
    }
}
