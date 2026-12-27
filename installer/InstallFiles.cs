using System;
using System.Diagnostics;
using System.IO;

static class InstallFiles
{
    public static void StopTray(string folder)
    {
        string target = Path.GetFullPath(Path.Combine(folder, "BatteryTray.exe"));
        foreach (var process in Process.GetProcessesByName("BatteryTray"))
        using (process)
        {
            try
            {
                if (!string.Equals(process.MainModule.FileName, target, StringComparison.OrdinalIgnoreCase)) continue;
                process.Kill();
                if (!process.WaitForExit(3000)) throw new IOException("请先退出正在运行的外设电量。");
            }
            catch (InvalidOperationException) { } // 进程已退出
        }
    }
}
