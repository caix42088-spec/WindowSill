[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Models,
    [Parameter(Mandatory)][string]$Core,
    [string]$Exe,
    [switch]$CheckOnly
)
$ErrorActionPreference = 'Stop'
$Models = (Resolve-Path -LiteralPath $Models).Path
$Core = (Resolve-Path -LiteralPath $Core).Path
if (!$Exe) { $Exe = Join-Path $PSScriptRoot '..\WindowSill.exe' }
$Exe = (Resolve-Path -LiteralPath $Exe).Path
if ((Split-Path $Core -Leaf) -ne 'Live2DCubismCore.dll') { throw 'Specify a trusted x64 Live2DCubismCore.dll.' }
foreach ($skin in 'ShianQ','Shian') {
    $dir = Join-Path $Models $skin
    $settings = Get-Content -LiteralPath "$dir\desktop.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $model = Get-Content -LiteralPath "$dir\$skin.model3.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    if (!$settings.springs -or !$model.FileReferences.Moc -or !$model.FileReferences.Textures) { throw "Incomplete $skin model." }
    foreach ($item in (@($model.FileReferences.Moc) + $model.FileReferences.Textures)) {
        if (!(Test-Path -LiteralPath (Join-Path $dir $item) -PathType Leaf)) { throw "Missing: $skin/$item" }
    }
}
$oldCore = $env:WINDOWSILL_CORE
$oldModels = $env:WINDOWSILL_MODELS
try {
    $env:WINDOWSILL_CORE = $Core
    $env:WINDOWSILL_MODELS = $Models
    if ($CheckOnly) {
        $work = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
        $null = New-Item -ItemType Directory -Path $work
        Push-Location -LiteralPath $work
        try {
            foreach ($check in 'follow-test','hits') {
                & dotnet ([IO.Path]::ChangeExtension($Exe,'dll')) $check
                if ($LASTEXITCODE -ne 0) { throw "Model check failed: $work\qa" }
            }
        } finally { Pop-Location }
    } else {
        if (Get-Process -Name WindowSill -ErrorAction SilentlyContinue) { throw 'Exit the running WindowSill first.' }
        Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe)
    }
} finally {
    $env:WINDOWSILL_CORE = $oldCore
    $env:WINDOWSILL_MODELS = $oldModels
}
