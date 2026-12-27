@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
set "FLAGS=/nologo /codepage:65001 /langversion:5 /optimize+ /platform:x64"
"%CSC%" %FLAGS% /target:winexe /win32manifest:src\batterytray.manifest /out:BatteryTray.exe src\Version.cs src\BatteryTray.cs /r:System.Windows.Forms.dll /r:System.Drawing.dll
if errorlevel 1 exit /b 1
"%CSC%" %FLAGS% /out:HidScan.exe src\HidScan.cs
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -NonInteractive -Command "Get-Item BatteryTray.exe | ForEach-Object { Write-Host $_.Name $_.VersionInfo.FileVersion $_.Length bytes }"
exit /b %errorlevel%
