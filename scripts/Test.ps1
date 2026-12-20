[CmdletBinding()]
param([switch]$Desktop)
$ErrorActionPreference = 'Stop'
$oldCore = $env:WINDOWSILL_CORE
$oldModels = $env:WINDOWSILL_MODELS
Push-Location -LiteralPath (Join-Path $PSScriptRoot '..')
try {
    $env:WINDOWSILL_CORE = $null
    $env:WINDOWSILL_MODELS = $null
    & dotnet build desktop/WindowSill.csproj -c Release -o bin --nologo
    if ($LASTEXITCODE) { throw 'Build failed.' }
    $tests = @('follow-test','hits','voice-test','ledger-test','chime-test','peek-test')
    if ($Desktop) { $tests += @('chat-test','dock-flow-test','smoke') }
    foreach ($test in $tests) {
        Write-Output "Testing $test"
        & dotnet bin/WindowSill.dll $test
        if ($LASTEXITCODE) { throw "$test failed." }
    }
    if ($Desktop) { Get-Content -LiteralPath qa/window.log }
} finally {
    $env:WINDOWSILL_CORE = $oldCore
    $env:WINDOWSILL_MODELS = $oldModels
    Pop-Location
}
