using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace DualAudio.Audio
{
    internal sealed class Endpoint
    {
        internal string Id, Name, Kind, Bus, Container;
        internal int State;
        internal bool Default;
        internal bool Active { get { return State == 1; } }
        internal string Status { get { return Active ? "Connected" : State == 2 ? "Disabled" : "Disconnected"; } }
        internal string Details { get { return Bus + "  ·  " + Kind + (Default ? "  ·  Default" : ""); } }
        public override string ToString() { return Name + "  |  " + Details + "  |  " + Status; }

        internal bool Same(Endpoint other)
        {
            if (other == null) return false;
            return Id == other.Id || (Bus == "Bluetooth" && other.Bus == Bus &&
                !String.IsNullOrEmpty(Container) && Container != Guid.Empty.ToString() &&
                Container != "00000000-0000-0000-ffff-ffffffffffff" && Container == other.Container);
        }
    }

    internal static class Devices
    {
        static string Value(IProperties props, string group, int index)
        {
            var key = new Key { Group = new Guid(group), Index = index };
            Variant value;
            props.GetValue(ref key, out value);
            try
            {
                if (value.Type == 31) return Marshal.PtrToStringUni(value.Pointer) ?? "";
                if (value.Type == 19 || value.Type == 3) return value.Number.ToString();
                if (value.Type == 72) return Marshal.PtrToStructure(value.Pointer, typeof(Guid)).ToString();
                return "";
            }
            finally { Com.PropVariantClear(ref value); }
        }

        static string Adapter(IDevice device)
        {
            ITopology topology = null;
            IConnector connector = null;
            try
            {
                topology = Com.Activate<ITopology>(device);
                topology.GetConnector(0, out connector);
                string path;
                connector.GetDeviceIdConnectedTo(out path);
                return path;
            }
            catch (COMException) { return ""; }
            catch (InvalidCastException) { return ""; }
            finally { Com.Release(connector); Com.Release(topology); }
        }

        static Endpoint Describe(IDevice device, string primary)
        {
            var item = new Endpoint();
            device.GetId(out item.Id);
            device.GetState(out item.State);
            item.Default = primary == item.Id;
            IProperties props;
            device.OpenPropertyStore(0, out props);
            try
            {
                item.Name = Value(props, "A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
                var adapter = Value(props, "026E516E-B814-414B-83CD-856D6FEF4822", 2);
                if (String.IsNullOrWhiteSpace(item.Name)) item.Name = String.IsNullOrEmpty(adapter) ? item.Id : adapter;
                item.Container = Value(props, "8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C", 2);
                var form = Value(props, "1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E", 0);
                item.Kind = form == "1" ? "Speakers" : form == "3" ? "Headphones" :
                    form == "5" ? "Headset" : form == "2" ? "Line out" :
                    form == "8" ? "Display" : form == "7" ? "Digital" : "Audio";
                var info = (Adapter(device) + " " + adapter + " " + item.Name).ToLowerInvariant();
                if (info.Contains("buds") || info.Contains("airpod")) item.Kind = "Earbuds";
                if (info.Contains("bth") || info.Contains("bluetooth") || info.Contains("a2dp") ||
                    info.Contains("hands-free") || item.Kind == "Earbuds") item.Bus = "Bluetooth";
                else if (info.Contains("usb")) item.Bus = "USB";
                else if (form == "8" || info.Contains("hdmi")) item.Bus = "HDMI / DisplayPort";
                else if (info.Contains("root#") || info.Contains("virtual")) item.Bus = "Software";
                else if (form == "3" || form == "5" || form == "2") item.Bus = "Wired";
                else if (info.Contains("hdaudio") || info.Contains("intelaudio") || info.Contains("realtek")) item.Bus = "Internal";
                else item.Bus = "Other";
                return item;
            }
            finally { Com.Release(props); }
        }

        internal static Endpoint[] Scan()
        {
            var devices = (IDevices)new Enumerator();
            ICollection collection = null;
            IDevice primary = null;
            var items = new List<Endpoint>();
            try
            {
                string primaryId = "";
                try { devices.GetDefaultAudioEndpoint(0, 1, out primary); primary.GetId(out primaryId); }
                catch (COMException) { }
                devices.EnumAudioEndpoints(0, 15, out collection);
                int count;
                collection.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IDevice device = null;
                    try
                    {
                        collection.Item(i, out device);
                        items.Add(Describe(device, primaryId));
                    }
                    catch (COMException) { }
                    finally { Com.Release(device); }
                }
            }
            finally { Com.Release(primary); Com.Release(collection); Com.Release(devices); }
            return items.OrderByDescending(x => x.Active).ThenByDescending(x => x.Bus == "Bluetooth")
                .ThenByDescending(x => x.Default).ThenBy(x => x.Name).ToArray();
        }

        internal static int Master(string id, int? change)
        {
            var volume = Com.Open<IVolume>(id);
            try
            {
                var context = Guid.Empty;
                if (change.HasValue) volume.SetScalar(Math.Max(0, Math.Min(100, change.Value)) / 100f, ref context);
                float level;
                volume.GetScalar(out level);
                return (int)Math.Round(level * 100);
            }
            finally { Com.Release(volume); }
        }
    }
}