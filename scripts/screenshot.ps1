<#
.SYNOPSIS
  Saves a PNG of the whole desktop, or of one window, to artifacts/screens/<Name>.png.
.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/screenshot.ps1 -Name settings -Title 'Islet settings'
#>
param(
    [Parameter(Mandatory = $true)][string]$Name,
    [string]$Title,
    [int]$DelayMs = 300
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$outDir = Join-Path $root 'artifacts\screens'
New-Item -ItemType Directory -Force $outDir | Out-Null
$out = Join-Path $outDir ("$Name.png")

Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class IsletShot {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT rect, int size);
}
'@

# Physical pixels, not scaled ones.
[IsletShot]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
Start-Sleep -Milliseconds $DelayMs

if ($Title) {
    $hwnd = [IsletShot]::FindWindow($null, $Title)
    if ($hwnd -eq [IntPtr]::Zero) { Write-Error "No window titled '$Title'"; exit 1 }
    $rect = New-Object IsletShot+RECT
    $hr = [IsletShot]::DwmGetWindowAttribute($hwnd, 9, [ref]$rect, 16)  # DWMWA_EXTENDED_FRAME_BOUNDS
    if ($hr -ne 0) { Write-Error "DwmGetWindowAttribute failed: 0x$('{0:X8}' -f $hr)"; exit 1 }
    $x = $rect.Left; $y = $rect.Top; $w = $rect.Right - $rect.Left; $h = $rect.Bottom - $rect.Top
} else {
    $x = [IsletShot]::GetSystemMetrics(76); $y = [IsletShot]::GetSystemMetrics(77)
    $w = [IsletShot]::GetSystemMetrics(78); $h = [IsletShot]::GetSystemMetrics(79)
}

$bitmap = New-Object System.Drawing.Bitmap($w, $h)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
try {
    $graphics.CopyFromScreen($x, $y, 0, 0, $bitmap.Size)
    $bitmap.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
} finally {
    $graphics.Dispose(); $bitmap.Dispose()
}
Write-Output "Saved $out ($w x $h)"
