<#
.SYNOPSIS
  Publishes isletctl.exe as NativeAOT (Release, win-x64).
.NOTES
  vcvarsall.bat calls vswhere.exe through PATH; without the VS Installer folder on PATH its
  "not recognized" error ends up in the linker command and the native link fails.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if (Test-Path $installer) { $env:PATH = "$installer;$env:PATH" }

dotnet publish (Join-Path $root 'src\Islet.Cli\Islet.Cli.csproj') -c Release -r win-x64 -warnaserror --nologo -v q -clp:ErrorsOnly
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$exe = Join-Path $root 'src\Islet.Cli\bin\Release\net10.0-windows\win-x64\publish\isletctl.exe'
Write-Output ("Published {0} ({1:N2} MB)" -f $exe, ((Get-Item $exe).Length / 1MB))
