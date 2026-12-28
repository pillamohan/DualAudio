using System;
using System.Runtime.InteropServices;

namespace DualAudio.Audio
{
    // Windows SDK interface prefixes, in vtable order. HRESULTs become exceptions.
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class Enumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDevices
    {
        void EnumAudioEndpoints(int flow, int mask, out ICollection result);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)]string id, out IDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICollection
    {
        void GetCount(out int count);
        void Item(int index, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDevice
    {
        void Activate(ref Guid iid, int cls, IntPtr settings, [MarshalAs(UnmanagedType.IUnknown)]out object result);
        void OpenPropertyStore(int access, out IProperties props);
        void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
        void GetState(out int state);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Key { internal Guid Group; internal int Index; }
    [StructLayout(LayoutKind.Explicit, Size=24)]
    internal struct Variant
    {
        [FieldOffset(0)] internal ushort Type;
        [FieldOffset(8)] internal IntPtr Pointer;
        [FieldOffset(8)] internal int Number;
    }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IProperties
    {
        void Count(out int count);
        void At(int i, out Key key);
        void GetValue(ref Key key, out Variant value);
    }
    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ITopology
    {
        void Count(out int count);
        void GetConnector(int i, out IConnector connector);
    }
    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IConnector
    {
        void Type(out int type);
        void DataFlow(out int flow);
        void ConnectTo(IConnector other);
        void Disconnect();
        void IsConnected(out int connected);
        void GetConnectedTo(out IConnector other);
        void GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)]out string id);
        void GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)]out string id);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IVolume
    {
        void Register(IntPtr callback);
        void Unregister(IntPtr callback);
        void Count(out int count);
        void SetDb(float db, ref Guid context);
        void SetScalar(float level, ref Guid context);
        void GetDb(out float db);
        void GetScalar(out float level);
    }
    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IClient
    {
        void Initialize(int mode, uint flags, long duration, long period, IntPtr format, IntPtr session);
        void GetBufferSize(out int frames);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out int frames);
        [PreserveSig] int IsFormatSupported(int mode, IntPtr wave, out IntPtr closest);
        void GetMixFormat(out IntPtr wave);
        void GetDevicePeriod(out long normal, out long minimum);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr handle);
        void GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)]out object service);
    }
    [ComImport, Guid("CD63314F-3FBA-4A1B-812C-EF96358728E7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IClock
    {
        void GetFrequency(out long frequency);
        [PreserveSig] int GetPosition(out long position, out long qpc);
        void GetCharacteristics(out int characteristics);
    }
    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IRender
    {
        void GetBuffer(int frames, out IntPtr data);
        void ReleaseBuffer(int frames, int flags);
    }
    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICapture
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long pos, out long qpc);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }

    internal static class Com
    {
        [DllImport("ole32.dll")] internal static extern int PropVariantClear(ref Variant value);
        internal static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        }
        internal static T Activate<T>(IDevice device)
        {
            Guid id = typeof(T).GUID;
            object result;
            device.Activate(ref id, 23, IntPtr.Zero, out result);
            return (T)result;
        }
        internal static T Open<T>(string endpoint)
        {
            var devices = (IDevices)new Enumerator();
            IDevice device = null;
            try
            {
                devices.GetDevice(endpoint, out device);
                return Activate<T>(device);
            }
            finally { Release(device); Release(devices); }
        }
        internal static T Service<T>(IClient client)
        {
            object result;
            Guid id = typeof(T).GUID;
            client.GetService(ref id, out result);
            return (T)result;
        }
    }
}