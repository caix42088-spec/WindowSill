# Run only after the user has completed Live2D's download requirements.
# Returns one absolute DLL path. Does not start WindowSill or load the DLL.
[CmdletBinding(DefaultParameterSetName='Download')]
param(
    [Parameter(ParameterSetName='Download')][switch]$OfficialDownloadConfirmed,
    [Parameter(ParameterSetName='Local',Mandatory)][string]$SdkZip
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$page = 'https://www.live2d.com/zh-CHS/sdk/download/native/'
$url = 'https://cubism.live2d.com/sdk-native/bin/CubismSdkForNative-5-r.5.zip'
$target = 'Core/dll/windows/x86_64/Live2DCubismCore.dll'
if (!$SdkZip -and !$OfficialDownloadConfirmed) {
    throw "Review $page and complete Live2D's requirements first. Use -SdkZip with your official ZIP, or -OfficialDownloadConfirmed only after explicit confirmation."
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$temp = $null
try {
    if ($SdkZip) {
        $archive = (Get-Item -LiteralPath $SdkZip).FullName
    } else {
        $temp = [IO.Path]::GetTempFileName()
        $archive = $temp
        try {
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $archive -MaximumRedirection 0 -TimeoutSec 180
        } catch {
            throw "Official download failed. Download the Native SDK at $page and use -SdkZip. $($_.Exception.Message)"
        }
    }
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        $entries = @($zip.Entries | Where-Object {
            ('/' + $_.FullName.Replace('\','/')).EndsWith('/' + $target, [StringComparison]::OrdinalIgnoreCase)
        })
        if ($entries.Count -ne 1 -or $entries[0].Length -gt 64MB) {
            throw "Expected one Windows x64 $target in the official Native SDK. See $page"
        }
        # Ignore archive paths and all other entries, including x86 and UWP variants.
        $stream = $entries[0].Open()
        try {
            $reader = [IO.BinaryReader]::new($stream)
            $bytes = $reader.ReadBytes([int]$entries[0].Length)
            if ($bytes.Length -ne $entries[0].Length -or $stream.ReadByte() -ne -1) { throw 'Invalid DLL size.' }
        } finally { $stream.Dispose() }
    } finally { $zip.Dispose() }
} finally {
    if ($temp) { [IO.File]::Delete($temp) }
}
if ($bytes.Length -lt 64 -or [BitConverter]::ToUInt16($bytes,0) -ne 0x5a4d) { throw 'Missing DOS header.' }
$pe = [BitConverter]::ToInt32($bytes,60)
if ($pe -lt 64 -or $pe -gt ($bytes.Length - 26) -or
    [BitConverter]::ToUInt32($bytes,$pe) -ne 0x4550 -or
    [BitConverter]::ToUInt16($bytes,$pe+4) -ne 0x8664 -or
    !([BitConverter]::ToUInt16($bytes,$pe+22) -band 0x2000) -or
    [BitConverter]::ToUInt16($bytes,$pe+24) -ne 0x20b) {
    throw 'Expected a Windows x64 DLL.'
}
$sha = [Security.Cryptography.SHA256]::Create()
try { $hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','') }
finally { $sha.Dispose() }
$dir = Join-Path $env:LOCALAPPDATA "WindowSill\CubismCore\$hash"
$null = [IO.Directory]::CreateDirectory($dir)
$dll = Join-Path $dir 'Live2DCubismCore.dll'
if (![IO.File]::Exists($dll)) {
    $outFile = [IO.File]::Open($dll,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try { $outFile.Write($bytes,0,$bytes.Length) } finally { $outFile.Dispose() }
}
if ((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -ne $hash) {
    throw "Unexpected local file. Refusing to overwrite: $dll"
}
Write-Output $dll
