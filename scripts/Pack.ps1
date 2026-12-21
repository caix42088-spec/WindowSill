[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDir)
$ErrorActionPreference = 'Stop'
$root = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
if (Test-Path -LiteralPath $root) { throw 'Use a new output directory.' }
$null = New-Item -ItemType Directory -Path $root
Push-Location -LiteralPath (Join-Path $PSScriptRoot '..')
try {
    $changes = git status --porcelain
    if ($LASTEXITCODE -or $changes) { throw 'Expected a clean, committed source tree.' }
    $tracked = @(git ls-tree -r --name-only HEAD)
    if ($LASTEXITCODE -or !$tracked.Count) { throw 'No source tree.' }
    foreach ($name in $tracked) {
        if ($name -cnotmatch '^(\.gitattributes|\.gitignore|LICENSE|README\.md|AGENTS\.md|CONTRIBUTING\.md|Install\.ps1|desktop/([A-Za-z0-9]+\.cs|WindowSill\.csproj|ShianLipSync\.lua)|docs/(setup\.md|(sparrow|night|audition)\.png|shian-(q|bust|poke)\.gif)|scripts/(Run-WithModels|Install-Release|Get-CubismCore|Test|Pack)\.ps1)$') {
            throw "Unexpected public file: $name"
        }
    }
    $version = ([xml](Get-Content -Raw -LiteralPath desktop/WindowSill.csproj)).Project.PropertyGroup.Version
    $base = "WindowSill-$version"
    $src = "$root\$base-source.zip"
    $win = "$root\$base-win-x64.zip"
    & git archive --format=zip --prefix="$base/" --output="$src" HEAD
    if ($LASTEXITCODE) { throw 'git archive failed.' }
    $temp = Join-Path ([IO.Path]::GetTempPath()) ("WindowSill-pack-" + [guid]::NewGuid().ToString('N'))
    Expand-Archive -LiteralPath $src -DestinationPath $temp
    $tree = Join-Path $temp $base
    & dotnet publish "$tree\desktop\WindowSill.csproj" --no-self-contained -c Release --nologo -o "$temp\bin"
    if ($LASTEXITCODE) { throw 'Build failed.' }
    $stage = "$temp\dist"
    $null = New-Item -ItemType Directory -Path $stage
    foreach ($name in 'WindowSill.exe','WindowSill.dll','WindowSill.deps.json','WindowSill.runtimeconfig.json') {
        Copy-Item -LiteralPath "$temp\bin\$name" -Destination $stage
    }
    foreach ($name in 'Install.ps1','AGENTS.md','README.md','LICENSE','desktop/ShianLipSync.lua','scripts/Run-WithModels.ps1','scripts/Get-CubismCore.ps1','docs/setup.md','docs/sparrow.png','docs/night.png','docs/audition.png') {
        $target = Join-Path $stage $name
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        [IO.File]::Copy((Join-Path $tree $name),$target)
    }
    # Keep the animated previews in the source tree and link them online in the lightweight Windows package.
    $readme = Join-Path $stage 'README.md'
    $text = [IO.File]::ReadAllText($readme).Replace('src="docs/shian-', 'src="https://raw.githubusercontent.com/caix42088-spec/WindowSill/main/docs/shian-')
    [IO.File]::WriteAllText($readme, $text, [Text.UTF8Encoding]::new($false))
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stage,$win)
    $lines = foreach ($path in $src,$win) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($path) }
    $lines | Set-Content -LiteralPath "$root\SHA256SUMS.txt" -Encoding ASCII
    $lines
} finally { Pop-Location }
