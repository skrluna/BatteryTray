// BatteryTray.cs - 外设电量托盘工具 (迈从/ATK 键盘鼠标, 2.4G/蓝牙/有线)
// 编译: build.bat
// 设计: 60秒轮询+插拔刷新; 休眠设备保留上次电量并标注; 左键弹出详情面板; 低电气泡; 电池形图标
// 协议: RealTek A7 feature (K7 Ultra) / Compx G87 (迈从鼠标接收器) / Compx-Nordic52 (ATK) / Nordic54 / BLE系统缓存
using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("BatteryTray")]


partial class BatteryTray
{
    // ---------------- 日志 ----------------
    // 写入 %LOCALAPPDATA%\BatteryTray\tray.log, 超过256KB自动清空。只记录变化与异常, 不刷屏。
    static class Log
    {
        static readonly object lk = new object();
        static string path;
        public static void Init()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryTray");
                Directory.CreateDirectory(dir);
                path = Path.Combine(dir, "tray.log");
            }
            catch { path = null; }
        }
        public static void W(string msg)
        {
            if (path == null) return;
            try
            {
                lock (lk)
                {
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > 256 * 1024) File.Delete(path);
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine, new UTF8Encoding(true));
                }
            }
            catch { }
        }
    }

    // ---------------- Win32 ----------------
    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)]
    struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID; public ushort ProductID; public ushort VersionNumber; }
    [StructLayout(LayoutKind.Sequential)]
    struct HIDP_CAPS
    {
        public ushort Usage; public ushort UsagePage;
        public ushort InputReportByteLength; public ushort OutputReportByteLength; public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps; public ushort NumberInputValueCaps; public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps; public ushort NumberOutputValueCaps; public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps; public ushort NumberFeatureValueCaps; public ushort NumberFeatureDataIndices;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct OVERLAPPED { public IntPtr Internal; public IntPtr InternalHigh; public uint Offset; public uint OffsetHigh; public IntPtr EventHandle; }
    [StructLayout(LayoutKind.Sequential)]
    struct DEVPROPKEY { public Guid fmtid; public uint pid; }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, uint Flags);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(IntPtr ClassGuid, string Enumerator, IntPtr hwndParent, uint Flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr h, IntPtr devInfo, ref Guid guid, uint index, ref SP_DEVICE_INTERFACE_DATA d);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr h, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, uint detailSize, out uint required, ref SP_DEVINFO_DATA di);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInfo(IntPtr h, uint index, ref SP_DEVINFO_DATA di);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInstanceId(IntPtr h, ref SP_DEVINFO_DATA di, StringBuilder sb, uint size, out uint required);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceRegistryProperty(IntPtr h, ref SP_DEVINFO_DATA di, uint prop, out uint regType, byte[] buf, uint size, out uint required);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr h);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES a);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr pp);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr pp);
    [DllImport("hid.dll", SetLastError = true)] static extern int HidP_GetCaps(IntPtr pp, ref HIDP_CAPS caps);
    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool HidD_GetProductString(IntPtr h, byte[] buf, int len);
    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool HidD_GetManufacturerString(IntPtr h, byte[] buf, int len);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(IntPtr h, byte[] buf, int len);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(IntPtr h, byte[] buf, int len);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetOutputReport(IntPtr h, byte[] buf, int len);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateFile(string path, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(IntPtr h, byte[] buf, uint len, out uint read, ref OVERLAPPED ov);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(IntPtr h, byte[] buf, uint len, out uint written, ref OVERLAPPED ov);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetOverlappedResult(IntPtr h, ref OVERLAPPED ov, out uint transferred, bool wait);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CancelIo(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateEvent(IntPtr attr, bool manualReset, bool initial, string name);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AttachConsole(uint pid);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern uint CM_Get_DevNode_Property(uint inst, ref DEVPROPKEY key, out uint type, byte[] buf, ref uint size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    static readonly Guid HID_GUID = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030");
    static readonly DEVPROPKEY BATTERY_KEY = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
    const uint DIGCF_PRESENT = 0x02, DIGCF_DEVICEINTERFACE = 0x10, DIGCF_ALLCLASSES = 0x04;
    const int POLL_MS = 60000;          // 轮询间隔
    const int LOW_PCT = 20;             // 低电量阈值
    const int STALE_DROP_MIN = 30;      // 彻底消失(枚举不到)多久后移除; 仍枚举得到的设备只标注休眠,永不移除

    // ---------------- 设备读数 ----------------
    // 部分设备充电时可能返回占位电量。仅依据充电位判断，正常的 50% 仍显示。
    static bool ChargeOnly(string key, int charging)
    {
        return charging == 1 && (key == "41E4:2004" || key == "41E4:2203");
    }
    static string PowerText(string key, int pct, int charging)
    {
        if (ChargeOnly(key, charging)) return "充电中";
        return pct + "%" + (charging == 1 ? " (充电中)" : "");
    }

    class Reading
    {
        public string Key, Name, Short, Mode, Detail;   // Detail = HID产品串(真实型号, 可能为空)
        public int Pct = -1;
        public int Charging = -1;       // -1未知 0否 1是
        public bool Fresh;
        public bool StatusOnly { get { return ChargeOnly(Key, Charging); } }
        public string Power
        {
            get
            {
                if (!Fresh) return StatusOnly ? "休眠" : Pct + "% (休眠)";
                return PowerText(Key, Pct, Charging);
            }
        }
        public DateTime LastOk;
        public Reading Sleeping()
        {
            var copy = (Reading)MemberwiseClone();
            copy.Fresh = false;
            return copy;
        }
        public bool LowNotified;
        public int RawPct;
        // 连续两次确认 1% 的变化。跨低电量线、充电、唤醒或变化较大时立即显示。
        public void Merge(Reading old)
        {
            RawPct = Pct;
            if (old == null) return;
            LowNotified = old.LowNotified;
            if (old.Fresh && Charging != 1 && Charging == old.Charging &&
                Math.Abs(Pct - old.Pct) == 1 && Pct != old.RawPct &&
                (Pct <= LOW_PCT) == (old.Pct <= LOW_PCT)) Pct = old.Pct;
        }
        public bool ShouldNotify()
        {
            if (Pct > LOW_PCT + 5 || Charging == 1) LowNotified = false;
            if (!Fresh || Pct > LOW_PCT || Charging == 1 || LowNotified) return false;
            return LowNotified = true;
        }
    }

    class HidDev
    {
        public string Path, Product, Manufacturer;
        public ushort Vid, Pid, Usage, UsagePage, InLen, OutLen, FeatLen;
        public string Key { get { return Vid.ToString("X4") + ":" + Pid.ToString("X4"); } }
    }

    class ProbeResult
    {
        public bool Ok; public int Pct; public int Charging = -1;
        public static ProbeResult Fail = new ProbeResult();
        public static ProbeResult Good(int pct, int charging) { return new ProbeResult { Ok = true, Pct = pct, Charging = charging }; }
    }

    class PollOutcome { public List<Reading> Results = new List<Reading>(); public HashSet<string> Present = new HashSet<string>(); }

    static string GetString(IntPtr h, bool product)
    {
        byte[] buf = new byte[256];
        bool ok = product ? HidD_GetProductString(h, buf, buf.Length) : HidD_GetManufacturerString(h, buf, buf.Length);
        if (!ok) return "";
        return Encoding.Unicode.GetString(buf).TrimEnd('\0');
    }

    static List<HidDev> EnumerateHid()
    {
        var list = new List<HidDev>();
        Guid guid = HID_GUID;
        IntPtr h = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (h == IntPtr.Zero || h == new IntPtr(-1)) return list;
        try
        {
            var did = new SP_DEVICE_INTERFACE_DATA(); did.cbSize = Marshal.SizeOf(did);
            for (uint i = 0; SetupDiEnumDeviceInterfaces(h, IntPtr.Zero, ref guid, i, ref did); i++)
            {
                uint need;
                var di = new SP_DEVINFO_DATA(); di.cbSize = Marshal.SizeOf(di);
                SetupDiGetDeviceInterfaceDetail(h, ref did, IntPtr.Zero, 0, out need, ref di);
                if (need < 8) continue;
                IntPtr buf = Marshal.AllocHGlobal((int)need);
                string path;
                try
                {
                    Marshal.WriteInt32(buf, 0, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(h, ref did, buf, need, out need, ref di)) continue;
                    path = Marshal.PtrToStringUni(IntPtr.Add(buf, 4));
                }
                finally { Marshal.FreeHGlobal(buf); }
                if (string.IsNullOrEmpty(path)) continue;
                IntPtr fh = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (fh == IntPtr.Zero || fh == new IntPtr(-1)) continue;
                try
                {
                    IntPtr pp;
                    if (!HidD_GetPreparsedData(fh, out pp)) continue;
                    var caps = new HIDP_CAPS();
                    try { if (HidP_GetCaps(pp, ref caps) != 0x00110000 || caps.UsagePage < 0xFF00) continue; }
                    finally { HidD_FreePreparsedData(pp); }
                    var attr = new HIDD_ATTRIBUTES(); attr.Size = Marshal.SizeOf(attr);
                    if (!HidD_GetAttributes(fh, ref attr)) continue;
                    list.Add(new HidDev {
                        Path = path, Vid = attr.VendorID, Pid = attr.ProductID,
                        Usage = caps.Usage, UsagePage = caps.UsagePage, InLen = caps.InputReportByteLength,
                        OutLen = caps.OutputReportByteLength, FeatLen = caps.FeatureReportByteLength,
                        Product = GetString(fh, true), Manufacturer = GetString(fh, false)
                    });
                }
                finally { CloseHandle(fh); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(h); }
        return list;
    }

    static IntPtr OpenRW(string path)
    {
        IntPtr h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (h == IntPtr.Zero || h == new IntPtr(-1)) h = CreateFile(path, 0x80000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (h == new IntPtr(-1)) return IntPtr.Zero;
        return h;
    }

    static bool Transfer(IntPtr h, byte[] buf, bool write, int timeout, out uint count)
    {
        count = 0;
        IntPtr ev = CreateEvent(IntPtr.Zero, true, false, null);
        if (ev == IntPtr.Zero) return false;
        var ov = new OVERLAPPED { EventHandle = ev };
        var pin = GCHandle.Alloc(buf, GCHandleType.Pinned);
        try
        {
            bool ok = write ? WriteFile(h, buf, (uint)buf.Length, out count, ref ov)
                            : ReadFile(h, buf, (uint)buf.Length, out count, ref ov);
            if (ok) return true;
            if (Marshal.GetLastWin32Error() != 997) return false;
            if (WaitForSingleObject(ev, (uint)timeout) == 0)
                return GetOverlappedResult(h, ref ov, out count, false);
            CancelIo(h);
            // 取消是异步的，驱动确认完成后才能释放缓冲区、事件和 OVERLAPPED。
            GetOverlappedResult(h, ref ov, out count, true);
            return false;
        }
        finally { pin.Free(); CloseHandle(ev); }
    }

    static byte[] ReadInput(IntPtr h, int len, int timeoutMs)
    {
        var buf = new byte[len > 0 ? len : 65];
        uint read;
        if (!Transfer(h, buf, false, timeoutMs, out read) || read == 0) return null;
        if (read != buf.Length) Array.Resize(ref buf, (int)read);
        return buf;
    }

    static bool SendOutput(IntPtr h, byte[] data, int reportLen)
    {
        if (reportLen > data.Length) Array.Resize(ref data, reportLen);
        uint count;
        return Transfer(h, data, true, 500, out count) || HidD_SetOutputReport(h, data, data.Length);
    }

    static void Drain(IntPtr h, int len) { for (int i = 0; i < 8; i++) { if (ReadInput(h, len, 20) == null) break; } }

    // ---------------- 协议 (只发电量查询帧) ----------------
    // RealTek A7/K7 Ultra: feature 0x11 [F9 FF..], resp去前2字节XOR FF, dec[11]=电量; 全FF=休眠
    static ProbeResult TryA7(IntPtr h, int featLen)
    {
        int len = Math.Max(featLen, 65);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            byte[] cmd = new byte[len]; cmd[0] = 0x11; cmd[1] = 0xF9;
            for (int i = 2; i < len; i++) cmd[i] = 0xFF;
            if (!HidD_SetFeature(h, cmd, len)) return ProbeResult.Fail;
            Thread.Sleep(150);
            byte[] rsp = new byte[len]; rsp[0] = 0x11;
            if (!HidD_GetFeature(h, rsp, len)) return ProbeResult.Fail;
            bool allFF = true;
            for (int i = 2; i < len; i++) if (rsp[i] != 0xFF) { allFF = false; break; }
            int pct = rsp[13] ^ 0xFF;                    // dec[11] = rsp[13]^FF
            if (allFF || pct == 0) { if (attempt == 0) Thread.Sleep(300); continue; } // 休眠/未就绪, 重试一次
            if (pct <= 100) return ProbeResult.Good(pct, -1);
            return ProbeResult.Fail;
        }
        return ProbeResult.Fail;
    }

    // Compx G87 (迈从鼠标接收器/G87键盘): FF02 usage0002, write 13 4A 01, input r[5]=电量
    static ProbeResult ParseG87(byte[] r, string key)
    {
        if (r.Length < 6 || r[0] != 0x13 || r[1] != 0x4A || r[5] > 100) return ProbeResult.Fail;
        int charging = -1;
        // 接收器状态字节高四位为 1 表示充电。
        if (key == "41E4:2004" && r.Length >= 7 && r[2] == 1 && r[3] == 0 && r[4] == 2)
        {
            int state = r[6] >> 4;
            if (state <= 1) charging = state;
        }
        return ProbeResult.Good(r[5], charging);
    }

    static ProbeResult TryG87(IntPtr h, int inLen, int outLen, string key)
    {
        Drain(h, inLen);
        byte[] cmd = new byte[20]; cmd[0] = 0x13; cmd[1] = 0x4A; cmd[2] = 0x01;
        if (!SendOutput(h, cmd, outLen > 0 ? outLen : 20)) return ProbeResult.Fail;
        var deadline = DateTime.UtcNow.AddMilliseconds(1200);
        while (DateTime.UtcNow < deadline)
        {
            byte[] r = ReadInput(h, inLen > 0 ? inLen : 65, 200);
            if (r == null) { Thread.Sleep(2); continue; }
            ProbeResult result = ParseG87(r, key);
            if (result.Ok) return result;
        }
        return ProbeResult.Fail;
    }

    // Compx/Nordic52 (ATK/VXE/VGN): 17B write 08 04 .. 49; resp[6]=电量 resp[7]=有线/充电; 校验和0x55
    static ProbeResult TryN52(IntPtr h, int inLen, int outLen)
    {
        byte[] cmd = new byte[17]; cmd[0] = 0x08; cmd[1] = 0x04; cmd[16] = 0x49;
        if (!SendOutput(h, cmd, outLen > 0 ? outLen : 17)) return ProbeResult.Fail;
        Thread.Sleep(120);
        for (int i = 0; i < 6; i++)
        {
            byte[] r = ReadInput(h, inLen > 0 ? inLen : 17, 250);
            if (r == null) continue;
            if (r.Length >= 8 && r[0] == 0x08 && r[1] == 0x04 && r[6] <= 100)
            {
                int sum = 0; foreach (byte b in r) sum += b;
                if ((sum & 0xFF) != 0x55) continue;
                return ProbeResult.Good(r[6], r[7] != 0 ? 1 : 0);
            }
        }
        return ProbeResult.Fail;
    }

    // Nordic54 (ATK Zero): 64B write 08 7D 72 02 00 link 07 01; resp[7]=电量
    static ProbeResult TryN54(IntPtr h, int inLen, int outLen)
    {
        byte[] cmd = new byte[64];
        cmd[0] = 0x08; cmd[1] = 0x7D; cmd[2] = 0x72; cmd[3] = 0x02; cmd[5] = 1; cmd[6] = 0x07; cmd[7] = 0x01;
        if (!SendOutput(h, cmd, outLen > 0 ? outLen : 64)) return ProbeResult.Fail;
        Thread.Sleep(120);
        for (int i = 0; i < 6; i++)
        {
            byte[] r = ReadInput(h, inLen > 0 ? inLen : 64, 250);
            if (r == null) continue;
            if (r.Length >= 10 && r[1] == 0x72 && r[5] == 0x07 && r[2] == 0 && r[7] <= 100)
                return ProbeResult.Good(r[7], -1);
        }
        return ProbeResult.Fail;
    }

    // ---------------- 型号表 ----------------
    static Dictionary<uint, string> models;
    static void InitModels()
    {
        models = new Dictionary<uint, string>();
        Action<ushort, ushort, string> add = (v, p, n) => models[(uint)(v << 16 | p)] = n;
        add(0x373B, 0x11FE, "ATK 8K NANO 接收器"); add(0x373B, 0x1031, "ATK F1 Ultimate (2.4G)"); add(0x373B, 0x102E, "ATK F1 Ultimate (有线)");
        add(0x373B, 0x11D9, "ATK A9 Ultimate (2.4G)"); add(0x373B, 0x11B6, "ATK A9 Ultimate (有线)");
        add(0x373B, 0x1155, "ATK Zero 8k dongle-L1"); add(0x373B, 0x124F, "ATK Zero 8k dongle-L0"); add(0x373B, 0x1154, "ATK Zero (有线)");
        add(0x3554, 0xF58A, "VXE R1 Pro Max (2.4G)"); add(0x3554, 0xF58C, "VXE R1 Pro Max (有线)");
        add(0x3554, 0xF58E, "VXE R1 SE+ (2.4G)"); add(0x3554, 0xF58F, "VXE R1 SE+ (有线)");
        add(0x3554, 0xF503, "VGN F1 Pro (2.4G)"); add(0x3554, 0xF502, "VGN F1 Pro (有线)");
        add(0x3554, 0xFB3E, "VGN F2 Pro Max (2.4G)"); add(0x3554, 0xFB3D, "VGN F2 Pro Max (有线)");
        add(0x3837, 0x1001, "迈从 K7 Ultra"); add(0x41E4, 0x2004, "迈从 2.4G 接收器"); add(0x41E4, 0x2203, "迈从 G98 V2");
        add(0x41E4, 0x2001, "迈从 G87");
        add(0x2023, 0xF013, "迈从 A5 系列 (2.4G)"); add(0x2023, 0xF017, "迈从 A5 Pro (有线)"); add(0x2023, 0xF019, "迈从 A5 Pro Max (有线)");
        add(0x2023, 0xF024, "迈从 AX5 系列 (2.4G)"); add(0x2023, 0xF026, "迈从 AX5 Pro (有线)"); add(0x2023, 0xF022, "迈从 AX5 Pro Max (有线)");
        add(0x5253, 0x1021, "迈从 A7 (2.4G)"); add(0x5253, 0x1020, "迈从 L7 Pro (2.4G)"); add(0x5253, 0x00B0, "迈从 L7 Pro (有线)");
        add(0x3837, 0x1016, "迈从 V7 (2.4G)"); add(0x3837, 0x418C, "迈从 G3 V2 (有线)"); add(0x3837, 0x4042, "迈从 G3 V2 Pro (有线)");
        add(0x3837, 0x4012, "迈从 A7e (有线)"); add(0x3837, 0x4013, "迈从 A7e Pro (有线)");
    }
    static string ModelName(ushort vid, ushort pid)
    {
        uint k = (uint)(vid << 16 | pid);
        return models.ContainsKey(k) ? models[k] : null;
    }
    static bool IsWiredPid(ushort vid, ushort pid)
    {
        uint k = (uint)(vid << 16 | pid);
        switch (k)
        {
            case 0x373B102E: case 0x373B11B6: case 0x373B1154:
            case 0x3554F58C: case 0x3554F58F: case 0x3554F502: case 0x3554FB3D:
            case 0x2023F017: case 0x2023F019: case 0x2023F026: case 0x2023F022:
            case 0x525300B0: case 0x3837418C: case 0x38374042: case 0x38374012: case 0x38374013:
                return true;
        }
        return false;
    }
    static string ShortName(ushort vid, ushort pid, string product)
    {
        if (vid == 0x3837 && pid == 0x1001) return "K7";
        if (vid == 0x41E4 && pid == 0x2004) return "接收器";
        if (vid == 0x41E4 && pid == 0x2203) return "G98";
        if (vid == 0x373B) return "ATK";
        if (vid == 0x3554) return "VXE";
        string m = ModelName(vid, pid);
        if (m != null) return m.Length > 8 ? m.Substring(0, 8) : m;
        if (product != null && product.Length > 0) return product.Length > 8 ? product.Substring(0, 8) : product;
        return vid.ToString("X4");
    }

    // ---------------- 自定义设备 (devices.txt) ----------------
    class Candidate { public string VidPid, Name, Proto, Power; public bool Exists; }
    static Dictionary<string, string> customDevs = new Dictionary<string, string>();   // VID:PID -> 名称
    static HashSet<string> ignoredDevs = new HashSet<string>();   // !VID:PID 已删除设备
    static readonly HashSet<string> hiddenBluetooth = new HashSet<string>();
    static DateTime customMtime;
    static readonly object customLock = new object();
    static string CustomPath()
    {
        string dir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        return Path.Combine(dir ?? ".", "devices.txt");
    }
    static void LoadCustom()
    {
        try
        {
            string f = CustomPath();
            if (!File.Exists(f)) { lock (customLock) { customDevs.Clear(); ignoredDevs.Clear(); customMtime = DateTime.MinValue; } return; }
            DateTime mt = File.GetLastWriteTimeUtc(f);
            lock (customLock) { if (mt == customMtime) return; }
            var map = new Dictionary<string, string>();
            var ign = new HashSet<string>();
            foreach (string raw in File.ReadAllLines(f, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                bool isIgn = line.StartsWith("!");   // !VID:PID = 已删除设备
                if (isIgn) line = line.Substring(1).Trim();
                string head = line.Split(new[] { ' ', '\t' }, 2)[0].Trim().ToUpperInvariant();
                if (head.StartsWith("BLE:"))
                {
                    if (line.Length > head.Length) map[head] = line.Substring(head.Length).Trim();
                    continue;
                }
                int c = head.IndexOf(':');
                if (c <= 0) continue;
                uint vid, pid;
                if (!uint.TryParse(head.Substring(0, c), System.Globalization.NumberStyles.HexNumber, null, out vid)) continue;
                if (!uint.TryParse(head.Substring(c + 1), System.Globalization.NumberStyles.HexNumber, null, out pid)) continue;
                if (vid > 0xFFFF || pid > 0xFFFF) continue;
                int nameStart = head.Length;
                string name = nameStart < line.Length ? line.Substring(nameStart).Trim() : head;
                if (name.Length == 0) name = head;
                string key = vid.ToString("X4") + ":" + pid.ToString("X4");
                if (isIgn) ign.Add(key); else map[key] = name;
            }
            lock (customLock)
            {
                if (File.GetLastWriteTimeUtc(f) != mt) return; // 读取期间发生修改，下轮重新加载
                customDevs = map; ignoredDevs = ign; customMtime = mt;
            }
        }
        catch { }
    }
    static bool IsIgnored(string key)
    {
        lock (customLock) { return ignoredDevs.Contains(key) || hiddenBluetooth.Contains(key); }
    }
    // 蓝牙只在本次会话隐藏，其他设备写入 devices.txt 的忽略列表。
    static bool IgnoreDevice(string key)
    {
        lock (customLock)
        {
            if (key.StartsWith("BLE:")) return hiddenBluetooth.Add(key);
            return SetCustom(key, null, true);
        }
    }
    static string CustomName(string key)
    {
        lock (customLock) { string value; return customDevs.TryGetValue(key, out value) ? value : null; }
    }
    static bool SetCustom(string key, string name, bool ignore = false)
    {
        lock (customLock)
        {
            string path = CustomPath(), tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                LoadCustom();
                if (File.Exists(path) && File.GetLastWriteTimeUtc(path) != customMtime) return false;
                var map = new Dictionary<string, string>(customDevs);
                var ignored = new HashSet<string>(ignoredDevs);
                if (string.IsNullOrEmpty(name)) map.Remove(key);
                else map[key] = name.Replace('\r', ' ').Replace('\n', ' ');
                if (ignore) ignored.Add(key); else ignored.Remove(key);
                var sb = new StringBuilder("# BatteryTray 设备列表\r\n# VID:PID 名称 或 !VID:PID 忽略设备\r\n");
                foreach (var kv in map) sb.AppendLine(kv.Key + " " + kv.Value);
                foreach (var id in ignored) sb.AppendLine("!" + id);
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                customDevs = map; ignoredDevs = ignored; customMtime = File.GetLastWriteTimeUtc(path);
                return true;
            }
            catch (Exception ex) { Log.W("配置保存失败 " + ex.Message); return false; }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
    }
    static bool KnownVid(ushort vid)
    {
        return vid == 0x373B || vid == 0x3554 || vid == 0x41E4 || vid == 0x3837 || vid == 0x2023 || vid == 0x5253 || vid == 0xA8A5 || vid == 0xA8A4 || vid == 0x260D || vid == 0x33E4;
    }
    static ProbeResult Probe(string protocol, IntPtr h, HidDev d)
    {
        switch (protocol)
        {
            case "A7": return TryA7(h, d.FeatLen);
            case "G87": return TryG87(h, d.InLen, d.OutLen, d.Key);
            case "N52": return TryN52(h, d.InLen, d.OutLen);
            case "G98": return TryG98(h);
            case "N54": return TryN54(h, d.InLen, d.OutLen);
            default: return ProbeResult.Fail;
        }
    }

    // 全量扫描: 不做VID白名单过滤, 对所有厂商页接口试全部协议 (添加设备向导用)
    static readonly object ioGate = new object();
    static List<Candidate> ScanCandidates(Action<string> progress, Func<bool> cancelled)
    {
        LoadCustom();
        var cands = new List<Candidate>();
        var doneKeys = new HashSet<string>();
        var devices = EnumerateHid();
        int index = 0;
        foreach (var d in devices)
        {
            if (cancelled()) break;
            index++;
            if (doneKeys.Contains(d.Key)) continue;
            progress("扫描 " + index + " / " + devices.Count + "    " + d.Key);
            var tries = new List<string>();
            if (d.UsagePage == 0xFF05 && d.OutLen >= 64) tries.Add("N54");
            if (d.UsagePage == 0xFF02 && d.OutLen > 0) tries.Add("N52");
            if (d.InLen > 0 && d.OutLen > 0) tries.Add("G87");
            if (d.FeatLen >= 20) tries.Add("A7");
            if (d.FeatLen == 520) tries.Add("G98");
            if (tries.Count == 0 && d.OutLen > 0 && d.InLen > 0) tries.Add("N52");
            if (tries.Count == 0) continue;
            string custom = CustomName(d.Key);
            string model = ModelName(d.Vid, d.Pid);
            bool knownVid = KnownVid(d.Vid);
            IntPtr h = OpenRW(d.Path);
            if (h == IntPtr.Zero) continue;
            try
            {
                foreach (string pr in tries)
                {
                    if (cancelled()) break;
                    ProbeResult r = Probe(pr, h, d);
                    if (r.Ok)
                    {
                        string nm = custom ?? model ?? ((d.Product ?? "").Length > 0 ? d.Product : d.Key);
                        doneKeys.Add(d.Key);
                        cands.Add(new Candidate { VidPid = d.Key, Name = nm, Proto = pr, Power = PowerText(d.Key, r.Pct, r.Charging), Exists = custom != null || model != null || knownVid });
                        break;
                    }
                }
            }
            catch { }
            finally { CloseHandle(h); }
        }
        return cands;
    }

    // 迈从 G98 V2 (有线): FF02 feature 520B RID 0x09, Set[09 87 00 00 01 00 02 00] 后 Get → [8]=电量, [9]高nibble=充电
    static ProbeResult TryG98(IntPtr h)
    {
        byte[] cmd = new byte[520]; cmd[0] = 0x09; cmd[1] = 0x87; cmd[4] = 0x01; cmd[6] = 0x02;
        if (!HidD_SetFeature(h, cmd, cmd.Length)) return ProbeResult.Fail;
        byte[] rsp = new byte[520]; rsp[0] = 0x09;
        if (!HidD_GetFeature(h, rsp, rsp.Length)) return ProbeResult.Fail;
        if (rsp[1] != 0x87 || rsp[8] > 100 || rsp[8] == 0) return ProbeResult.Fail;
        return ProbeResult.Good(rsp[8], (rsp[9] >> 4) & 0x0F);
    }

    // ---------------- 一轮探测 ----------------
    // 优先探测上次成功的接口，设备重新枚举时仍保留完整回退路径。
    static readonly Dictionary<string, string> preferred = new Dictionary<string, string>();
    static Reading PollDevice(List<HidDev> interfaces)
    {
        foreach (var d in interfaces)
        {
            string model = ModelName(d.Vid, d.Pid);
            bool knownVid = KnownVid(d.Vid);
            string custom = CustomName(d.Key);
            if (IsIgnored(d.Key) || (!knownVid && model == null && custom == null)) return null;
            bool isRealtek = (d.Manufacturer ?? "").ToLower().Contains("realtek");
            var protos = new List<string>();
            if ((d.Vid == 0x5253 || isRealtek) && d.UsagePage == 0xFF01 && d.FeatLen >= 20) protos.Add("A7");
            if (d.Vid == 0x41E4 && d.UsagePage == 0xFF02 && d.Usage == 0x0002 && d.InLen > 0 && d.OutLen > 0) protos.Add("G87");
            if ((d.Vid == 0x373B || d.Vid == 0x3554 || d.Vid == 0x260D || d.Vid == 0x33E4) && d.UsagePage == 0xFF02 && d.OutLen > 0) protos.Add("N52");
            if (d.UsagePage == 0xFF05 && d.OutLen >= 64) protos.Add("N54");
            if (d.Vid == 0x41E4 && d.UsagePage == 0xFF02 && d.FeatLen == 520) protos.Add("G98"); // 迈从G98 V2有线: 纯feature接口
            if (protos.Count == 0 && (knownVid || custom != null)) { // 未知PID兜底(白名单+devices.txt自定义设备)
                if (d.OutLen > 0) protos.Add("N52");
                if (d.InLen > 0 && d.OutLen > 0) protos.Add("G87");
                if (d.FeatLen >= 20) protos.Add("A7");
                if (d.FeatLen == 520) protos.Add("G98");
            }
            if (protos.Count == 0) continue;
            IntPtr h = OpenRW(d.Path);
            if (h == IntPtr.Zero) continue;
            try
            {
                foreach (string pr in protos)
                {
                    ProbeResult r = Probe(pr, h, d);
                    if (r.Ok)
                    {
                        lock (preferred) preferred[d.Key] = d.Path;
                        string dispName = custom ?? model ?? ((d.Manufacturer + " " + d.Product).Trim());
                        string shortNm = custom != null ? (custom.Length > 8 ? custom.Substring(0, 8) : custom) : ShortName(d.Vid, d.Pid, d.Product);
                        return new Reading {
                            Key = d.Key,
                            Name = dispName,
                            Short = shortNm,
                            Detail = (d.Product ?? "").Trim(),
                            Mode = IsWiredPid(d.Vid, d.Pid) || (d.Vid == 0x41E4 && d.Pid == 0x2203) ? "有线" : "2.4G",
                            Pct = r.Pct, Charging = r.Charging, Fresh = true, LastOk = DateTime.Now
                        };
                    }
                }
            }
            catch (Exception ex) { Log.W("读取 " + d.Key + " 失败 " + ex.Message); }
            finally { CloseHandle(h); }
        }
        return null;
    }

    static PollOutcome Poll()
    {
        var oc = new PollOutcome();
        var results = oc.Results;
        var present = oc.Present;
        LoadCustom();
        var groups = new List<List<HidDev>>();
        foreach (var group in EnumerateHid().GroupBy(d => d.Key))
        {
            if (IsIgnored(group.Key)) continue;
            present.Add(group.Key);
            string path;
            preferred.TryGetValue(group.Key, out path);
            groups.Add(group.OrderByDescending(d => d.Path == path).ToList());
        }
        foreach (string key in preferred.Keys.Where(k => !present.Contains(k)).ToList()) preferred.Remove(key);
        // 同一设备的协议和接口串行，最多并行读取两台不同设备，避免休眠接收器阻塞所有读数。
        var values = new Reading[groups.Count];
        Parallel.For(0, groups.Count, new ParallelOptions { MaxDegreeOfParallelism = 2 },
            i => values[i] = PollDevice(groups[i]));
        foreach (var value in values) if (value != null) results.Add(value);
        // 蓝牙模式: 读系统缓存 DEVPKEY_Bluetooth_Battery (零射频开销)
        try
        {
            foreach (string enumerator in new string[] { "BTHLE", "BTHENUM" })
            {
                IntPtr h = SetupDiGetClassDevs(IntPtr.Zero, enumerator, IntPtr.Zero, DIGCF_ALLCLASSES | DIGCF_PRESENT);
                if (h == IntPtr.Zero || h == new IntPtr(-1)) continue;
                try
                {
                    var di = new SP_DEVINFO_DATA(); di.cbSize = Marshal.SizeOf(di);
                    var sb = new StringBuilder(512);
                    byte[] buf = new byte[16], nb = new byte[512];
                    for (uint i = 0; SetupDiEnumDeviceInfo(h, i, ref di); i++)
                    {
                        var key = BATTERY_KEY; uint type, req, size = 16;
                        if (CM_Get_DevNode_Property(di.DevInst, ref key, out type, buf, ref size, 0) != 0) continue;
                        if (size != 1 && size != 2 && size != 4) continue;
                        int v = size == 1 ? buf[0] : (size == 2 ? BitConverter.ToUInt16(buf, 0) : BitConverter.ToInt32(buf, 0));
                        if (v < 0 || v > 100 || !SetupDiGetDeviceInstanceId(h, ref di, sb, 512, out req)) continue;
                        string id = "BLE:" + sb.ToString().ToUpperInvariant();
                        if (IsIgnored(id)) continue;
                        string name = CustomName(id);
                        if (name == null && SetupDiGetDeviceRegistryProperty(h, ref di, 0xC, out type, nb, 512, out req))
                            name = Encoding.Unicode.GetString(nb, 0, (int)req).TrimEnd('\0');
                        if (string.IsNullOrEmpty(name)) name = sb.ToString();
                        present.Add(id);
                        results.Add(new Reading {
                            Key = id, Name = name, Short = name.Length > 6 ? name.Substring(0, 6) : name,
                            Mode = "蓝牙", Pct = v, Charging = -1, Fresh = true, LastOk = DateTime.Now
                        });
                    }
                }
                finally { SetupDiDestroyDeviceInfoList(h); }
            }
        }
        catch { }
        return oc;
    }

    // ---------------- 托盘 UI ----------------
    class PumpForm : Form
    {
        public Action OnDeviceChange;
        public Action OnTaskbarCreated;
        const int WM_DEVICECHANGE = 0x0219;
        static readonly int TASKBAR_CREATED = RegisterWindowMessage("TaskbarCreated");
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DEVICECHANGE && OnDeviceChange != null) OnDeviceChange();
            // explorer 重启后会广播 TaskbarCreated; NotifyIcon 自己不会重新注册, 必须显式补一次
            if (TASKBAR_CREATED != 0 && m.Msg == TASKBAR_CREATED && OnTaskbarCreated != null) OnTaskbarCreated();
            base.WndProc(ref m);
        }
    }

    // 闪电表示有在线设备在充电。电池填充仅使用可用的电量读数。
    static int TrayPower(List<Reading> rows, out bool charging, out bool stale)
    {
        charging = false;
        stale = !rows.Exists(r => r.Fresh);
        int pct = -1;
        foreach (var r in rows)
        {
            if (!stale && !r.Fresh) continue;
            if (r.Fresh && r.Charging == 1) charging = true;
            if (!r.StatusOnly && (pct < 0 || r.Pct < pct)) pct = r.Pct;
        }
        return pct;
    }

    class TrayApp : ApplicationContext
    {
        NotifyIcon tray;
        PumpForm pump;
        System.Windows.Forms.Timer pollTimer, debounceTimer;
        InfoForm info;
        Dictionary<string, Reading> state = new Dictionary<string, Reading>();
        bool polling, pending, failed;
        DateTime updated;
        int iconState = -1;
        Icon lastIcon;
        ToolStripMenuItem autoItem;
        ContextMenuStrip menu;
        bool closing;

        public TrayApp()
        {
            InitModels();
            pump = new PumpForm();
            pump.ShowInTaskbar = false;
            pump.WindowState = FormWindowState.Minimized;
            pump.FormBorderStyle = FormBorderStyle.FixedToolWindow;
            pump.Opacity = 0;
            pump.OnTaskbarCreated = () => { Log.W("TaskbarCreated: 重新注册托盘图标"); ReRegisterTray(); };
            var h = pump.Handle; // 强制创建窗口以接收消息

            pollTimer = new System.Windows.Forms.Timer(); pollTimer.Interval = POLL_MS;
            pollTimer.Tick += (s, e) => TriggerRefresh();
            debounceTimer = new System.Windows.Forms.Timer(); debounceTimer.Interval = 3000;
            debounceTimer.Tick += (s, e) => { debounceTimer.Stop(); TriggerRefresh(); };

            pump.OnDeviceChange = () => { debounceTimer.Stop(); debounceTimer.Start(); };
            menu = new ContextMenuStrip();
            menu.Items.Add("立即刷新", null, (s, e) => TriggerRefresh());
            autoItem = new ToolStripMenuItem("开机自启动");
            autoItem.Click += (s, e) => CheckAutoStart(true);
            menu.Opening += (s, e) => { if (autoItem.Enabled) CheckAutoStart(false); };
            menu.Items.Add(autoItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => ExitApp());

            tray = new NotifyIcon();
            tray.Icon = lastIcon = MakeIcon(-1, false, false);
            tray.Text = "外设电量";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (info.Visible) { info.Hide(); return; }
                // 原生鼠标按下已收起面板，忽略紧随的托盘抬起事件。
                if (info.RecentOutsideClick()) return;
                ShowInfo();
            };

            info = new InfoForm();
            info.OnAdd = ShowAddDevice;
            info.OnManage = Manage;
            info.OnRefresh = TriggerRefresh;
            pollTimer.Start();
            TriggerRefresh();
        }

        // explorer 重启后补注册: 先撤再挂, 然后立刻刷新文本/图标
        void ReRegisterTray()
        {
            try
            {
                tray.Visible = false;
                tray.Icon = lastIcon;
                tray.Visible = true;
                Log.W("托盘图标已重新注册 visible=" + tray.Visible);
                UpdateUi();
            }
            catch (Exception ex) { Log.W("重新注册托盘失败: " + ex.Message); }
        }

        void ExitApp()
        {
            Log.W("退出");
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !closing)
            {
                closing = true;
                pollTimer.Dispose();
                debounceTimer.Dispose();
                info.Dispose();
                if (addForm != null) addForm.Dispose();
                tray.Dispose();
                menu.Dispose();
                lastIcon.Dispose();
                pump.Dispose();
            }
            base.Dispose(disposing);
        }

        void CheckAutoStart(bool toggle)
        {
            bool target = !autoItem.Checked;
            autoItem.Enabled = false;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = !toggle || SetAutoStart(target);
                bool active = IsAutoStart();
                Post(pump, () => {
                    autoItem.Checked = active;
                    autoItem.Enabled = true;
                    if (!ok || (toggle && target != active))
                        MessageBox.Show("未能更改开机自启动，请检查计划任务权限。", "外设电量");
                });
            });
        }

        // 后台只做 I/O，所有状态合并、提醒和绘制均在 UI 线程完成。
        void TriggerRefresh()
        {
            if (closing) return;
            if (polling) { pending = true; return; }
            polling = true;
            if (info.Visible) info.SetStatus(updated, true, false);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                PollOutcome result = null;
                try { lock (ioGate) result = Poll(); }
                catch (Exception ex) { Log.W("轮询异常 " + ex.Message); }
                Post(pump, () => {
                    polling = false;
                    failed = result == null;
                    if (!failed)
                    {
                        updated = DateTime.Now;
                        MergeResults(result);
                    }
                    UpdateUi();
                    if (pending) { pending = false; TriggerRefresh(); }
                });
            });
        }

        void MergeResults(PollOutcome oc)
        {
            var seen = new HashSet<string>();
            foreach (var r in oc.Results)
            {
                if (IsIgnored(r.Key)) continue;
                string alias = CustomName(r.Key);
                if (alias != null && alias != r.Name)
                {
                    r.Name = alias;
                    r.Short = alias.Substring(0, Math.Min(alias.Length, 8));
                }
                Reading old;
                state.TryGetValue(r.Key, out old);
                r.Merge(old);
                if (old == null || !old.Fresh) Log.W((old == null ? "发现 " : "唤醒 ") + r.Name + " " + r.Power);
                else if (old.Power != r.Power) Log.W(r.Name + " " + old.Power + "→" + r.Power);
                state[r.Key] = r;
                seen.Add(r.Key);
            }
            var drop = new List<string>();
            foreach (var r in new List<Reading>(state.Values))
            {
                if (seen.Contains(r.Key)) continue;
                if (IsIgnored(r.Key) || (!oc.Present.Contains(r.Key) && (updated - r.LastOk).TotalMinutes > STALE_DROP_MIN))
                    drop.Add(r.Key);
                else if (r.Fresh)
                {
                    state[r.Key] = r.Sleeping();
                    Log.W("休眠 " + r.Name + (r.StatusOnly ? "" : " (保留上次电量 " + r.Pct + "%)"));
                }
            }
            foreach (string key in drop) { Log.W("移除 " + state[key].Name); state.Remove(key); }
        }

        List<Reading> Snapshot()
        {
            var rows = new List<Reading>(state.Values);
            rows.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return rows;
        }

        void UpdateUi()
        {
            var rs = Snapshot();
            bool charging, stale;
            int pct = TrayPower(rs, out charging, out stale);
            int next = (pct + 1) * 4 + (charging ? 2 : 0) + (stale ? 1 : 0);
            if (next != iconState)
            {
                var old = lastIcon;
                tray.Icon = lastIcon = MakeIcon(pct, charging, stale);
                iconState = next;
                old.Dispose();
            }
            // 提示文本 (NotifyIcon.Text 上限63字符)
            var sb = new StringBuilder();
            foreach (var r in rs.OrderByDescending(v => v.Fresh && v.Charging == 1))
            {
                if (sb.Length > 0) sb.Append(" ");
                sb.Append(r.Short).Append(":").Append(r.Power);
            }
            string tip = sb.Length > 0 ? sb.ToString() : "未发现外设";
            if (tip.Length > 63) tip = tip.Substring(0, 62) + "…";
            if (tray.Text != tip) tray.Text = tip;
            // 低电量提醒
            foreach (var r in rs)
            {
                if (r.ShouldNotify())
                {
                    tray.ShowBalloonTip(6000, "外设电量不足", r.Name + " 电量仅 " + r.Pct + "%，请及时充电", ToolTipIcon.Warning);
                    Log.W("低电量提醒: " + r.Name + " " + r.Pct + "%");
                }
            }
            if (info.Visible) info.Render(rs, updated, polling, failed);
        }

        void ShowInfo()
        {
            if (editing) return;
            if (addForm != null && !addForm.IsDisposed) { addForm.Activate(); return; }
            try
            {
                info.AnchorTo(Cursor.Position);
                info.Render(Snapshot(), updated, polling, failed);
                info.Show();
            }
            catch (Exception ex) { info.Hide(); Log.W("面板显示失败 " + ex.Message); }
        }

        bool editing;
        void Manage(Reading row)
        {
            Rectangle bounds = info.Bounds;
            editing = true;
            info.Hide();
            try
            {
                using (var f = new RenameForm(row, bounds))
                {
                    if (f.ShowDialog() != DialogResult.OK) return;
                    if (f.Removed) state.Remove(row.Key);
                    else if (f.NewName.Length > 0)
                    {
                        Reading current;
                        if (state.TryGetValue(row.Key, out current))
                        {
                            current.Name = f.NewName;
                            current.Short = current.Name.Substring(0, Math.Min(8, current.Name.Length));
                        }
                    }
                    UpdateUi();
                    TriggerRefresh();
                }
            }
            finally
            {
                editing = false;
                if (!closing)
                {
                    info.Render(Snapshot(), updated, polling, failed);
                    info.Show();
                }
            }
        }

        AddDeviceForm addForm;
        void ShowAddDevice()
        {
            Rectangle bounds = info.Bounds;
            info.Hide();
            addForm = new AddDeviceForm(bounds, TriggerRefresh);
            addForm.Show();
            addForm.Activate();
        }

        static string ExePath() { return System.Reflection.Assembly.GetExecutingAssembly().Location; }
        static int RunSchtasks(string args)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("schtasks.exe", args);
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                using (var p = System.Diagnostics.Process.Start(psi))
                    return p != null && p.WaitForExit(8000) ? p.ExitCode : -1;
            }
            catch { return -1; }
        }
        static bool IsAutoStart() { return RunSchtasks("/Query /TN BatteryTray") == 0; }
        static bool SetAutoStart(bool on)
        {
            int rc = on ? RunSchtasks("/Create /TN BatteryTray /TR \"\\\"" + ExePath() + "\\\"\" /SC ONLOGON /RL HIGHEST /IT /F")
                        : RunSchtasks("/Delete /TN BatteryTray /F");
            Log.W((on ? "开启" : "关闭") + "开机自启 (schtasks rc=" + rc + ")");
            return rc == 0;
        }

        static Icon MakeIcon(int pct, bool charging, bool stale)
        {
            Color ink = stale ? Color.FromArgb(130, 130, 130)
                : pct < 0 ? (charging ? Gold : Color.FromArgb(110, 110, 110))
                : pct <= LOW_PCT ? Color.FromArgb(230, 60, 60)
                : pct <= 50 ? Color.FromArgb(235, 170, 30)
                : Color.FromArgb(40, 180, 90);
            using (var big = new Bitmap(48, 48))
            using (var g = Graphics.FromImage(big))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = new GraphicsPath())
                {
                    path.AddArc(4, 14, 12, 12, 180, 90);
                    path.AddArc(26, 14, 12, 12, 270, 90);
                    path.AddArc(26, 22, 12, 12, 0, 90);
                    path.AddArc(4, 22, 12, 12, 90, 90);
                    path.CloseFigure();
                    using (var dark = new SolidBrush(Color.FromArgb(50, 50, 50))) g.FillPath(dark, path);
                    using (var p = new Pen(ink, 4f)) g.DrawPath(p, path);
                }
                using (var cap = new SolidBrush(ink)) g.FillRectangle(cap, 41, 19, 5, 10);
                if (pct > 0)
                {
                    int w = (int)Math.Round(26 * pct / 100.0);
                    if (w < 4) w = 4;
                    using (var fb = new SolidBrush(ink)) g.FillRectangle(fb, 8, 18, w, 12);
                }
                if (charging) DrawBolt(g, new Rectangle(10, 5, 24, 38), Color.FromArgb(255, 227, 82), true);
                using (var small = new Bitmap(16, 16))
                using (var g2 = Graphics.FromImage(small))
                {
                    g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g2.DrawImage(big, new Rectangle(0, 0, 16, 16), new Rectangle(0, 0, 48, 48), GraphicsUnit.Pixel);
                    IntPtr hi = small.GetHicon();
                    Icon ic = Icon.FromHandle(hi);
                    Icon clone = (Icon)ic.Clone();
                    DestroyIcon(hi);
                    ic.Dispose();
                    return clone;
                }
            }
        }
    }

    static void Post(Control target, Action action)
    {
        try { target.BeginInvoke((Action)(() => { if (!target.IsDisposed) action(); })); }
        catch (InvalidOperationException) { } // 扫描返回前窗口已关闭
    }

    static readonly Color Background = Color.FromArgb(20, 24, 32);
    static readonly Color Surface = Color.FromArgb(32, 38, 49);
    static readonly Color Ink = Color.FromArgb(242, 246, 252);
    static readonly Color Muted = Color.FromArgb(164, 177, 195);
    static readonly Color Mint = Color.FromArgb(98, 227, 183);
    static readonly Color Coral = Color.FromArgb(255, 126, 130);
    static readonly Color Gold = Color.FromArgb(255, 197, 100);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    static float ScaleAt(Form form, Rectangle area)
    {
        form.Location = new Point(area.Left + 1, area.Top + 1);
        try { return Math.Max(1, GetDpiForWindow(form.Handle) / 96f); }
        catch (EntryPointNotFoundException) { using (var g = form.CreateGraphics()) return g.DpiX / 96f; }
    }
    static Point Fit(Rectangle area, Size size, int x, int y)
    {
        return new Point(Math.Max(area.Left, Math.Min(x, area.Right - size.Width)),
                         Math.Max(area.Top, Math.Min(y, area.Bottom - size.Height)));
    }
    static GraphicsPath Round(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = Math.Min(2 * radius, Math.Min(r.Width, r.Height));
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
    static void RoundedWindow(Form f, int radius)
    {
        using (var path = Round(f.ClientRectangle, radius)) f.Region = new Region(path);
    }
    static void Fill(Graphics g, Rectangle rect, int radius, Color color)
    {
        using (var path = Round(rect, radius))
        using (var b = new SolidBrush(color)) g.FillPath(b, path);
    }

    static void DrawBolt(Graphics g, Rectangle box, Color color, bool outline)
    {
        float w = box.Width, h = box.Height, x = box.Left, y = box.Top;
        var points = new[] {
            new PointF(x + w * .49f, y), new PointF(x + w * .97f, y),
            new PointF(x + w * .6f, y + h * .39f), new PointF(x + w, y + h * .39f),
            new PointF(x + w * .18f, y + h), new PointF(x + w * .36f, y + h * .57f),
            new PointF(x, y + h * .57f)
        };
        if (outline)
            using (var pen = new Pen(Background, 5f) { LineJoin = LineJoin.Round }) g.DrawPolygon(pen, points);
        using (var brush = new SolidBrush(color)) g.FillPolygon(brush, points);
    }

    class InfoForm : Form
    {
        int outsideTick;
        Point outsidePoint;
        bool outside;
        public bool RecentOutsideClick()
        {
            if (!outside) return false;
            outside = false;
            var point = Cursor.Position;
            return unchecked((uint)(Environment.TickCount - outsideTick)) < 450 &&
                Math.Abs(point.X - outsidePoint.X) <= 5 && Math.Abs(point.Y - outsidePoint.Y) <= 5;
        }
        public Action OnAdd, OnRefresh;
        public Action<Reading> OnManage;
        readonly System.Windows.Forms.Timer fallback = new System.Windows.Forms.Timer { Interval = 32 };
        bool mouseReady, escReady;
        [StructLayout(LayoutKind.Sequential)]
        struct InputDevice { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(ref InputDevice device, uint count, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr input, uint command, IntPtr data, ref uint size, uint headerSize);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        const int EscapeId = 712;
        IntPtr raw;
        public InfoForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Background;
            DoubleBuffered = true;
            Text = "外设电量";
            fallback.Tick += (s, e) => {
                if (!escReady && GetAsyncKeyState(27) < 0) { Hide(); return; }
                if (!mouseReady && (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0)) CheckOutside();
            };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000080; return cp; }
        }

        // 仅在面板可见时订阅鼠标原始输入。保留原始按键目标，不覆盖桌面、不合成点击。
        void Listen(bool enable)
        {
            if (!enable && !mouseReady && !escReady && !fallback.Enabled) return;
            fallback.Stop();
            if (mouseReady != enable)
            {
                var d = new InputDevice { Page = 1, Usage = 2, Flags = enable ? 0x100u : 1u,
                    Target = enable ? Handle : IntPtr.Zero };
                mouseReady = RegisterRawInputDevices(ref d, 1, (uint)Marshal.SizeOf(d)) && enable;
            }
            if (enable)
            {
                if (raw == IntPtr.Zero) raw = Marshal.AllocHGlobal(64);
                if (!escReady) escReady = RegisterHotKey(Handle, EscapeId, 0x4000, 27);
                if (!mouseReady || !escReady) fallback.Start();
            }
            else if (escReady)
            {
                if (IsHandleCreated) UnregisterHotKey(Handle, EscapeId);
                escReady = false;
            }
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            Listen(Visible);
            base.OnVisibleChanged(e);
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Visible) Listen(true);
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            Listen(false);
            base.OnHandleDestroyed(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Listen(false);
                fallback.Dispose();
                if (raw != IntPtr.Zero) { Marshal.FreeHGlobal(raw); raw = IntPtr.Zero; }
                ClearFonts();
            }
            base.Dispose(disposing);
        }
        void CheckOutside()
        {
            var point = PointToClient(Cursor.Position);
            if (ClientRectangle.Contains(point) && (Region == null || Region.IsVisible(point))) return;
            outside = true;
            outsidePoint = Cursor.Position;
            outsideTick = Environment.TickCount;
            Hide();
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == EscapeId && Visible) { Hide(); return; }
            if (m.Msg == 0x00FF && mouseReady && Visible && raw != IntPtr.Zero)
            {
                // RAWINPUTHEADER 后为 RAWMOUSE，偏移 4 处为 usButtonFlags。
                uint size = 64, header = (uint)(8 + 2 * IntPtr.Size);
                uint read = GetRawInputData(m.LParam, 0x10000003, raw, ref size, header);
                if (read <= 64 && read >= header + 6 && Marshal.ReadInt32(raw) == 0 &&
                    (Marshal.ReadInt16(raw, (int)header + 4) & 0x155) != 0) CheckOutside();
            }
            if (m.Msg == 0x007E && Visible) Hide();
            base.WndProc(ref m);
        }

        const int PanelWidth = 368, Header = 62, Pitch = 90, Footer = 42;
        List<Reading> rows = new List<Reading>();
        Rectangle area;
        Point anchor;
        float zoom;
        int page, perPage, hover = -1;
        DateTime updated;
        bool busy, failed;
        Font heading, label, small, number, action, glyph;
        int Px(int v) { return (int)Math.Round(v * zoom); }
        Rectangle Box(int x, int y, int w, int h) { return new Rectangle(Px(x), Px(y), Px(w), Px(h)); }
        Font Face(string family, int size, bool bold)
        {
            return new Font(family, size * zoom, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }
        void ClearFonts()
        {
            foreach (var f in new[] { heading, label, small, number, action, glyph }) if (f != null) f.Dispose();
        }
        public void AnchorTo(Point point)
        {
            anchor = point;
            area = Screen.FromPoint(point).WorkingArea;
            float scale = Math.Min(ScaleAt(this, area), Math.Min(area.Width / (float)PanelWidth, area.Height / 194f));
            if (zoom != scale)
            {
                ClearFonts();
                zoom = scale;
                heading = Face("Microsoft YaHei UI", 19, true);
                label = Face("Microsoft YaHei UI", 14, true);
                small = Face("Microsoft YaHei UI", 12, false);
                action = Face("Microsoft YaHei UI", 13, true);
                number = Face("Segoe UI", 21, true);
                glyph = Face("Segoe MDL2 Assets", 15, false);
            }
            perPage = Math.Max(1, Math.Min(6, (area.Height - Px(Header + Footer + 24)) / Px(Pitch)));
            page = 0;
            HoverAt(-1);
        }
        bool SameCards(List<Reading> values)
        {
            if (values.Count != rows.Count || values.Count == 0) return false;
            for (int i = 0; i < values.Count; i++)
            {
                Reading a = rows[i], b = values[i];
                if (a.Key != b.Key || a.Name != b.Name || a.Mode != b.Mode || a.Fresh != b.Fresh ||
                    a.Pct != b.Pct || a.Charging != b.Charging) return false;
            }
            return true;
        }
        public void Render(List<Reading> values, DateTime stamp, bool refreshing, bool error)
        {
            bool onlyTime = Visible && SameCards(values);
            rows = values;
            if (onlyTime) { SetStatus(stamp, refreshing, error); return; }
            page = Math.Min(page, Math.Max(0, (values.Count - 1) / perPage));
            Size size = new Size(Px(PanelWidth), Px(Header + Pitch * Math.Max(1, Math.Min(perPage, rows.Count)) + Footer));
            bool resize = Size != size;
            int x = anchor.X < area.Left + area.Width / 2 ? area.Left + Px(12) : area.Right - size.Width - Px(12);
            int y = anchor.Y < area.Top + area.Height / 2 ? area.Top + Px(12) : area.Bottom - size.Height - Px(12);
            Bounds = new Rectangle(Fit(area, size, x, y), size);
            if (resize || Region == null) RoundedWindow(this, Px(16));
            SetStatus(stamp, refreshing, error);
            Invalidate();
        }
        int BottomY { get { return Header + Pitch * Math.Max(1, Math.Min(perPage, rows.Count)); } }
        public void SetStatus(DateTime stamp, bool refreshing, bool error)
        {
            updated = stamp; busy = refreshing; failed = error;
            if (rows.Count == 0) Invalidate();
            else Invalidate(Box(0, BottomY, PanelWidth, Footer));
        }
        int Hit(Point p)
        {
            if (Box(267, 14, 84, 34).Contains(p)) return 10;
            if (!busy && Box(275, BottomY, 78, 34).Contains(p)) return 11;
            if (rows.Count > perPage)
            {
                if (page > 0 && Box(166, BottomY, 30, 32).Contains(p)) return 12;
                if ((page + 1) * perPage < rows.Count && Box(235, BottomY, 30, 32).Contains(p)) return 13;
            }
            for (int i = 0; i < perPage && page * perPage + i < rows.Count; i++)
                if (Box(14, Header + Pitch * i, 340, 82).Contains(p)) return i;
            return -1;
        }
        void HoverAt(int next)
        {
            if (hover == next) return;
            hover = next;
            Cursor = hover < 0 ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e) { HoverAt(Hit(e.Location)); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { HoverAt(-1); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int hit = Hit(e.Location);
            if (hit >= 0 && hit < perPage && (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right))
                OnManage(rows[page * perPage + hit]);
            else if (e.Button == MouseButtons.Left)
            {
                if (hit == 10) OnAdd();
                if (hit == 11) OnRefresh();
                if (hit == 12 || hit == 13) { page += hit == 12 ? -1 : 1; HoverAt(Hit(e.Location)); Invalidate(); }
            }
        }
        void Draw(Graphics g, string text, Font font, Color color, Rectangle box, TextFormatFlags align = TextFormatFlags.Left)
        {
            TextRenderer.DrawText(g, text, font, box, color, align | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
        string DeviceGlyph(Reading r)
        {
            if (r.Mode == "蓝牙") return "\uE702";
            if (r.Key == "3837:1001" || r.Key == "41E4:2203" || r.Name.Contains("键盘")) return "\uE765";
            if (r.Name.Contains("接收器")) return "\uE88E";
            if (r.Name.Contains("鼠标")) return "\uE962";
            return "\uE772";
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (heading == null) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            const TextFormatFlags center = TextFormatFlags.HorizontalCenter;
            if (e.ClipRectangle.Top < Px(BottomY))
            {
                Draw(g, Text, heading, Ink, Box(20, 12, 100, 36));
                Fill(g, Box(108, 20, 40, 22), Px(10), Surface);
                Draw(g, rows.Count + " 台", small, Muted, Box(108, 19, 40, 23), center);
                Fill(g, Box(267, 14, 84, 34), Px(10), hover == 10 ? Color.FromArgb(144, 247, 209) : Mint);
                Draw(g, "\uE710", glyph, Background, Box(280, 14, 18, 34), center);
                Draw(g, "添加", action, Background, Box(301, 13, 39, 34), center);
                if (rows.Count == 0)
                {
                    Fill(g, Box(14, Header, 340, 82), Px(12), Surface);
                    Draw(g, busy ? "正在读取设备电量…" : "暂未发现设备", label, Ink, Box(20, Header + 14, 328, 26), center);
                    Draw(g, "唤醒鼠标或键盘，再点刷新或添加", small, Muted, Box(20, Header + 42, 328, 22), center);
                }
                for (int i = 0; i < perPage && page * perPage + i < rows.Count; i++)
                {
                    var r = rows[page * perPage + i];
                    int y = Header + Pitch * i;
                    var c = !r.Fresh ? Muted : r.Pct <= LOW_PCT ? Coral : r.Pct <= 50 ? Gold : Mint;
                    Fill(g, Box(14, y, 340, 82), Px(12), hover == i ? Color.FromArgb(42, 50, 64) : Surface);
                    if (r.StatusOnly)
                    {
                        Fill(g, Box(28, y + 23, 36, 36), Px(10), Color.FromArgb(48, 58, 73));
                        Draw(g, DeviceGlyph(r), glyph, Ink, Box(28, y + 23, 36, 36), center);
                        Draw(g, r.Name, label, Ink, Box(76, y + 17, 157, 24));
                        string note = r.Fresh ? "拔线后显示电量" : "暂无电量读数";
                        Draw(g, r.Mode + "  ·  " + note, small, Muted, Box(76, y + 42, 165, 21));
                        if (r.Fresh)
                        {
                            Fill(g, Box(239, y + 26, 80, 30), Px(15), Color.FromArgb(71, 56, 35));
                            DrawBolt(g, Box(250, y + 32, 12, 18), Gold, false);
                            Draw(g, "充电中", action, Gold, Box(267, y + 25, 48, 31), center);
                        }
                        else Draw(g, "休眠", action, Muted, Box(250, y + 25, 64, 31), TextFormatFlags.Right);
                        Draw(g, "\uE76C", glyph, Muted, Box(322, y + 23, 20, 36), center);
                        continue;
                    }
                    Fill(g, Box(28, y + 13, 36, 36), Px(10), Color.FromArgb(48, 58, 73));
                    Draw(g, DeviceGlyph(r), glyph, Ink, Box(28, y + 13, 36, 36), center);
                    Draw(g, r.Name, label, Ink, Box(76, y + 8, 175, 24));
                    string status = !r.Fresh ? "休眠 · 上次读数" : r.Charging == 1 ? "充电中 · 参考值" : r.Pct <= LOW_PCT ? "电量低" : "已连接";
                    Draw(g, r.Mode + "  ·  " + status, small, Muted, Box(76, y + 31, 184, 21));
                    Draw(g, r.Pct + "%", number, c, Box(252, y + 12, 65, 36), TextFormatFlags.Right);
                    Draw(g, "\uE76C", glyph, Muted, Box(322, y + 12, 20, 36), center);
                    Fill(g, Box(28, y + 61, 312, 6), Px(3), Color.FromArgb(59, 68, 83));
                    if (r.Pct > 0) Fill(g, Box(28, y + 61, Math.Max(3, (312 * r.Pct + 50) / 100), 6), Px(3), c);
                }
            }
            int b = BottomY;
            string statusText = busy ? "正在刷新…" : failed ? "读取失败，请重试" :
                updated == DateTime.MinValue ? "等待刷新" : "更新于 " + updated.ToString("HH:mm:ss");
            Draw(g, statusText, small, failed ? Coral : Muted, Box(20, b, 144, 31));
            if (rows.Count > perPage)
            {
                int count = (rows.Count + perPage - 1) / perPage;
                if (page > 0) Draw(g, "\uE76B", glyph, hover == 12 ? Mint : Muted, Box(166, b, 30, 32), center);
                Draw(g, (page + 1) + "/" + count, small, Ink, Box(196, b, 39, 32), center);
                if (page + 1 < count) Draw(g, "\uE76C", glyph, hover == 13 ? Mint : Muted, Box(235, b, 30, 32), center);
            }
            var accent = busy ? Muted : hover == 11 ? Ink : Mint;
            Draw(g, "\uE72C", glyph, accent, Box(286, b, 22, 32), center);
            Draw(g, "刷新", action, accent, Box(311, b, 34, 31), center);
        }
    }

    class Popup : Form
    {
        readonly float scale;
        readonly Font body, title;
        protected Rectangle Box(int x, int y, int w, int h)
        {
            return new Rectangle(Px(x), Px(y), Px(w), Px(h));
        }
        int Px(int value) { return (int)Math.Round(value * scale); }
        protected Popup(string caption, int height, Rectangle panel)
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Background;
            ForeColor = Ink;
            Text = caption;
            Rectangle area = Screen.FromRectangle(panel).WorkingArea;
            scale = Math.Min(ScaleAt(this, area), Math.Min(area.Height / (float)height, area.Width / 368f));
            body = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            title = new Font("Microsoft YaHei UI", 18 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            Font = body;
            ClientSize = new Size(Px(368), Px(height));
            Location = Fit(area, Size, panel.Right - Width, panel.Bottom - Height);
            RoundedWindow(this, Px(16));
            Caption(caption, 20, 13, 300, 34).Font = title;
            var close = MakeButton("×", 312, 14, 36, false);
            close.DialogResult = DialogResult.Cancel;
            close.Click += (s, e) => Close();
            CancelButton = close;
        }
        protected Label Caption(string text, int x, int y, int width, int height)
        {
            var l = new Label { Text = text, Bounds = Box(x, y, width, height), UseMnemonic = false,
                AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = y == 13 ? Ink : Muted };
            Controls.Add(l);
            return l;
        }
        protected TextBox Input(int x, int y, int width)
        {
            var box = new TextBox { Bounds = Box(x, y, width, 28), MaxLength = 64, BackColor = Surface,
                ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(box);
            return box;
        }
        protected Button MakeButton(string text, int x, int y, int width, bool primary)
        {
            var b = new Button { Text = text, Bounds = Box(x, y, width, 32), FlatStyle = FlatStyle.Flat,
                ForeColor = primary ? Background : Ink, BackColor = primary ? Mint : Surface, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderSize = 0;
            using (var path = Round(b.ClientRectangle, Px(8))) b.Region = new Region(path);
            Controls.Add(b);
            return b;
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { body.Dispose(); title.Dispose(); }
        }
    }

    class RenameForm : Popup
    {
        public bool Removed;
        public string NewName;
        public RenameForm(Reading row, Rectangle panel) : base("设备详情", 272, panel)
        {
            string product = string.IsNullOrEmpty(row.Detail) ? row.Name : row.Detail;
            Caption(product, 20, 55, 328, 24);
            string id = row.Mode == "蓝牙" ? "蓝牙" : row.Key + "  ·  " + row.Mode;
            Caption(id + "  ·  " + row.Power + "  ·  " + row.LastOk.ToString("HH:mm:ss"), 20, 80, 328, 23);
            Caption("显示名称", 20, 115, 328, 22);
            var input = Input(20, 143, 328);
            input.Text = row.Name;
            Caption("清空名称可恢复默认显示", 20, 173, 328, 22);
            var save = MakeButton("保存", 254, 218, 94, true);
            AcceptButton = save;
            var cancel = MakeButton("取消", 168, 218, 78, false);
            cancel.DialogResult = DialogResult.Cancel;
            var remove = MakeButton("移除设备", 20, 218, 94, false);
            remove.ForeColor = Coral;
            save.Click += (s, e) => {
                NewName = input.Text.Trim();
                if (SetCustom(row.Key, NewName)) DialogResult = DialogResult.OK;
                else MessageBox.Show(this, "无法写入 devices.txt，请检查目录权限。", Text);
            };
            remove.Click += (s, e) => {
                string note = row.Mode == "蓝牙" ? "重启程序后会恢复显示。" : "可以通过添加设备重新扫描恢复。";
                if (MessageBox.Show(this, "移除「" + row.Name + "」？\n" + note, Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                if (!IgnoreDevice(row.Key)) { MessageBox.Show(this, "未能保存，请检查目录权限。", Text); return; }
                Removed = true;
                DialogResult = DialogResult.OK;
            };
            Shown += (s, e) => { input.Focus(); input.SelectAll(); };
        }
    }

    class AddDeviceForm : Popup
    {
        ListBox list;
        TextBox name;
        Button scan, add;
        Label status;
        List<Candidate> choices = new List<Candidate>();
        volatile bool cancelled;

        public AddDeviceForm(Rectangle panel, Action refresh) : base("添加设备", 368, panel)
        {
            Caption("请先唤醒设备。蓝牙设备配对后会自动显示。", 20, 52, 328, 25);
            scan = MakeButton("开始扫描", 20, 89, 92, false);
            status = Caption("扫描有线和 2.4G 设备", 123, 89, 225, 32);
            list = new ListBox { Bounds = Box(20, 134, 328, 110), IntegralHeight = false, HorizontalScrollbar = true,
                BackColor = Surface, ForeColor = Ink, BorderStyle = BorderStyle.None };
            Controls.Add(list);
            Caption("名称", 20, 257, 46, 25);
            name = Input(68, 258, 280);
            add = MakeButton("确认添加", 238, 314, 110, true);
            add.Enabled = false;
            list.SelectedIndexChanged += (s, e) => {
                int i = list.SelectedIndex;
                add.Enabled = i >= 0 && i < choices.Count;
                name.Text = add.Enabled ? choices[i].Name : "";
            };
            scan.Click += (s, e) => DoScan();
            add.Click += (s, e) => {
                int i = list.SelectedIndex;
                if (i < 0 || i >= choices.Count) return;
                string value = name.Text.Trim();
                if (!SetCustom(choices[i].VidPid, value.Length > 0 ? value : choices[i].Name))
                { status.Text = "写入失败，请检查目录权限"; return; }
                refresh();
                status.Text = "已添加，可关闭窗口";
                add.Enabled = false;
            };
            FormClosed += (s, e) => cancelled = true;
        }
        void DoScan()
        {
            scan.Enabled = false;
            add.Enabled = false;
            list.Items.Clear();
            name.Clear();
            status.Text = "正在准备扫描…";
            ThreadPool.QueueUserWorkItem(_ => {
                List<Candidate> result = null;
                try
                {
                    lock (ioGate)
                    {
                        if (cancelled) return;
                        result = ScanCandidates(msg => Post(this, () => status.Text = msg), () => cancelled);
                    }
                }
                catch (Exception ex) { Log.W("扫描失败 " + ex.Message); }
                if (cancelled) return;
                Post(this, () => {
                    scan.Enabled = true;
                    scan.Text = "重新扫描";
                    if (result == null) { status.Text = "扫描失败，请重新连接设备"; return; }
                    choices = result;
                    if (choices.Count == 0) { status.Text = "未找到，请唤醒或切换模式"; return; }
                    status.Text = "找到 " + choices.Count + " 台设备";
                    foreach (var c in choices)
                        list.Items.Add((c.Exists ? "已知  " : "新设备  ") + c.Name + "    " + c.Power + "    " + c.VidPid + "  " + c.Proto);
                    list.SelectedIndex = 0;
                });
            });
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (Array.IndexOf(args, "--console") >= 0)
        {
            try { AttachConsole(0xFFFFFFFF); } catch { }
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            InitModels();
            var list = Poll().Results;
            Console.WriteLine("BatteryTray 探测结果 " + DateTime.Now.ToString("HH:mm:ss"));
            if (list.Count == 0) Console.WriteLine("(本轮未读到任何设备)");
            foreach (var r in list)
                Console.WriteLine(string.Format("  {0}  {1}  {2}  充电={3}  [{4}]", r.Name, r.StatusOnly ? "充电中（电量未知）" : r.Pct + "%", r.Mode, r.Charging == 1 ? "是" : (r.Charging == 0 ? "否" : "未知"), r.Key));
            return;
        }
        using (var wi = System.Security.Principal.WindowsIdentity.GetCurrent())
        {
            if (!new System.Security.Principal.WindowsPrincipal(wi).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            {
                try
                {
                    if (Array.IndexOf(args, "--elevated") >= 0) throw new InvalidOperationException("未获得管理员权限。");
                    var start = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, "--elevated");
                    start.UseShellExecute = true;
                    start.Verb = "runas";
                    using (System.Diagnostics.Process.Start(start)) { }
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    MessageBox.Show(ex.NativeErrorCode == 1223 ? "已取消授权，外设电量未启动。" : ex.Message, "外设电量");
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "外设电量"); }
                return;
            }
        }
        bool created;
        using (var mutex = new Mutex(false, "BatteryTray_SingleInstance_MchoseAtk", out created))
        {
            if (!created) { MessageBox.Show("BatteryTray 已在运行中。", "外设电量", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            Log.Init();
            Log.W("启动 v" + BuildInfo.Version + " (管理员, pid=" + System.Diagnostics.Process.GetCurrentProcess().Id + ")");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var app = new TrayApp()) Application.Run(app);
        }
    }
}
