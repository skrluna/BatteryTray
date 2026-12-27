// Uninstall.cs - 外设电量托盘卸载器 (随安装包释放到安装目录)
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

class Uninst
{
    [STAThread]
    static int Main()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        var r = MessageBox.Show("卸载 外设电量托盘 BatteryTray？\r\n\r\n将删除程序文件、登录自启计划任务和快捷方式，保留设备配置和日志。",
            "卸载 外设电量托盘", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        if (r != DialogResult.OK) return 1;
        try
        {
            InstallFiles.StopTray(dir);
            File.Delete(Path.Combine(dir, "BatteryTray.exe"));
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "卸载失败"); return 1; }
        try { Run("schtasks.exe", "/Delete /TN BatteryTray /F"); } catch (Exception) {}
        try { Microsoft.Win32.Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\BatteryTray", false); } catch (Exception) {}
        try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "BatteryTray.lnk")); } catch (Exception) {}
        try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "BatteryTray.lnk")); } catch (Exception) {}
        // 等本进程退出后只移除卸载器。目录非空时保留全部其他文件。
        try
        {
            string shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var pi = new ProcessStartInfo(shell, "-NoProfile -NonInteractive -Command \"" +
                "Wait-Process -Id " + Process.GetCurrentProcess().Id + " -Timeout 15 -ErrorAction SilentlyContinue; " +
                "Remove-Item -LiteralPath $env:BT_UNINSTALL -ErrorAction Stop; " +
                "try { [IO.Directory]::Delete($env:BT_FOLDER, $false) } catch {}\"");
            pi.CreateNoWindow = true;
            pi.UseShellExecute = false;
            pi.WorkingDirectory = Environment.SystemDirectory;
            pi.EnvironmentVariables["BT_UNINSTALL"] = Application.ExecutablePath;
            pi.EnvironmentVariables["BT_FOLDER"] = dir;
            using (Process.Start(pi)) { }
        }
        catch (Exception) { MessageBox.Show("请在退出后手动删除 Uninstall.exe。", "卸载"); }
        return 0;
    }
    static void Run(string f, string a)
    {
        var p = Process.Start(new ProcessStartInfo(f, a) { CreateNoWindow = true, UseShellExecute = false });
        if (p != null) p.WaitForExit(8000);
    }
}
