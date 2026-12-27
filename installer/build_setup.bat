@echo off
setlocal
cd /d "%~dp0" || exit /b 1
call ..\build.bat
if errorlevel 1 exit /b 1
cd /d "%~dp0" || exit /b 1
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
set "FLAGS=/nologo /codepage:65001 /langversion:5 /optimize+ /platform:x64 /target:winexe"
"%CSC%" %FLAGS% /win32manifest:setup.manifest /out:Uninstall.exe InstallFiles.cs ..\src\Version.cs Uninstall.cs /r:System.Windows.Forms.dll
if errorlevel 1 exit /b 1
"%CSC%" %FLAGS% /win32manifest:setup.manifest /out:..\BatteryTraySetup.exe InstallFiles.cs ..\src\Version.cs Installer.cs /res:..\BatteryTray.exe,BatteryTray.exe /res:Uninstall.exe,Uninstall.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll
if errorlevel 1 exit /b 1
echo BUILD_OK BatteryTraySetup.exe
