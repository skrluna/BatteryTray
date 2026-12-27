# Compile the test entry point separately. Never touch the installed configuration or query HID devices.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path ([IO.Path]::GetTempPath()) ('BatteryTray-test-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir
$exe = Join-Path $dir 'Smoke.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location -LiteralPath $root
try {
    & $compiler /nologo /codepage:65001 /langversion:5 /platform:x64 /optimize+ /main:TestEntry "/out:$exe" /win32manifest:src\batterytray.manifest src\BatteryTray.cs src\Version.cs tests\Smoke.cs /r:System.Drawing.dll /r:System.Windows.Forms.dll
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Test failed' }
}
finally {
    Pop-Location
    foreach ($file in @($exe, (Join-Path $dir 'devices.txt'))) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    if (!(Get-ChildItem -LiteralPath $dir -Force)) { Remove-Item -LiteralPath $dir }
}
