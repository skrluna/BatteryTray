using System;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
partial class BatteryTray
{
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr h, uint flags);
    static void Assert(bool pass, string test)
    {
        if (!pass) throw new Exception(test);
    }
    static Reading Sample(int pct, Reading old = null, int charging = -1)
    {
        var r = new Reading { Name = "无线鼠标", Key = "1234:0001", Mode = "2.4G", LastOk = DateTime.Today.AddHours(12), Fresh = true, Pct = pct, Charging = charging };
        r.Merge(old);
        return r;
    }
    static void Save(Form f, string file)
    {
        using (var bmp = new Bitmap(f.Width, f.Height))
        {
            f.DrawToBitmap(bmp, f.ClientRectangle);
            if (Environment.GetEnvironmentVariable("BATTERYTRAY_PREVIEW") == "1") bmp.Save(file + ".png");
        }
    }
    class TestPanel : InfoForm
    {
        public void ClickAt(int x, int y) { OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)); }
    }
    static void TestCharging()
    {
        const string id = "41E4:2004";
        var wired = new Reading { Key = "41E4:2203", Pct = 50, Charging = 1, Fresh = true };
        Assert(wired.Power == "充电中", "wired placeholder");
        var packet = new byte[] { 0x13, 0x4A, 1, 0, 2, 0x32, 0x10 };
        var result = ParseG87(packet, id);
        Assert(result.Ok && result.Pct == 50 && result.Charging == 1, "wireless charge flag");
        Assert(ParseG87(packet, "41E4:2001").Charging == -1, "unrelated model");
        Assert(ParseG87(new byte[] { 0x13, 0x4A, 1, 0, 2, 50 }, id).Charging == -1, "short report");
        var charging = new Reading { Key = id, Pct = result.Pct, Charging = result.Charging, Fresh = true };
        Assert(charging.Power == "充电中" && !charging.ShouldNotify(), "charge only");
        Assert(charging.Sleeping().Power == "休眠", "no stale charging");
        bool bolt, stale;
        var list = new List<Reading> { charging };
        Assert(TrayPower(list, out bolt, out stale) == -1 && bolt && !stale, "no fake fill");
        list.Add(Sample(69));
        Assert(TrayPower(list, out bolt, out stale) == 69 && bolt, "other device");
        list.Add(Sample(8));
        Assert(TrayPower(list, out bolt, out stale) == 8 && bolt, "low battery priority");
        packet[6] = 0;
        result = ParseG87(packet, id);
        Assert(PowerText(id, result.Pct, result.Charging) == "50%", "real fifty");
        packet[5] = 0x5C;
        result = ParseG87(packet, id);
        var unplugged = new Reading { Key = id, Pct = result.Pct, Charging = result.Charging, Fresh = true };
        unplugged.Merge(charging);
        Assert(unplugged.Power == "92%" && result.Charging == 0, "unplug");
        list = new List<Reading> { unplugged, wired.Sleeping() };
        Assert(TrayPower(list, out bolt, out stale) == 92 && !bolt && !stale, "remove bolt after unplug");
        Assert(!Sample(50, null, 1).StatusOnly, "other protocols");
        Console.WriteLine("Charging tests PASS");
    }
    public static void Test()
    {
        if (System.IO.File.Exists(CustomPath())) throw new Exception("Run in an empty test directory.");
        InitModels();
        TestCharging();
        var r = Sample(70);
        Assert(!r.Sleeping().Fresh && r.Fresh, "sleep snapshot");
        Assert(Sample(71, r.Sleeping()).Pct == 71, "wake");
        Assert(SetCustom(r.Key, "键盘") && CustomName(r.Key) == "键盘", "rename");
        Assert(IgnoreDevice(r.Key) && IsIgnored(r.Key), "ignore");
        Assert(SetCustom(r.Key, "桌面键盘") && !IsIgnored(r.Key), "restore");
        Assert(SetCustom("BLE:TEST", "耳机"), "bluetooth name");
        customMtime = DateTime.MinValue;
        LoadCustom();
        Assert(CustomName("BLE:TEST") == "耳机" && CustomName(r.Key) == "桌面键盘", "reload");
        Assert(SetCustom(r.Key, "") && CustomName(r.Key) == null, "default name");
        for (int i=0; i<20; ++i)
        {
            r = Sample(i % 2 == 0 ? 71 : 70, r);
            Assert(r.Pct == 70, "jitter");
        }
        Assert(Sample(71, Sample(71,r)).Pct == 71,"confirmed");
        Assert(Sample(71,r,1).Pct == 71, "charge");
        r = Sample(20,Sample(21));
        Assert(r.Pct == 20 && r.ShouldNotify(),"low");
        r = Sample(19,r);
        Assert(!r.ShouldNotify(),"repeat");
        r = Sample(26,r);
        Assert(!r.ShouldNotify() && Sample(19,r).ShouldNotify(),"reset");
        Assert(Fit(new Rectangle(-1920, -50, 1920, 1080), new Size(368, 374), 0, 1050) == new Point(-368, 656),"monitor");
        var rows = new List<Reading>();
        r = Sample(70);
        rows.Add(r);
        rows.Add(new Reading { Key="41E4:2203",Name="机械键盘",Mode="有线",Pct=50,Charging=1,Fresh=true });
        rows.Add(new Reading { Key="BLE:SAMPLE",Name="蓝牙耳机",Mode="蓝牙",Pct=18,Charging=0,Fresh=true });
        using (var f = new TestPanel())
        {
            f.AnchorTo(Cursor.Position);
            f.Render(rows,r.LastOk,false,false);
            Save(f, "panel");
            using (var dialog = new RenameForm(r, f.Bounds))
                Assert(Screen.FromControl(f).WorkingArea.Contains(dialog.Bounds), "details position");
            using (var dialog = new AddDeviceForm(f.Bounds, () => {}))
                Assert(Screen.FromControl(f).WorkingArea.Contains(dialog.Bounds), "scan position");
            f.Render(new List<Reading>(),r.LastOk,false,false);
            Save(f,"empty");
            f.Render(rows,r.LastOk,false,false);
            int hits = 0;
            f.OnManage = row => { if (row.Key == r.Key) hits++; };
            f.ClickAt(f.Width/2, f.Width/4);
            Assert(hits == 1, "row");
            f.Location = new Point(-30000, -30000);
            for (int i=0; i<4; i++)
            {
                f.Show();
                Assert(f.Visible,"show");
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                bool raw = (bool)typeof(InfoForm).GetField("mouseReady",flags).GetValue(f);
                bool hotkey = (bool)typeof(InfoForm).GetField("escReady",flags).GetValue(f);
                Console.WriteLine("Raw mouse: " + raw + " / Esc registered: " + hotkey);
                SendMessage(f.Handle,0x312,(IntPtr)712,IntPtr.Zero);
                Assert(!f.Visible, "esc");
                Assert(!(bool)typeof(InfoForm).GetField("mouseReady",flags).GetValue(f), "mouse released");
                Assert(!(bool)typeof(InfoForm).GetField("escReady",flags).GetValue(f), "esc released");
            }
            f.Show();
            typeof(InfoForm).GetMethod("CheckOutside", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(f, null);
            Assert(!f.Visible, "outside click");
            for (int i=0;i<20;i++)rows.Add(r);
            f.Render(rows,r.LastOk,false,false);
            Assert(Screen.FromControl(f).WorkingArea.Contains(f.Bounds), "overflow");
            Console.WriteLine("Panel " + f.Size);
            using(var p = Process.GetCurrentProcess())
            {
                var h = p.Handle;
                var start = GetGuiResources(h,0);
                var t = Stopwatch.StartNew();
                for(int i=0;i<500;i++)f.Render(rows, r.LastOk,false,false);
                Assert(GetGuiResources(h,0) <= start + 2, "GDI growth");
                Console.WriteLine("500 layouts: " + t.ElapsedMilliseconds + " ms; GDI " + start + " -> " + GetGuiResources(h,0) + "; WS " + p.WorkingSet64);
            }
        }
        Console.WriteLine("PASS");
    }
}
class TestEntry
{
    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { BatteryTray.Test(); }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
    }
}
