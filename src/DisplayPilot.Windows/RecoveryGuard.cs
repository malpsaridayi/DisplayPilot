using System.Diagnostics;

namespace DisplayPilot.Windows;

internal sealed class RecoveryGuard : IDisposable
{
    private readonly Process _process;
    private readonly string _directory;
    private DateTimeOffset? _armedAt;
    private DateTimeOffset? _appliedAt;
    private RecoveryGuard(Process process, string directory)
    {
        _process = process;
        _directory = directory;
    }
    internal string SnapshotPath => Path.Combine(_directory, "snapshot.bin");
    internal bool IsAlive => !_process.HasExited;

    internal static async Task<RecoveryGuard> StartAsync(string recoveryExecutable, SavedNativeTopology snapshot,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(recoveryExecutable)) throw new FileNotFoundException("Independent recovery executable is missing.", recoveryExecutable);
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DisplayPilot", "recovery");
        string directory = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string snapshotPath = Path.Combine(directory, "snapshot.bin");
        NativeTopologySnapshotCodec.Write(snapshotPath, snapshot);
        // Decode and verify the durable file before a separate process is armed.
        _ = NativeTopologySnapshotCodec.Read(snapshotPath);
        var start = new ProcessStartInfo(recoveryExecutable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(recoveryExecutable)!
        };
        start.ArgumentList.Add("--watch");
        start.ArgumentList.Add(directory);
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        var process = Process.Start(start) ?? throw new InvalidOperationException("Recovery process did not start.");
        var guard = new RecoveryGuard(process, directory);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            while (!File.Exists(Path.Combine(directory, "ready.flag")))
            {
                if (process.HasExited) throw new InvalidOperationException("Recovery process exited before readiness.");
                await Task.Delay(100, timeout.Token);
            }
            return guard;
        }
        catch
        {
            if (!process.HasExited) process.Kill();
            guard.Dispose();
            throw;
        }
    }

    internal void Arm()
    {
        if (!IsAlive) throw new InvalidOperationException("Recovery process is not running.");
        _armedAt = DateTimeOffset.UtcNow;
        File.WriteAllText(Path.Combine(_directory, "armed.flag"), "armed");
    }

    internal void MarkApplied()
    {
        if (!IsAlive || _armedAt is null)
            throw new InvalidOperationException("Recovery process is not armed after display apply.");
        File.WriteAllText(Path.Combine(_directory, "applied.flag"), "applied");
        _appliedAt = DateTimeOffset.UtcNow;
    }

    internal void Confirm()
    {
        if (!IsAlive || _appliedAt is null ||
            DateTimeOffset.UtcNow - _appliedAt >= TimeSpan.FromSeconds(23) ||
            File.Exists(Path.Combine(_directory, "rollback.result")) ||
            File.Exists(Path.Combine(_directory, "rollback.request")))
            throw new InvalidOperationException("Recovery deadline or process state prevents confirmation.");
        File.WriteAllText(Path.Combine(_directory, "confirmed.flag"), "confirmed");
    }

    internal async Task<bool> RollbackAsync(SavedNativeTopology snapshot)
    {
        File.WriteAllText(Path.Combine(_directory, "rollback.request"), "rollback");
        string resultPath = Path.Combine(_directory, "rollback.result");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            while (!File.Exists(resultPath) && IsAlive)
                await Task.Delay(100, timeout.Token);
            if (File.Exists(resultPath) && File.ReadAllText(resultPath).StartsWith("success", StringComparison.Ordinal))
                return true;
        }
        catch (OperationCanceledException) { /* fallback below */ }
        // If the independent process failed, attempt the same verified restore in this process.
        NativeRecoveryExecutor.Restore(snapshot);
        return true;
    }

    public void Dispose()
    {
        if (_armedAt is null && !_process.HasExited) _process.Kill();
        _process.Dispose();
    }
}
