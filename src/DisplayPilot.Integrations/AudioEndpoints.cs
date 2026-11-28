using System.Runtime.InteropServices;

namespace DisplayPilot.Integrations;

public enum AudioRole { Console = 0, Multimedia = 1 }
public sealed record AudioEndpoint(string Id, string Name);

public interface IAudioEndpoints
{
    IReadOnlyList<AudioEndpoint> ActiveOutputs();
    string? GetDefault(AudioRole role);
    void SetDefault(string endpointId, AudioRole role);
}

/// <summary>Core Audio enumeration and per-user default render endpoint switching.</summary>
public sealed class WindowsAudioEndpoints : IAudioEndpoints
{
    private const int Render = 0;
    private const uint Active = 1;
    private const uint Read = 0;
    private static readonly PropertyKey FriendlyName = new(
        new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);

    public IReadOnlyList<AudioEndpoint> ActiveOutputs()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        try
        {
            enumerator.EnumAudioEndpoints(Render, Active, out var devices);
            try
            {
                devices.GetCount(out uint count);
                var result = new List<AudioEndpoint>((int)count);
                for (uint i = 0; i < count; i++)
                {
                    devices.Item(i, out var device);
                    try { result.Add(new AudioEndpoint(GetId(device), GetName(device))); }
                    finally { Marshal.ReleaseComObject(device); }
                }
                return result;
            }
            finally { Marshal.ReleaseComObject(devices); }
        }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    public string? GetDefault(AudioRole role)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        try
        {
            try
            {
                enumerator.GetDefaultAudioEndpoint(Render, (int)role, out var device);
                try { return GetId(device); }
                finally { Marshal.ReleaseComObject(device); }
            }
            catch (COMException ex) when ((uint)ex.HResult == 0x80070490)
            {
                return null; // No active default output.
            }
        }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    public void SetDefault(string endpointId, AudioRole role)
    {
        if (string.IsNullOrWhiteSpace(endpointId)) throw new ArgumentException("Ses aygıtı kimliği boş.", nameof(endpointId));
        var policy = (IPolicyConfig)new PolicyConfigClientCom();
        try { Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(endpointId, (int)role)); }
        finally { Marshal.ReleaseComObject(policy); }
    }

    private static string GetId(IMMDevice device)
    {
        device.GetId(out nint pointer);
        try { return Marshal.PtrToStringUni(pointer) ?? throw new InvalidOperationException("Ses aygıtı kimliği okunamadı."); }
        finally { Marshal.FreeCoTaskMem(pointer); }
    }

    private static string GetName(IMMDevice device)
    {
        device.OpenPropertyStore(Read, out var store);
        try
        {
            var key = FriendlyName;
            store.GetValue(ref key, out var value);
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) ?? "(adsız)" : "(adsız)"; }
            finally { PropVariantClear(ref value); }
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(Guid format, uint id)
    {
        public Guid Format = format;
        public uint Id = id;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public nint Pointer;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorCom;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int dataFlow, uint stateMask, out IMMDeviceCollection devices);
        void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        void RegisterEndpointNotificationCallback(nint callback);
        void UnregisterEndpointNotificationCallback(nint callback);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid iid, uint clsctx, nint activationParams, out nint interfacePointer);
        void OpenPropertyStore(uint access, out IPropertyStore store);
        void GetId(out nint id);
        void GetState(out uint state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }

    // IPolicyConfig is a Windows internal COM interface. Keep its vtable order exact.
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClientCom;

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(nint name, nint format);
        [PreserveSig] int GetDeviceFormat(nint name, int useDefault, nint format);
        [PreserveSig] int ResetDeviceFormat(nint name);
        [PreserveSig] int SetDeviceFormat(nint name, nint endpoint, nint mix);
        [PreserveSig] int GetProcessingPeriod(nint name, int useDefault, nint defaultPeriod, nint minimumPeriod);
        [PreserveSig] int SetProcessingPeriod(nint name, nint period);
        [PreserveSig] int GetShareMode(nint name, nint mode);
        [PreserveSig] int SetShareMode(nint name, nint mode);
        [PreserveSig] int GetPropertyValue(nint name, int fxStore, nint key, nint value);
        [PreserveSig] int SetPropertyValue(nint name, int fxStore, nint key, nint value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string endpointId, int role);
        [PreserveSig] int SetEndpointVisibility(nint name, int visible);
    }
}
