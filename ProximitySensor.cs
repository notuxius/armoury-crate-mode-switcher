using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

internal sealed class ProximitySensor {
    const byte ToggleSettings = 0xFC, NeoSettings = 0xED;
    const uint SensorBit = 0x0400;
    static readonly string[] Sensitivities = { "Low", "Middle", "High" };
    static readonly string[] Distances = { "60 cm", "90 cm", "120 cm" };
    readonly string path, device;
    readonly IntPtr monitor;
    readonly uint toggleMask;
    readonly bool pg34;
    internal bool Neo { get { return toggleMask == 0; } }
    internal string[] Choices { get; private set; }

    // The same vendor code can control unrelated features on other displays.
    // Match the complete EDID ID and check the live VCP reply before any write.
    internal static ProximitySensor Identify(string path, string device, IntPtr monitor) {
        const string prefix = @"\\?\DISPLAY#";
        if (path == null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            path.Length <= prefix.Length + 7 || path[prefix.Length + 7] != '#') return null;
        switch (path.Substring(prefix.Length, 7).ToUpperInvariant()) {
            case "AUS342A": return new ProximitySensor(path, device, monitor, 0x849F, true); // PG34WCDM
            case "AUS3920": return new ProximitySensor(path, device, monitor, 0x849F); // PG39WCDM MCM103
            case "AUS32F2": return new ProximitySensor(path, device, monitor, 0x0C9F); // PG32UCDM
            case "AUS27F5": // PG27UCDM
            case "AUSAA08": // PG32UCDMR
            case "AUS27F6": // XG27UCDMG
            case "AUS274C": // XG27AQDPG
                return new ProximitySensor(path, device, monitor, 0);
            default: return null;
        }
    }

    ProximitySensor(string path, string device, IntPtr monitor, uint toggleMask, bool pg34 = false) {
        this.path = path;
        this.device = device;
        this.monitor = monitor;
        this.toggleMask = toggleMask;
        this.pg34 = pg34;
    }

    string Preference { get { return Neo ? "ProximityDistance" : "ProximitySensitivity"; } }

    internal string Selection {
        get {
            if (Choices == null) return Neo ? null : "High";
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Program.StateKey)) {
                string saved = key == null ? null : key.GetValue(Preference) as string;
                return Array.IndexOf(Choices, saved) >= 0 ? saved : Choices[1];
            }
        }
        set {
            if (Array.IndexOf(Choices, value) < 0) throw new ArgumentOutOfRangeException("value");
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Program.StateKey))
                key.SetValue(Preference, value);
        }
    }

    internal string OnAction {
        get {
            string label = Selection;
            return "Turn on proximity sensor" + (label == null ? "" : " (" + label + ")");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo {
        public int Size;
        public Rectangle Monitor, WorkArea;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Path;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PhysicalMonitor {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }

    delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice display, uint flags);
    [DllImport("dxva2.dll")]
    static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2.dll")]
    static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, out PhysicalMonitor physical);
    [DllImport("dxva2.dll")]
    static extern bool DestroyPhysicalMonitor(IntPtr monitor);
    [DllImport("dxva2.dll")]
    static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, IntPtr type, out uint value, out uint max);
    [DllImport("dxva2.dll")]
    static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);

    internal static ProximitySensor Find() {
        ProximitySensor found = null;
        bool complete = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr handle, IntPtr dc, IntPtr rect, IntPtr data) {
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(handle, ref info)) return false;
            var display = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
            // Request the device interface path. Inactive panels can precede the active one.
            for (uint i = 0; EnumDisplayDevices(info.Device, i, ref display, 1); i++) {
                if ((display.Flags & 1) == 0) continue;
                var candidate = Identify(display.Path, info.Device, handle);
                if (candidate == null) continue;
                if (found != null) return false; // A single menu action must have one target.
                found = candidate;
            }
            return true;
        }, IntPtr.Zero);
        return complete ? found : null;
    }

    internal bool? Decode(uint flags, uint mask) {
        if (Neo) {
            // Neo packs the screen-off delay (minutes) and distance in one word.
            uint delay = flags >> 8, distance = flags & 255;
            if (mask != 0xFFFF || delay > 15 || delay % 5 != 0 ||
                (distance > 3 && distance != 255)) return null;
            return distance != 0;
        }
        if (mask != toggleMask || (flags & ~mask) != 0) return null;
        return (flags & SensorBit) != 0;
    }

    internal uint WithSensor(uint flags, byte level) {
        if (level > 3) throw new ArgumentOutOfRangeException("level");
        if (Neo) return (flags & 0xFF00) | level;
        return level == 0 ? flags & ~SensorBit : flags | SensorBit;
    }

    // Both protocols number their presets from longest range (1) to shortest (3).
    internal byte Level(string selection) {
        if (Choices == null) return 1;
        int index = Array.IndexOf(Choices, selection);
        return index < 0 ? (byte)2 : (byte)(3 - index);
    }

    internal bool IsActive() {
        var active = Find();
        return active != null && active.path == path && active.device == device && active.monitor == monitor;
    }

    internal bool? ReadOrSet(bool? requested) {
        uint count;
        PhysicalMonitor physical;
        if (!IsActive() ||
            !GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out count) || count != 1 ||
            !GetPhysicalMonitorsFromHMONITOR(monitor, 1, out physical)) return null;
        try {
            byte code = Neo ? NeoSettings : ToggleSettings;
            uint flags, mask;
            if (!GetVCPFeatureAndVCPFeatureReply(physical.Handle, code, IntPtr.Zero, out flags, out mask)) return null;
            bool? current = Decode(flags, mask);
            if (!current.HasValue || current == requested) return current;
            if (!requested.HasValue) {
                if (Neo) Choices = Distances;
                else if (pg34 && Pg34Ddc.Access(device, 0)) Choices = Sensitivities;
                return current;
            }

            byte level = requested.Value ? Level(Selection) : (byte)0;
            uint next = WithSensor(flags, level);
            // The shared switch alone always turns the PG34WCDM on at High.
            bool sent = pg34 && level > 1 ? Pg34Ddc.Access(device, level) :
                SetVCPFeature(physical.Handle, code, next);
            if (!sent || !GetVCPFeatureAndVCPFeatureReply(physical.Handle, code, IntPtr.Zero, out flags, out mask) ||
                flags != next) return null;
            return Decode(flags, mask);
        } finally { DestroyPhysicalMonitor(physical.Handle); }
    }
}

