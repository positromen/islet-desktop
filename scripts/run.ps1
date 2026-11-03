<#
.SYNOPSIS
  Builds Islet (Debug) and starts it detached. Stops a running copy first.
.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/run.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File scripts/run.ps1 -Arguments '--open-settings'
#>
param(
    [string[]]$Arguments = @(),
    [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'src\Islet.App\bin\Debug\net10.0-windows10.0.22621.0\Islet.exe'

& (Join-Path $PSScriptRoot 'stop.ps1') -Quiet

if (-not $NoBuild) {
    dotnet build (Join-Path $root 'src\Islet.App\Islet.App.csproj') -c Debug --nologo -v q -clp:ErrorsOnly
    if ($LASTEXITCODE -ne 0) { Write-Error "Build failed (exit $LASTEXITCODE)"; exit $LASTEXITCODE }
}
if (-not (Test-Path $exe)) { Write-Error "Not built yet: $exe"; exit 1 }

if ($Arguments.Count -gt 0) {
    $process = Start-Process -FilePath $exe -ArgumentList $Arguments -PassThru
} else {
    $process = Start-Process -FilePath $exe -PassThru
}
Write-Output "Islet started (pid $($process.Id))"
