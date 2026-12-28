using System;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text.RegularExpressions;

[ComImport, Guid("a95664d2-9614-4f35-a746-de8db63617e6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Devices
{
    void ListAll();
    void Default(int flow, int role, out Endpoint endpoint);
    void Get([MarshalAs(UnmanagedType.LPWStr)] string id, out Endpoint dev);
}
[ComImport, Guid("d666063f-1587-4e43-81f1-b948e807363f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Endpoint
{
    void Activate(ref Guid guid, uint ctx, IntPtr args, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    void Store();
    void Id([MarshalAs(UnmanagedType.LPWStr)] out string value);
    void State(out uint value);
}
[ComImport, Guid("2a07407e-6497-4a18-9787-32f79bd0d98f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Topology
{
    void Count();
    void Port(uint index, out Port port);
}
[ComImport, Guid("9c2c4058-23f5-41de-877a-df3af236a09e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Port
{
    void Type();
    void Flow();
    void Connect();
    void Disconnect();
    void Status();
    void Other();
    void OtherId();
    void Filter([MarshalAs(UnmanagedType.LPWStr)] out string id);
}
[StructLayout(LayoutKind.Sequential)]
struct Request
{
    public Guid set;
    public uint id, flags;
}
[ComImport, Guid("28f54685-06fd-11d2-b27a-00a0c9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Control
{
    [PreserveSig]
    int Property(ref Request request, uint size, IntPtr data, uint length, out uint bytes);
}
class Pods
{
    public string id, name, hfp;
    public ulong address;
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DeviceInfo
    {
        public uint size;
        public ulong address;
        public uint category;
        public int connected, remembered, authenticated;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] times;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)]
        public string name;
    }
    [DllImport("bthprops.cpl")]
    static extern uint BluetoothGetDeviceInfo(IntPtr radio, ref DeviceInfo info);
    public bool Linked()
    {
        var info =
            new DeviceInfo { size = (uint)Marshal.SizeOf(typeof(DeviceInfo)), address = address, times = new byte[32] };
        return address != 0 && BluetoothGetDeviceInfo(IntPtr.Zero, ref info) == 0 && info.connected != 0;
    }
    public bool Active()
    {
        return Run(0) == 1 || (!String.IsNullOrEmpty(hfp) && new Pods { id = hfp }.Run(0) == 1);
    }

    public int Connect()
    {
        int code = Run(2);
        if (!String.IsNullOrEmpty(hfp) && hfp.StartsWith("{0.0.0."))
        {
            var mic = new Pods { id = hfp };
            mic.Run(2);
        }
        return code;
    }
    public int model;
    public bool Max
    {
        get {
            return model == 0x0a || model == 0x1f || model == 0x2d;
        }
    }
    public static string Art(int code, string title)
    {
        switch (code)
        {
        case 0x02:
        case 0x0f:
            return "pods12";
        case 0x13:
            return "pods3";
        case 0x19:
        case 0x1b:
            return "pods4";
        case 0x36:
            return "pods5";
        case 0x0e:
            return "pro1";
        case 0x14:
        case 0x24:
            return "pro2";
        case 0x27:
            return "pro";
        case 0x0a:
        case 0x1f:
            return "max1";
        case 0x2d:
            return "max2";
        }
        return null;
    }
    public static List<Pods> Find()
    {
        var list = new List<Pods>();
        var related = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using (var root = Registry.LocalMachine.OpenSubKey(
                   @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render")) foreach (string key in root
                                                                                                      .GetSubKeyNames())
        {
            using (var p = root.OpenSubKey(key + @"\Properties"))
            {
                if (p == null)
                    continue;
                string prefix = "{b3f8fa53-0004-438e-9003-51a46e139bfc},";
                string path = p.GetValue(prefix + "2", "").ToString(), title = p.GetValue(prefix + "6", "").ToString();
                if (path.Contains("BTHHFENUM"))
                    related[p.GetValue(prefix + "41", "").ToString()] = "{0.0.0.00000000}." + key;
                var match = Regex.Match(path, @"(?i)BTHENUM\\\{0000110B-.*VID&0001004C_PID&20([0-9A-F]{2})");
                if (!match.Success || Art(Convert.ToInt32(match.Groups[1].Value, 16), title) == null)
                    continue;
                var d = new Pods { hfp = p.GetValue(prefix + "41", "").ToString(), id = "{0.0.0.00000000}." + key,
                                   name = Regex.Replace(title, @"\s*-\s*Find My$", ""),
                                   model = Convert.ToInt32(match.Groups[1].Value, 16) };
                var addr = Regex.Match(path, @"(?i)&([A-F0-9]{12})_C");
                if (addr.Success)
                    d.address = Convert.ToUInt64(addr.Groups[1].Value, 16);
                if (d.Run(0) >= 0)
                    list.Add(d);
            }
        }
        foreach (var d in list)
            if (related.ContainsKey(d.id))
                d.hfp = related[d.id];
        return list;
    }
    public int Run(int mode)
    {
        var objects = new List<object>();
        try
        {
            var e = (Devices)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("bcde0395-e52f-467c-8e3d-c4579291692e")));
            objects.Add(e);
            Endpoint dev;
            e.Get(id, out dev);
            objects.Add(dev);
            uint state;
            dev.State(out state);
            if (mode == 0)
                return state == 1 ? 1 : 0;
            Guid g = typeof(Topology).GUID;
            object o;
            dev.Activate(ref g, 23, IntPtr.Zero, out o);
            objects.Add(o);
            Port port;
            ((Topology)o).Port(0, out port);
            objects.Add(port);
            string filter;
            port.Filter(out filter);
            Endpoint bt;
            e.Get(filter, out bt);
            objects.Add(bt);
            g = typeof(Control).GUID;
            bt.Activate(ref g, 23, IntPtr.Zero, out o);
            objects.Add(o);
            var ks = (Control)o;
            if (mode == 1)
                return 1;
            var r = new Request { set = new Guid("7fa06c40-b8f6-4c7e-8556-e8c33a12e54d"), flags = 1 };
            uint n;
            return ks.Property(ref r, 24, IntPtr.Zero, 0, out n);
        }
        catch (Exception ex)
        {
            return ex.HResult;
        }
        finally
        {
            objects.Reverse();
            foreach (var o in objects)
                if (o != null)
                    Marshal.ReleaseComObject(o);
        }
    }
}