// DXVA2 only exposes VCP reads and writes. MCM108 needs a vendor DDC/CI
// packet for a specific sensitivity. Use the existing NVIDIA display driver
// only when it can address the same Windows display and read its firmware ID.
internal static class Pg34Ddc {
    [StructLayout(LayoutKind.Sequential)]
    struct I2cInfo {
        internal uint Version, DisplayMask;
        internal byte IsDdc, Address;
        internal IntPtr Register;
        internal uint RegisterSize;
        internal IntPtr Data;
        internal uint Size, Speed, SpeedKHz;
        internal byte Port;
        internal uint HasPort;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr Query(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int DriverCall();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int GetDisplayId(string name, out uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int GetOutput(uint id, out IntPtr gpu, out uint output);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int Transfer(IntPtr gpu, ref I2cInfo info);

    static T Function<T>(uint id) where T : class {
        IntPtr address = Query(id);
        return address == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
    }

    static bool Send(Transfer transfer, IntPtr gpu, uint output, byte[] buffer) {
        var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try {
            var info = new I2cInfo {
                Version = (3u << 16) | (uint)Marshal.SizeOf(typeof(I2cInfo)),
                DisplayMask = output, IsDdc = 1, Address = 0x6E,
                Data = pin.AddrOfPinnedObject(), Size = (uint)buffer.Length, Speed = 0xFFFF
            };
            return transfer(gpu, ref info) == 0;
        } finally { pin.Free(); }
    }

    internal static byte[] Command(byte level) {
        if (level < 1 || level > 3) throw new ArgumentOutOfRangeException("level");
        byte[] packet = { 0x51, 0x86, 0xC0, 0x63, 0, 0x6F, 1, level, 0x6E };
        for (int i = 0; i < packet.Length - 1; i++) packet[packet.Length - 1] ^= packet[i];
        return packet;
    }

    // Level zero probes only. Require an exact reply including the DDC checksum.
    internal static bool Access(string device, byte level) {
        try {
            var init = Function<DriverCall>(0x0150E828);
            var unload = Function<DriverCall>(0xD22BDD7E);
            if (init == null || unload == null || init() != 0) return false;
            try {
                var displayId = Function<GetDisplayId>(0xAE457190);
                var getOutput = Function<GetOutput>(0x112BA1A5);
                var write = Function<Transfer>(0xE812EB07);
                var read = Function<Transfer>(0x2FDE12C5);
                uint id, output;
                IntPtr gpu;
                if (displayId == null || getOutput == null || write == null || read == null ||
                    displayId(device, out id) != 0 || getOutput(id, out gpu, out output) != 0 ||
                    output == 0 || (output & (output - 1)) != 0) return false;
                Func<byte[], byte[], bool> exchange = (request, expected) => {
                    if (!Send(write, gpu, output, request)) return false;
                    Thread.Sleep(90);
                    var reply = new byte[expected.Length];
                    return Send(read, gpu, output, reply) && System.Linq.Enumerable.SequenceEqual(reply, expected);
                };
                if (!exchange(new byte[] { 0x51, 0x82, 1, 0xFF, 0x43 },
                    new byte[] { 0x6E, 0x88, 2, 0, 0xFF, 0, 0, 108, 0, 0x20, 7 })) return false;
                if (level == 0) return true;
                Thread.Sleep(70);
                return exchange(Command(level), new byte[] { 0x6E, 0x86, 0xC0, 0x63, 0, 0x6F, 1, 0xE0, 0x95 });
            } finally { unload(); }
        } catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
        catch (BadImageFormatException) { return false; }
    }
}
