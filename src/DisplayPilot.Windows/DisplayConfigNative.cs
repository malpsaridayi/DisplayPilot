using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DisplayPilot.Windows;

internal static class DisplayConfigNative
{
    internal const uint QDC_ALL_PATHS = 0x1, QDC_ONLY_ACTIVE_PATHS = 0x2,
        QDC_DATABASE_CURRENT = 0x4,
        QDC_VIRTUAL_MODE_AWARE = 0x10, QDC_VIRTUAL_REFRESH_RATE_AWARE = 0x40;
    internal const uint PATH_ACTIVE = 0x1, PATH_SUPPORT_VIRTUAL_MODE = 0x8;
    internal const uint GET_SOURCE_NAME = 1, GET_TARGET_NAME = 2;
    internal const uint SDC_TOPOLOGY_SUPPLIED = 0x10, SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x20,
        SDC_VALIDATE = 0x40, SDC_APPLY = 0x80, SDC_SAVE_TO_DATABASE = 0x200,
        SDC_VIRTUAL_MODE_AWARE = 0x8000,
        SDC_VIRTUAL_REFRESH_RATE_AWARE = 0x20000;
    internal const int ERROR_INSUFFICIENT_BUFFER = 122;

    [StructLayout(LayoutKind.Sequential)] internal struct Luid { public uint LowPart; public int HighPart; }
    [StructLayout(LayoutKind.Sequential)] internal struct Rational { public uint Numerator, Denominator; }
    [StructLayout(LayoutKind.Sequential)] internal struct SourceInfo
    {
        public Luid AdapterId;
        public uint Id, ModeIndex, StatusFlags;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct TargetInfo
    {
        public Luid AdapterId;
        public uint Id, ModeIndex, OutputTechnology, Rotation, Scaling;
        public Rational RefreshRate;
        public uint ScanLineOrdering;
        public int TargetAvailable; // BOOL
        public uint StatusFlags;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct PathInfo
    {
        public SourceInfo SourceInfo;
        public TargetInfo TargetInfo;
        public uint Flags;
    }
    // Every byte of DISPLAYCONFIG_MODE_INFO's 48-byte union has a mapped field.
    [StructLayout(LayoutKind.Explicit, Size = 64)] internal struct ModeInfo
    {
        [FieldOffset(0)] public uint InfoType;
        [FieldOffset(4)] public uint Id;
        [FieldOffset(8)] public Luid AdapterId;
        [FieldOffset(16)] public uint SourceWidth;
        [FieldOffset(20)] public uint SourceHeight;
        [FieldOffset(24)] public uint PixelFormat;
        [FieldOffset(28)] public int SourceX;
        [FieldOffset(32)] public int SourceY;
        [FieldOffset(16)] public ulong TargetPixelRate;
        [FieldOffset(24)] public Rational HorizontalSync;
        [FieldOffset(32)] public Rational VerticalSync;
        [FieldOffset(40)] public uint TargetActiveWidth;
        [FieldOffset(44)] public uint TargetActiveHeight;
        [FieldOffset(48)] public uint TargetTotalWidth;
        [FieldOffset(52)] public uint TargetTotalHeight;
        [FieldOffset(56)] public uint AdditionalSignalInfo;
        [FieldOffset(60)] public uint TargetScanLineOrdering;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct DeviceInfoHeader
    {
        public uint Type, Size;
        public Luid AdapterId;
        public uint Id;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct TargetDeviceName
    {
        public DeviceInfoHeader Header;
        public uint Flags, OutputTechnology;
        public ushort EdidManufactureId, EdidProductCodeId;
        public uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string MonitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string MonitorDevicePath;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] internal struct SourceDeviceName
    {
        public DeviceInfoHeader Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string ViewGdiDeviceName;
    }

    internal static void VerifyLayout()
    {
        if (Marshal.SizeOf<SourceInfo>() != 20 || Marshal.SizeOf<TargetInfo>() != 48 ||
            Marshal.SizeOf<PathInfo>() != 72 || Marshal.SizeOf<ModeInfo>() != 64 ||
            Marshal.SizeOf<TargetDeviceName>() != 420 || Marshal.SizeOf<SourceDeviceName>() != 84 ||
            Marshal.OffsetOf<ModeInfo>(nameof(ModeInfo.VerticalSync)).ToInt32() != 32 ||
            Marshal.OffsetOf<ModeInfo>(nameof(ModeInfo.TargetScanLineOrdering)).ToInt32() != 60)
            throw new InvalidOperationException("DisplayConfig x64 struct layout mismatch.");
    }

    internal static (PathInfo[] Paths, ModeInfo[] Modes) Query(uint flags)
    {
        VerifyLayout();
        PathInfo[] paths = [];
        ModeInfo[] modes = [];
        uint pathCount = 0, modeCount = 0;
        int rc = ERROR_INSUFFICIENT_BUFFER;
        for (int attempt = 0; attempt < 5 && rc == ERROR_INSUFFICIENT_BUFFER; attempt++)
        {
            Check(GetDisplayConfigBufferSizes(flags, out pathCount, out modeCount));
            paths = new PathInfo[checked((int)pathCount)];
            modes = new ModeInfo[checked((int)modeCount)];
            rc = QueryDisplayConfig(flags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
        }
        Check(rc);
        return (paths.Take((int)pathCount).ToArray(), modes.Take((int)modeCount).ToArray());
    }

    internal static (PathInfo[] Paths, ModeInfo[] Modes, uint TopologyId) QueryDatabaseCurrent()
    {
        VerifyLayout();
        const uint flags = QDC_DATABASE_CURRENT | QDC_VIRTUAL_MODE_AWARE | QDC_VIRTUAL_REFRESH_RATE_AWARE;
        uint pathCount = 0, modeCount = 0, topologyId = 0;
        PathInfo[] paths = [];
        ModeInfo[] modes = [];
        int rc = ERROR_INSUFFICIENT_BUFFER;
        for (int attempt = 0; attempt < 5 && rc == ERROR_INSUFFICIENT_BUFFER; attempt++)
        {
            Check(GetDisplayConfigBufferSizes(flags, out pathCount, out modeCount));
            paths = new PathInfo[checked((int)pathCount)];
            modes = new ModeInfo[checked((int)modeCount)];
            rc = QueryDisplayConfigDatabase(flags, ref pathCount, paths, ref modeCount, modes, out topologyId);
        }
        Check(rc);
        return (paths.Take((int)pathCount).ToArray(), modes.Take((int)modeCount).ToArray(), topologyId);
    }

    internal static TargetDeviceName? TargetName(TargetInfo info)
    {
        var packet = new TargetDeviceName { Header = new()
        {
            Type = GET_TARGET_NAME, Size = (uint)Marshal.SizeOf<TargetDeviceName>(),
            AdapterId = info.AdapterId, Id = info.Id
        }};
        return DisplayConfigGetTargetDeviceInfo(ref packet) == 0 ? packet : null;
    }

    internal static string? SourceName(SourceInfo info)
    {
        var packet = new SourceDeviceName { Header = new()
        {
            Type = GET_SOURCE_NAME, Size = (uint)Marshal.SizeOf<SourceDeviceName>(),
            AdapterId = info.AdapterId, Id = info.Id
        }};
        return DisplayConfigGetSourceDeviceInfo(ref packet) == 0 ? Clean(packet.ViewGdiDeviceName) : null;
    }

    internal static void Check(int rc) { if (rc != 0) throw new Win32Exception(rc); }
    internal static string Adapter(Luid id) => $"{id.HighPart:X8}:{id.LowPart:X8}";
    internal static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value?.TrimEnd('\0')) ? null : value.TrimEnd('\0');

    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] PathInfo[] paths,
        ref uint modeCount, [Out] ModeInfo[] modes, IntPtr topologyId);
    [DllImport("user32.dll", EntryPoint = "QueryDisplayConfig")]
    private static extern int QueryDisplayConfigDatabase(uint flags, ref uint pathCount, [Out] PathInfo[] paths,
        ref uint modeCount, [Out] ModeInfo[] modes, out uint topologyId);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int DisplayConfigGetTargetDeviceInfo(ref TargetDeviceName packet);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int DisplayConfigGetSourceDeviceInfo(ref SourceDeviceName packet);
    [DllImport("user32.dll", EntryPoint = "SetDisplayConfig")]
    internal static extern int SetDisplayConfig(uint pathCount, [In] PathInfo[] paths, uint modeCount, [In] ModeInfo[]? modes, uint flags);
}
