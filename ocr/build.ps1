# Builds Tesseract as one file without extra libraries and gets the three built-in languages.
# Every source is fixed to one commit; the language files must have the size and the id written in src\Languages.cs.
#   ocr\build.ps1 -Out DIR
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$work = Join-Path $PSScriptRoot 'work'
$lib = Join-Path $work 'lib'
New-Item -ItemType Directory -Force $work, $Out, (Join-Path $Out 'tessdata') | Out-Null
$done = Join-Path $lib 'bin\tesseract.exe'

$sources = [ordered]@{
    zlib      = 'https://github.com/madler/zlib', '99623ef7097352da7993ba614161fd6a311e046e'                  # 1.4
    libpng    = 'https://github.com/pnggroup/libpng', 'cd952f49f95bb27154ae77dbb103032d95f6e580'              # 1.6.59
    leptonica = 'https://github.com/DanBloomberg/leptonica', '13275a278eb55b5746e33f95fbf5a2c8f604b3ab'       # 1.87.0
    tesseract = 'https://github.com/tesseract-ocr/tesseract', 'fd17c671c51d6f752f5497345b8cd789297042a6'      # 5.5.6
}

function Invoke-Tool([string]$Name, [string[]]$Arguments) {
    & $Name @Arguments
    if ($LASTEXITCODE) { throw "$Name $($Arguments -join ' ') failed" }
}
function Get-Source([string]$Name) {
    $dir = Join-Path $work $Name
    if (Test-Path (Join-Path $dir 'CMakeLists.txt')) { return }
    $url, $commit = $sources[$Name]
    Invoke-Tool git @('init', '-q', $dir)
    Invoke-Tool git @('-C', $dir, 'fetch', '-q', '--depth', '1', $url, $commit)
    Invoke-Tool git @('-C', $dir, '-c', 'advice.detachedHead=false', 'checkout', '-q', $commit)
}
function Install-Source([string]$Name, [string[]]$Options) {
    Get-Source $Name
    $build = Join-Path $work "$Name-build"
    $common = @('-S', (Join-Path $work $Name), '-B', $build, '-A', 'x64', "-DCMAKE_INSTALL_PREFIX=$lib", "-DCMAKE_PREFIX_PATH=$lib", '-DBUILD_SHARED_LIBS=OFF',
        '-DCMAKE_POLICY_DEFAULT_CMP0091=NEW', '-DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded', '-DCMAKE_POLICY_VERSION_MINIMUM=3.10')
    Invoke-Tool cmake ($common + $Options)
    Invoke-Tool cmake @('--build', $build, '--config', 'Release', '--target', 'install', '--parallel')
}

if (-not (Test-Path $done)) {
    Install-Source zlib @('-DZLIB_BUILD_SHARED=OFF', '-DZLIB_BUILD_STATIC=ON', '-DZLIB_BUILD_TESTING=OFF')
    $z = (Get-ChildItem (Join-Path $lib 'lib') -Filter 'libz*.lib' | Select-Object -First 1).FullName
    $zopt = "-DZLIB_LIBRARY=$z", "-DZLIB_INCLUDE_DIR=$(Join-Path $lib 'include')"
    Install-Source libpng (@('-DPNG_SHARED=OFF', '-DPNG_STATIC=ON', '-DPNG_TESTS=OFF', '-DPNG_TOOLS=OFF') + $zopt)
    $p = (Get-ChildItem (Join-Path $lib 'lib') -Filter 'libpng*.lib' | Select-Object -First 1).FullName
    $popt = "-DPNG_LIBRARY=$p", "-DPNG_PNG_INCLUDE_DIR=$(Join-Path $lib 'include')"
    # The program sends PNG pictures only, so no other format is built in.
    Install-Source leptonica (@('-DSW_BUILD=OFF', '-DSTRICT_CONF=ON', '-DENABLE_GIF=OFF', '-DENABLE_JPEG=OFF', '-DENABLE_TIFF=OFF', '-DENABLE_WEBP=OFF', '-DENABLE_OPENJPEG=OFF') + $zopt + $popt)
    Install-Source tesseract (@('-DBUILD_TRAINING_TOOLS=OFF', '-DGRAPHICS_DISABLED=ON', '-DDISABLED_LEGACY_ENGINE=ON', '-DDISABLE_ARCHIVE=ON', '-DDISABLE_CURL=ON', '-DDISABLE_TIFF=ON',
        '-DINSTALL_CONFIGS=OFF', '-DENABLE_CCACHE=OFF', '-DWIN32_MT_BUILD=ON') + $zopt + $popt)
    $text = foreach ($n in $sources.Keys) {
        $f = Get-ChildItem (Join-Path $work $n) -File | Where-Object { $_.Name -match '^(LICENSE|leptonica-license\.txt)' } | Select-Object -First 1
        if (-not $f) { throw "no license in $n" }
        "==== $n, $($sources[$n][0]) ====`r`n`r`n" + ((Get-Content $f.FullName -Raw) -replace "`r?`n", "`r`n")
    }
    $head = "NitSnap uses these free programs and libraries. The language files are from https://github.com/tesseract-ocr/tessdata_fast (Apache License 2.0, the same text as Tesseract).`r`n`r`n"
    [IO.File]::WriteAllText((Join-Path $lib 'Licenses.txt'), $head + ($text -join "`r`n`r`n"))
}
if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($done)) -match '(MSVCP|VCRUNTIME)\d+\.dll') { throw 'tesseract.exe needs the Visual C++ libraries' }
Copy-Item $done, (Join-Path $lib 'Licenses.txt') $Out -Force

$code = Get-Content (Join-Path $PSScriptRoot '..\src\Languages.cs') -Raw
$from = [regex]::Match($code, 'Source = "(https://[^"]+)"').Groups[1].Value
foreach ($id in 'rus', 'eng', 'heb') {
    $m = [regex]::Match($code, "N\(`"$id`",.*?, (\d+), `"([0-9a-f]{40})`"\)")
    $file = Join-Path $Out "tessdata\$id.traineddata"
    if (-not (Test-Path $file)) { Invoke-WebRequest "$from$id.traineddata" -OutFile $file -UseBasicParsing }
    $body = [IO.File]::ReadAllBytes($file); $sha = [Security.Cryptography.SHA1]::Create()
    $head = [Text.Encoding]::ASCII.GetBytes("blob $($body.Length)`0")
    $got = -join ($sha.ComputeHash($head + $body) | ForEach-Object { $_.ToString('x2') })
    if ($body.Length -ne [int]$m.Groups[1].Value -or $got -ne $m.Groups[2].Value) { Remove-Item $file; throw "$id is not the expected file" }
}
Get-ChildItem $Out -Recurse -File | Select-Object Length, FullName | Format-Table -AutoSize
