# Download the pinned release, check its SHA-256 and run the installer from the reviewed checkout.
[CmdletBinding()]
param([string]$Destination,[switch]$InstallDotNet,[switch]$Shortcut,[switch]$Launch)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$version = '0.1.0'
$url = "https://github.com/caix42088-spec/WindowSill/releases/download/v$version"
$zip = "WindowSill-$version-win-x64.zip"
$work = Join-Path ([IO.Path]::GetTempPath()) ("WindowSill-download-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work
Invoke-WebRequest -UseBasicParsing -Uri "$url/SHA256SUMS.txt" -OutFile "$work\sums.txt"
$checksums = @(Get-Content -LiteralPath "$work\sums.txt" | Where-Object { $_ -match ('^[a-fA-F0-9]{64}  '+[regex]::Escape($zip)+'$') })
if ($checksums.Count -ne 1) { throw 'Release checksum missing or ambiguous.' }
Invoke-WebRequest -UseBasicParsing -Uri "$url/$zip" -OutFile "$work\$zip"
if ((Get-FileHash -LiteralPath "$work\$zip" -Algorithm SHA256).Hash -ne $checksums[0].Substring(0,64)) { throw 'Release checksum mismatch.' }
Expand-Archive -LiteralPath "$work\$zip" -DestinationPath "$work\release"
# Use the local, reviewed installer. Reject a mismatch between checkout and release.
$installer = Join-Path $PSScriptRoot '..\Install.ps1'
$downloaded = "$work\release\Install.ps1"
if (([IO.File]::ReadAllText($installer) -replace "\r\n","\n") -cne ([IO.File]::ReadAllText($downloaded) -replace "\r\n","\n")) { throw 'Release installer differs from the checkout.' }
& $installer -PackageDirectory "$work\release" @PSBoundParameters
