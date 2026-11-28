using System.Diagnostics;
using DisplayPilot.Windows;

if (args.Length == 1 && args[0] == "--restore-last")
{
    try
    {
        LocalSessionGuard.Check();
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DisplayPilot");
        string previous = Path.Combine(root, "last-working.bin");
        string pointer = Path.Combine(root, "last-desktop-snapshot.txt");
        Exception? previousFailure = null;
        if (File.Exists(previous))
        {
            try
            {
                NativeRecoveryExecutor.Restore(NativeTopologySnapshotCodec.Read(previous));
                Console.WriteLine("Previous working topology restored and verified.");
                return 0;
            }
            catch (Exception ex) { previousFailure = ex; }
        }
        if (!File.Exists(pointer))
            throw new FileNotFoundException("No usable previous or Desktop snapshot was found.", pointer,
                previousFailure);
        string snapshotFile = File.ReadAllText(pointer).Trim();
        NativeRecoveryExecutor.Restore(NativeTopologySnapshotCodec.Read(snapshotFile));
        Console.WriteLine("Saved Desktop topology restored and verified.");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("Manual restore failed: " + ex);
        return 2;
    }
}

if (args.Length != 3 || args[0] != "--watch" || !int.TryParse(args[2], out int parentPid))
    return 1;

string directory = Path.GetFullPath(args[1]);
string snapshotPath = Path.Combine(directory, "snapshot.bin");
string readyPath = Path.Combine(directory, "ready.flag");
string armedPath = Path.Combine(directory, "armed.flag");
string appliedPath = Path.Combine(directory, "applied.flag");
string confirmedPath = Path.Combine(directory, "confirmed.flag");
string requestPath = Path.Combine(directory, "rollback.request");
string resultPath = Path.Combine(directory, "rollback.result");
string logPath = Path.Combine(directory, "watchdog.log");
void Log(string message) => File.AppendAllText(logPath, $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}");

try
{
    var snapshot = NativeTopologySnapshotCodec.Read(snapshotPath);
    Log($"Started. Snapshot has {snapshot.ActivePathCount} active paths.");
    File.WriteAllText(readyPath, "ready");
    DateTimeOffset? armedAt = null;
    DateTimeOffset? appliedAt = null;
    while (true)
    {
        if (File.Exists(confirmedPath))
        {
            Log("Verified commit received; exiting without rollback.");
            return 0;
        }
        if (File.Exists(armedPath))
        {
            armedAt ??= DateTimeOffset.UtcNow;
            if (File.Exists(appliedPath)) appliedAt ??= DateTimeOffset.UtcNow;
            bool parentAlive;
            try
            {
                using var parent = Process.GetProcessById(parentPid);
                parentAlive = !parent.HasExited;
            }
            catch (ArgumentException) { parentAlive = false; }
            catch (InvalidOperationException) { parentAlive = false; }
            bool expired = appliedAt is not null
                ? DateTimeOffset.UtcNow - appliedAt >= TimeSpan.FromSeconds(24)
                : DateTimeOffset.UtcNow - armedAt >= TimeSpan.FromSeconds(30);
            if (File.Exists(requestPath) || expired || !parentAlive)
            {
                Log($"Rollback triggered: request={File.Exists(requestPath)}, timeout={expired}, applied={appliedAt is not null}, parentAlive={parentAlive}.");
                try
                {
                    NativeRecoveryExecutor.Restore(snapshot);
                    File.WriteAllText(resultPath, "success");
                    Log("Rollback succeeded and active targets verified.");
                    return 0;
                }
                catch (Exception ex)
                {
                    File.WriteAllText(resultPath, "failed: " + ex);
                    Log("Rollback failed: " + ex);
                    return 2;
                }
            }
        }
        else
        {
            try
            {
                using var parent = Process.GetProcessById(parentPid);
                if (parent.HasExited) return 0;
            }
            catch (ArgumentException) { return 0; }
            catch (InvalidOperationException) { return 0; }
        }
        await Task.Delay(200);
    }
}
catch (Exception ex)
{
    try { Log("Watchdog initialization failed: " + ex); }
    catch { /* diagnostics best effort */ }
    return 3;
}
