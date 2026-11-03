<#
.SYNOPSIS
  Asks a running Islet to quit (Islet.exe --quit), then force-stops it after 5 seconds.
#>
param([switch]$Quiet)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'src\Islet.App\bin\Debug\net10.0-windows10.0.22621.0\Islet.exe'

$running = @(Get-Process -Name 'Islet' -ErrorAction SilentlyContinue)
if ($running.Count -eq 0) {
    if (-not $Quiet) { Write-Output 'Islet is not running' }
    exit 0
}

if (Test-Path $exe) {
    Start-Process -FilePath $exe -ArgumentList '--quit' -Wait
}

$deadline = (Get-Date).AddSeconds(5)
while ((Get-Date) -lt $deadline -and @(Get-Process -Name 'Islet' -ErrorAction SilentlyContinue).Count -gt 0) {
    Start-Sleep -Milliseconds 200
}

$left = @(Get-Process -Name 'Islet' -ErrorAction SilentlyContinue)
if ($left.Count -gt 0) {
    $left | Stop-Process -Force
    Write-Output "Islet didn't quit in 5 s; force-stopped $($left.Count) process(es)"
} else {
    Write-Output 'Islet quit'
}
