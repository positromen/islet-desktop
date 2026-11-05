<#
.SYNOPSIS
  Builds the Islet installer and update package with Velopack (PLT-12).
.DESCRIPTION
  1. Publishes Islet (Release, win-x64, self-contained) stamped with -Version.
  2. Adds isletctl.exe (NativeAOT, scripts/publish-cli.ps1) and the optional sensor helper, which
     shares Islet's folder and runtime (published first, so Islet's own files win where they overlap;
     they are the same or newer versions).
  3. Packs with vpk: artifacts\releases gets Islet-win-Setup.exe, the full .nupkg (and a delta
     when an older release sits in the same folder) and releases.win.json.
  Installing writes to %LOCALAPPDATA%\Islet.App; Islet's data stays in %LOCALAPPDATA%\Islet, so
  updates and reinstalls keep every setting.
  Publishing a release is a separate, deliberate step (see docs/RELEASING.md).
.EXAMPLE
  ./scripts/package.ps1 -Version 0.2.0
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$')][string]$Version
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$publish = Join-Path $root 'artifacts\publish'
$releases = Join-Path $root 'artifacts\releases'

if (Test-Path $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
New-Item -ItemType Directory -Force $publish, $releases | Out-Null

Write-Output 'Publishing the sensor helper'
dotnet publish (Join-Path $root 'src\Islet.SensorHelper\Islet.SensorHelper.csproj') -c Release -r win-x64 --self-contained `
    "-p:Version=$Version" -o $publish --nologo -v q -clp:ErrorsOnly
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Output "Publishing Islet $Version"
dotnet publish (Join-Path $root 'src\Islet.App\Islet.App.csproj') -c Release -r win-x64 --self-contained `
    "-p:Version=$Version" -o $publish -warnaserror --nologo -v q -clp:ErrorsOnly
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Output 'Publishing isletctl (NativeAOT)'
& (Join-Path $PSScriptRoot 'publish-cli.ps1')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item (Join-Path $root 'src\Islet.Cli\bin\Release\net10.0-windows\win-x64\publish\isletctl.exe') $publish

Write-Output 'Packing with Velopack'
Push-Location $root
try {
    dotnet tool restore | Out-Null
    dotnet vpk pack --packId Islet.App --packVersion $Version --packDir $publish --mainExe Islet.exe `
        --packTitle Islet --packAuthors 'Siddhesh Sakle' --icon (Join-Path $root 'src\Islet.App\Assets\islet.ico') `
        --outputDir $releases
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}

Get-ChildItem $releases | Where-Object Name -Like "*$Version*" | ForEach-Object {
    Write-Output ("{0,-48} {1,8:N1} MB" -f $_.Name, ($_.Length / 1MB))
}
