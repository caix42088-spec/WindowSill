# Download the pinned release, check its SHA-256 and run the installer from the reviewed checkout.
[CmdletBinding()]
param([string]$Destination,[switch]$InstallDotNet,[switch]$Shortcut,[switch]$Launch)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$version = '0.2.0'
$url = "https://github.com/caix42088-spec/WindowSill/releases/download/v$version"
$zip = "WindowSill-$version-win-x64.zip"
$work = Join-Path ([IO.Path]::GetTempPath()) ("WindowSill-download-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work
# Pin the reviewed release. A transport failure can use the GitHub API mirror.
# A digest mismatch always stops installation. Never send credentials to the download URL.
$expected = 'c957a884fee394fd06a97a449077fcd2307bc46924c2cb9c2f297688e60d506a'
$api = 'https://api.github.com/repos/caix42088-spec/WindowSill/releases/assets/913643054'
$archive = Join-Path $work $zip
$curl = Join-Path $env:SystemRoot 'System32\curl.exe'
$received = $false
foreach ($uri in @("$url/$zip",$api)) {
    try {
        if (Test-Path -LiteralPath $curl) {
            & $curl --disable --fail --silent --show-error --location --connect-timeout 8 --max-time 60 --proto '=https' --proto-redir '=https' --header 'Accept: application/octet-stream' --output $archive $uri
            if ($LASTEXITCODE -ne 0) { throw 'Transport error.' }
        } else {
            Invoke-WebRequest -UseBasicParsing -TimeoutSec 60 -Headers @{Accept='application/octet-stream'} -Uri $uri -OutFile $archive
        }
        $received = $true
        break
    } catch { Write-Warning "Could not download from $uri" }
}
if (!$received) { throw 'GitHub download unavailable. See AGENTS.md for source installation.' }
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) { throw 'Release checksum mismatch.' }
Expand-Archive -LiteralPath "$work\$zip" -DestinationPath "$work\release"
# Use the local, reviewed installer. Reject a mismatch between checkout and release.
$installer = Join-Path $PSScriptRoot '..\Install.ps1'
$downloaded = "$work\release\Install.ps1"
if (([IO.File]::ReadAllText($installer) -replace "\r\n","\n") -cne ([IO.File]::ReadAllText($downloaded) -replace "\r\n","\n")) { throw 'Release installer differs from the checkout.' }
& $installer -PackageDirectory "$work\release" @PSBoundParameters
