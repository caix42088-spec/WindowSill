# Per-user installer for Windows PowerShell 5.1 and PowerShell 7.
[CmdletBinding()]
param(
    [string]$Destination,
    [string]$PackageDirectory,
    [switch]$InstallDotNet,
    [switch]$Shortcut,
    [switch]$Launch
)
$ErrorActionPreference = 'Stop'
$version = '0.2.2'
if ($env:OS -ne 'Windows_NT' -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64' -or ![Environment]::Is64BitProcess) {
    throw 'Use x64 PowerShell on Windows x64.'
}
if (!$Destination) { $Destination = Join-Path $env:LOCALAPPDATA "Programs\WindowSill\$version" }
$Destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$hostExe = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
if (!(Test-Path -LiteralPath $hostExe)) {
    $found = Get-Command dotnet.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) { $hostExe = $found.Source }
}
if (!$PackageDirectory) { $PackageDirectory = $PSScriptRoot }
$build = !(Test-Path -LiteralPath "$PackageDirectory\WindowSill.exe")
function Test-WindowSillDotNet {
    if (!(Test-Path -LiteralPath $hostExe -PathType Leaf)) { return $false }
    if (!(& $hostExe --list-runtimes | Where-Object { $_ -match '^Microsoft.WindowsDesktop.App 8\.0\.\d+ ' })) { return $false }
    if ($build -and !(& $hostExe --list-sdks | Where-Object { $_ -match '^8\.0\.\d+ ' })) { return $false }
    return $true
}
if (!(Test-WindowSillDotNet)) {
    $package = if ($build) { 'Microsoft.DotNet.SDK.8' } else { 'Microsoft.DotNet.DesktopRuntime.8' }
    if (!$InstallDotNet -or !(Get-Command winget.exe -ErrorAction SilentlyContinue)) {
        throw "Install $package x64 from https://dotnet.microsoft.com/download/dotnet/8.0 or rerun with -InstallDotNet and WinGet."
    }
    & winget.exe install --id $package --exact --source winget --architecture x64
    if ($LASTEXITCODE -ne 0) { throw "WinGet could not install $package. Check the installer result and retry." }
    $hostExe = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
    if (!(Test-WindowSillDotNet)) { throw 'Required .NET 8 components missing after WinGet. Restart PowerShell and retry.' }
}
$temp = Join-Path ([IO.Path]::GetTempPath()) ("WindowSill-" + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $temp
$compiled = $PackageDirectory
if ($build) {
    $compiled = Join-Path $temp 'build'
    Push-Location -LiteralPath $PSScriptRoot
    try {
        & $hostExe publish desktop/WindowSill.csproj --no-self-contained -c Release --nologo -o $compiled
        if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    } finally { Pop-Location }
}
$app = @('WindowSill.exe','WindowSill.dll','WindowSill.deps.json','WindowSill.runtimeconfig.json')
$docs = @('LICENSE','README.md','desktop\ShianLipSync.lua','docs\setup.md','docs\sparrow.png','docs\night.png','docs\audition.png','scripts\Run-WithModels.ps1','scripts\Get-CubismCore.ps1','AGENTS.md','Install.ps1')
$files = @{}
foreach ($item in ($app + $docs)) {
    $origin = if ($app -contains $item) { $compiled } else { $PackageDirectory }
    $path = Join-Path $origin $item
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing file: $item" }
    $files[$item] = $path
}
$exe = Join-Path $Destination 'WindowSill.exe'
if (Test-Path -LiteralPath $Destination) {
    foreach ($item in $files.Keys) {
        $target = Join-Path $Destination $item
        if (!(Test-Path -LiteralPath $target -PathType Leaf) -or (Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $files[$item]).Hash) {
            throw 'Destination already exists with different content. Choose a new -Destination. No files overwritten.'
        }
    }
} else {
    $null = New-Item -ItemType Directory -Path $Destination
    foreach ($item in $files.Keys) {
        $target = Join-Path $Destination $item
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        [IO.File]::Copy($files[$item],$target,$false)
    }
}
# Offline fixtures only. Do not connect chat or enable monitoring on install.
$oldCore = $env:WINDOWSILL_CORE
$oldModels = $env:WINDOWSILL_MODELS
Push-Location -LiteralPath $temp
try {
    $env:WINDOWSILL_CORE = $null
    $env:WINDOWSILL_MODELS = $null
    foreach ($check in 'follow-test','hits','smoke') {
        & $hostExe (Join-Path $Destination 'WindowSill.dll') $check
        if ($LASTEXITCODE -ne 0) { throw "$check failed. See $temp\qa" }
    }
    $report = Get-Content -Raw -LiteralPath "$temp\qa\window.log"
    if ($report -notmatch 'handle=True frames=[1-9][0-9]* ' -or $report -notmatch 'visible=True') { throw "Window check failed: $temp\qa" }
    if ($Shortcut) {
        $link = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "WindowSill $version.lnk"
        $shell = New-Object -ComObject WScript.Shell
        $shortcutFile = $shell.CreateShortcut($link)
        if (!(Test-Path -LiteralPath $link)) {
            $shortcutFile.TargetPath = $exe
            $shortcutFile.WorkingDirectory = $Destination
            $shortcutFile.Save()
        } elseif ($shortcutFile.TargetPath -ne $exe) { Write-Warning 'A different shortcut already exists. Kept it unchanged.' }
    }
    Write-Output "WindowSill $version installed. Offline checks passed. Path: $exe"
    if ($Launch) {
        $existing = Get-Process -Name WindowSill -ErrorAction SilentlyContinue
        if ($existing) { Write-Warning 'WindowSill is already running. Exit that instance to launch this version.' }
        else {
            $process = Start-Process -FilePath $exe -WorkingDirectory $Destination -PassThru
            Start-Sleep -Seconds 2
            if ($process.HasExited) { throw 'WindowSill exited early. Check qa/error.txt in the install folder.' }
            $state = & $hostExe (Join-Path $Destination 'WindowSill.dll') status | ConvertFrom-Json
            if (!$state.ready -or $state.frames -lt 1) { throw 'The installed window did not report ready.' }
            Write-Output "Running: pid=$($process.Id) skin=$($state.skin) visible=$($state.visible) frames=$($state.frames)"
        }
    }
} finally {
    Pop-Location
    $env:WINDOWSILL_CORE = $oldCore
    $env:WINDOWSILL_MODELS = $oldModels
}
