using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using DisplayPilot.Core;
using N = DisplayPilot.Windows.DisplayConfigNative;

namespace DisplayPilot.Windows;

public sealed class SavedNativeTopology
{
    internal SavedNativeTopology(N.PathInfo[] paths, N.ModeInfo[] modes)
    {
        Paths = paths.ToArray();
        Modes = modes.ToArray();
        AssertRestorable();
    }
    internal N.PathInfo[] Paths { get; }
    internal N.ModeInfo[] Modes { get; }
    public int ActivePathCount => Paths.Length;
    internal IReadOnlySet<TargetKey> TargetKeys => Paths.Select(x => TargetKey.From(x.TargetInfo)).ToHashSet();

    public void AssertRestorable()
    {
        new TopologyCapture(DateTimeOffset.MinValue, Paths, Modes, [], [],
            new DisplaySnapshot(DateTimeOffset.MinValue, [])).AssertRestorable();
    }

    public static SavedNativeTopology FromCapture(TopologyCapture capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        capture.AssertRestorable();
        return new(capture.ActivePaths, capture.ActiveModes);
    }

    internal SavedNativeTopology RebaseAdapter(N.Luid currentAdapter)
    {
        var old = Paths[0].TargetInfo.AdapterId;
        bool IsOld(N.Luid value) => value.HighPart == old.HighPart && value.LowPart == old.LowPart;
        if (Paths.Any(p => !IsOld(p.SourceInfo.AdapterId) || !IsOld(p.TargetInfo.AdapterId)) ||
            Modes.Any(m => !IsOld(m.AdapterId)))
            throw new InvalidOperationException("Saved topology spans multiple adapters; automatic rebasing is unsafe.");
        var paths = Paths.ToArray();
        for (int i = 0; i < paths.Length; i++)
        {
            paths[i].SourceInfo.AdapterId = currentAdapter;
            paths[i].TargetInfo.AdapterId = currentAdapter;
        }
        var modes = Modes.ToArray();
        for (int i = 0; i < modes.Length; i++) modes[i].AdapterId = currentAdapter;
        return new SavedNativeTopology(paths, modes);
    }
}

public static class NativeTopologySnapshotCodec
{
    private const uint Magic = 0x44505331; // DPS1
    private const int HeaderLength = 16;
    private const int HashLength = 32;

    public static void Write(string path, SavedNativeTopology snapshot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(snapshot);
        snapshot.AssertRestorable();
        byte[] pathBytes = MemoryMarshal.AsBytes(snapshot.Paths.AsSpan()).ToArray();
        byte[] modeBytes = MemoryMarshal.AsBytes(snapshot.Modes.AsSpan()).ToArray();
        byte[] body = new byte[HeaderLength + pathBytes.Length + modeBytes.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(0, 4), Magic);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(4, 4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(8, 4), snapshot.Paths.Length);
        BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(12, 4), snapshot.Modes.Length);
        pathBytes.CopyTo(body, HeaderLength);
        modeBytes.CopyTo(body, HeaderLength + pathBytes.Length);
        byte[] hash = SHA256.HashData(body);
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null) Directory.CreateDirectory(directory);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.WriteThrough))
            {
                stream.Write(body);
                stream.Write(hash);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static SavedNativeTopology Read(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        if (file.Length < HeaderLength + HashLength) throw new InvalidDataException("Recovery snapshot is truncated.");
        ReadOnlySpan<byte> body = file.AsSpan(0, file.Length - HashLength);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(body), file.AsSpan(file.Length - HashLength)))
            throw new InvalidDataException("Recovery snapshot hash mismatch.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(body[..4]) != Magic ||
            BinaryPrimitives.ReadInt32LittleEndian(body.Slice(4, 4)) != 1)
            throw new InvalidDataException("Unknown recovery snapshot format.");
        int pathCount = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(8, 4));
        int modeCount = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(12, 4));
        if (pathCount is < 1 or > 256 || modeCount is < 1 or > 1024)
            throw new InvalidDataException("Recovery snapshot counts are invalid.");
        int pathBytes = checked(pathCount * Marshal.SizeOf<N.PathInfo>());
        int modeBytes = checked(modeCount * Marshal.SizeOf<N.ModeInfo>());
        if (body.Length != HeaderLength + pathBytes + modeBytes)
            throw new InvalidDataException("Recovery snapshot length mismatch.");
        var paths = MemoryMarshal.Cast<byte, N.PathInfo>(body.Slice(HeaderLength, pathBytes)).ToArray();
        var modes = MemoryMarshal.Cast<byte, N.ModeInfo>(body.Slice(HeaderLength + pathBytes, modeBytes)).ToArray();
        return new SavedNativeTopology(paths, modes);
    }
}
