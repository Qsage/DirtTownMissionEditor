[CmdletBinding()]
param(
    [ValidateSet('Both', 'Portable', 'Lite')]
    [string]$Edition = 'Lite',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/Editor.App/Editor.App.csproj'
$tests = Join-Path $root 'tests/Editor.Core.Stage7.Tests/Editor.Core.Stage7.Tests.csproj'
$catalog = Join-Path $root 'material.toml'
$rid = 'win-x64'
function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed (exit $LASTEXITCODE): $args" }
}
Get-Command dotnet -ErrorAction Stop | Out-Null
foreach ($path in @($project, $catalog)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing file: $path" }
}
Push-Location $root
try {
    $version = ((Invoke-Dotnet msbuild $project '-nologo' '-getProperty:Version' '-p:Configuration=Release') | Out-String).Trim()
    if ($version -notmatch '^\d+\.\d+\.\d+(?:\.[0-9]+)?(?:-[A-Za-z0-9.-]+)?$') { throw "Unexpected project version: $version" }
    $output = Join-Path $root 'dist'
    $editions = if ($Edition -eq 'Both') { @('Portable', 'Lite') } else { @($Edition) }
    foreach ($variant in $editions) {
        $name = "DirtTownMissionEditor-$version-$rid-$($variant.ToLowerInvariant())"
        foreach ($path in @((Join-Path $output $name), (Join-Path $output "$name.zip"), (Join-Path $output "$name.zip.sha256"))) {
            if (Test-Path -LiteralPath $path) { throw "Release already exists: $path. Move it away before rebuilding." }
        }
    }
    if (-not $SkipTests) {
        if (-not (Test-Path -LiteralPath $tests)) { throw "Test project missing: $tests" }
        Invoke-Dotnet run --project $tests --configuration Release
    } else { Write-Warning 'Regression tests skipped explicitly.' }
    New-Item -ItemType Directory -Path $output -Force | Out-Null
    $work = Join-Path $output ('.build-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $work | Out-Null
    try {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        foreach ($variant in $editions) {
            $name = "DirtTownMissionEditor-$version-$rid-$($variant.ToLowerInvariant())"
            $publish = Join-Path $work $name
            $selfContained = if ($variant -eq 'Portable') { 'true' } else { 'false' }
            New-Item -ItemType Directory -Path $publish | Out-Null
            Write-Host "Publishing $variant..."
            Invoke-Dotnet publish $project -c Release -r $rid --self-contained $selfContained -o $publish '-p:PublishSingleFile=false' '-p:PublishTrimmed=false' '-p:PublishReadyToRun=false' '-p:DebugType=None' '-p:DebugSymbols=false' '-p:UseAppHost=true' '-p:SatelliteResourceLanguages=en'
            Copy-Item -LiteralPath $catalog -Destination (Join-Path $publish 'material.toml') -Force
            foreach ($doc in @('README.md', 'LICENSE', 'LICENSE.txt', 'CHANGELOG.md', 'USER-GUIDE.md', 'THIRD-PARTY-NOTICES.md')) {
                $source = Join-Path $root $doc
                if (Test-Path -LiteralPath $source -PathType Leaf) { Copy-Item -LiteralPath $source -Destination $publish -Force }
            }
            $assembly = ((Invoke-Dotnet msbuild $project '-nologo' '-getProperty:AssemblyName' '-p:Configuration=Release') | Out-String).Trim()
            if ($assembly -notmatch '^[A-Za-z0-9_.-]+$') { throw "Unexpected assembly name: $assembly" }
            # Some runtime packs can retain satellite files despite the SDK filter.
            foreach ($culture in @(Get-ChildItem -LiteralPath $publish -Directory)) {
                if ($culture.Name -match '^[a-z]{2,3}(?:-[A-Za-z0-9]{2,8})*$' -and $culture.Name -notmatch '^en(?:-|$)') {
                    $contents = @(Get-ChildItem -LiteralPath $culture.FullName -Recurse -Force)
                    $other = @($contents | Where-Object { $_.PSIsContainer -or $_.Name -notlike '*.resources.dll' })
                    if ($contents.Count -gt 0 -and $other.Count -eq 0) {
                        Remove-Item -LiteralPath $culture.FullName -Recurse -Force
                    }
                }
            }
            $required = @("$assembly.exe", "$assembly.dll", "$assembly.deps.json", "$assembly.runtimeconfig.json", 'Editor.Core.dll', 'Editor.Map.dll', 'Tomlyn.dll', 'material.toml')
            $runtime = @('coreclr.dll', 'hostfxr.dll', 'hostpolicy.dll', 'PresentationFramework.dll')
            if ($variant -eq 'Portable') { $required += $runtime }
            else {
                foreach ($file in $runtime) {
                    if (Test-Path -LiteralPath (Join-Path $publish $file)) { throw "Unexpected bundled runtime in Lite: $file" }
                }
            }
            foreach ($file in $required) {
                if (-not (Test-Path -LiteralPath (Join-Path $publish $file) -PathType Leaf)) { throw "Incomplete ${variant} publish: missing $file" }
            }
            $private = @(Get-ChildItem -LiteralPath $publish -Recurse -File -Force | Where-Object { $_.Name -eq 'settings.toml' -or ($_.Extension -eq '.toml' -and $_.Name -ne 'material.toml') -or $_.Name -match '\.(bak|tmp|user|pfx|pdb)$' })
            if ($private.Count -gt 0) { throw "Unexpected files in publish: $($private.FullName -join ', ')" }
            $tempZip = Join-Path $work "$name.zip"
            [System.IO.Compression.ZipFile]::CreateFromDirectory($publish, $tempZip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
            $archive = [System.IO.Compression.ZipFile]::OpenRead($tempZip)
            try {
                $entries = @($archive.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
                foreach ($file in $required) {
                    if ($entries -notcontains "$name/$file") { throw "Missing archive entry: $file" }
                }
            } finally { $archive.Dispose() }
            $digest = (Get-FileHash -LiteralPath $tempZip -Algorithm SHA256).Hash.ToLowerInvariant()
            $tempHash = Join-Path $work "$name.zip.sha256"
            [IO.File]::WriteAllText($tempHash, "$digest  $name.zip`n", [Text.Encoding]::ASCII)
            Write-Host "$variant SHA256: $digest"
        }
        # Publish only after all requested packages have passed validation.
        foreach ($variant in $editions) {
            $name = "DirtTownMissionEditor-$version-$rid-$($variant.ToLowerInvariant())"
            foreach ($entry in @($name, "$name.zip", "$name.zip.sha256")) {
                if (Test-Path -LiteralPath (Join-Path $output $entry)) { throw "Release already exists: $entry" }
                Move-Item -LiteralPath (Join-Path $work $entry) -Destination (Join-Path $output $entry)
            }
            Write-Host "Archive: $(Join-Path $output "$name.zip")"
        }
        Write-Host 'Build complete. Manual Windows/game smoke tests are still required.'
    } finally {
        if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
    }
} finally { Pop-Location }
