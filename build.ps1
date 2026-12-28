param(
    [switch]$Test,
    [string]$CheckCsv,
    [switch]$TestOnly,
    [switch]$Release
)

$ErrorActionPreference = 'Stop'
if ($TestOnly -and $Release) { throw 'Use -Test with -Release to test and build a release.' }
$root = (Resolve-Path -LiteralPath $PSScriptRoot).ProviderPath
$parent = Get-Item -LiteralPath $root -Force
while ($parent) {
    if ($parent.LinkType -or $parent.Target) { throw "Build through a link is disabled: $parent" }
    $parent = $parent.Parent
}

function New-BuildDirectory([string]$Name) {
    $path = Join-Path $root $Name
    if (!(Test-Path -LiteralPath $path)) {
        [void][IO.Directory]::CreateDirectory($path)
    }
    $item = Get-Item -LiteralPath $path -Force
    if (!$item.PSIsContainer -or $item.LinkType -or $item.Target -or $item.FullName -ne $path) {
        throw "Unexpected output path: $path"
    }
    foreach ($entry in Get-ChildItem -LiteralPath $path -Force) {
        if ($entry.LinkType -or $entry.Target) { throw "Unexpected link: $entry" }
    }
    return $path
}

$oldTmp, $oldTemp = $env:TMP, $env:TEMP
Push-Location -LiteralPath $root
try {
    $out = New-BuildDirectory 'out'
    $dist = New-BuildDirectory 'dist'
    $env:TMP = $env:TEMP = New-BuildDirectory 'out\tmp'
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    $flags = @('/nologo', '/noconfig', '/optimize+', '/warnaserror+', '/codepage:65001',
               '/r:System.dll', '/r:System.Core.dll', '/r:System.Xml.dll', '/r:System.Xml.Linq.dll',
               '/r:System.IO.Compression.dll', '/resource:LICENSE,LICENSE')
    foreach ($name in 'WindowsBase','PresentationCore','PresentationFramework','System.Xaml') {
        $library = Join-Path $framework "WPF\$name.dll"
        if (!(Test-Path -LiteralPath $library)) { $library = Join-Path $framework "$name.dll" }
        $flags += "/r:$library"
    }
    $sources = @(Get-ChildItem -LiteralPath src -Filter '*.cs' -File | ForEach-Object { $_.FullName })
    foreach ($xaml in Get-ChildItem -LiteralPath src -Filter '*.xaml' -File) {
        $flags += "/resource:$($xaml.FullName),$($xaml.Name)"
    }
    if ($Test -or $TestOnly) {
        $tests = @(Get-ChildItem -LiteralPath tests -Filter '*.cs' -File | ForEach-Object { $_.FullName })
        & $compiler @flags /target:exe /main:Bloch.Tests /out:out\Checks.exe @sources @tests
        if ($LASTEXITCODE) { throw 'Test compilation failed' }
        & "$out\Checks.exe" $CheckCsv
        if ($LASTEXITCODE) { throw 'Checks failed' }
        if ($TestOnly) { return }
    }
    & $compiler @flags /target:exe /out:out\Icon.exe tools\Icon.cs
    if ($LASTEXITCODE) { throw 'Icon compilation failed' }
    & "$out\Icon.exe"
    if ($LASTEXITCODE) { throw 'Icon generation failed' }
    & $compiler @flags /target:winexe /win32icon:out\Studio.ico /out:out\BlochStudio.exe @sources
    if ($LASTEXITCODE) { throw 'Build failed' }
    Copy-Item -LiteralPath "$out\BlochStudio.exe" -Destination "$dist\BlochStudio.exe" -Force
    Write-Host "Built $dist\BlochStudio.exe"
    if ($Release) {
        # The app can store private drafts beside the executable in dist.
        # Stage only the freshly compiled program and its checksum.
        $artifacts = New-BuildDirectory 'artifacts'
        $exe = Join-Path $artifacts 'BlochStudio.exe'
        Copy-Item -LiteralPath "$out\BlochStudio.exe" -Destination $exe -Force
        $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
        Set-Content -LiteralPath "$exe.sha256" -Value "$hash  BlochStudio.exe" -Encoding Ascii
        Write-Host "Release files: $exe and $exe.sha256"
    }
}
finally {
    Pop-Location
    $env:TMP, $env:TEMP = $oldTmp, $oldTemp
}
