using System.Diagnostics.Eventing.Reader;

namespace DisplayPilot.App;

internal enum WindowsStartKind { Unknown, Restart, PowerOn }

/// <summary>
/// Son Windows oturumunu bitiren isteği okur. Kernel-Boot/27 BootType tek başına
/// yeniden başlatma ile tam kapatmayı ayırt etmez; User32/1074 tipi ve temiz
/// EventLog/6006 kapanışı birlikte doğrulanır.
/// </summary>
internal static class WindowsStartDetector
{
    internal static WindowsStartKind Detect()
    {
        try
        {
            var boot = ReadNewest("*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27]]");
            var stop = ReadNewest("*[System[Provider[@Name='EventLog'] and EventID=6006]]");
            var request = ReadNewest("*[System[Provider[@Name='User32'] and EventID=1074]]", shutdownType: true);
            return Classify(boot.Time, stop.Time, request.Time, request.Type);
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or InvalidOperationException)
        {
            LocalEventLog.Write("boot-kind-read-error", ex.GetType().Name + ": " + ex.Message);
            return WindowsStartKind.Unknown;
        }
    }

    internal static WindowsStartKind Classify(DateTime? boot, DateTime? eventLogStopped,
        DateTime? requested, string? shutdownType)
    {
        if (boot is null || eventLogStopped is null || requested is null ||
            requested >= eventLogStopped || eventLogStopped >= boot)
            return WindowsStartKind.Unknown;

        string type = shutdownType?.Trim().ToLowerInvariant() ?? "";
        return type switch
        {
            "yeniden başlat" or "restart" or "neustart" or "redémarrer" or "reiniciar" => WindowsStartKind.Restart,
            "kapat" or "shutdown" or "power off" or "herunterfahren" or "arrêter" or "apagar" => WindowsStartKind.PowerOn,
            _ => WindowsStartKind.Unknown
        };
    }

    private static (DateTime? Time, string? Type) ReadNewest(string xpath, bool shutdownType = false)
    {
        var query = new EventLogQuery("System", PathType.LogName, xpath) { ReverseDirection = true };
        using var reader = new EventLogReader(query);
        using var record = reader.ReadEvent();
        if (record is null) return (null, null);
        string? type = shutdownType && record.Properties.Count > 4
            ? record.Properties[4].Value?.ToString() : null;
        return (record.TimeCreated, type);
    }
}
