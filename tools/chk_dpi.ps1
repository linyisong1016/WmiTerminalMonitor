Add-Type @"
using System;
using System.Runtime.InteropServices;
public class D {
  [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
  [DllImport("gdi32.dll")] public static extern int GetDeviceCaps(IntPtr h, int i);
}
"@
$dc = [D]::GetDC([IntPtr]::Zero)
$logpx = [D]::GetDeviceCaps($dc, 88)
$deskW = [D]::GetDeviceCaps($dc, 8)
$deskH = [D]::GetDeviceCaps($dc, 10)
"LOGPIXELX=$logpx DESKTOPW=$deskW DESKTOPH=$deskH SCALE=$([int]($logpx/96*100))%"
# 检查发布版 exe 的 DPI 感知声明（默认取被检查脚本所在仓库的发布目录）
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root "src\Wtm.App\bin\Release\net10.0-windows10.0.26100.0\win-x64\Wtm.App.exe"
if (-not (Test-Path $exe)) { $exe = Join-Path $root "dist\Wtm.App-win-x64\Wtm.App.exe" }
if (Test-Path $exe) {
  $bytes = [System.IO.File]::ReadAllBytes($exe)
  $text = [System.Text.Encoding]::ASCII.GetString($bytes)
  if ($text.Contains("PerMonitorV2")) { "EXE_MANIFEST: PerMonitorV2 found" }
  elseif ($text.Contains("dpiAware")) { "EXE_MANIFEST: dpiAware (legacy) found" }
  else { "EXE_MANIFEST: no dpi declaration found" }
}
