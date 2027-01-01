# Builds the program and the installer into .\out and .\dist.
# Needs the .NET SDK 9 or newer, the .NET Framework 4.8 developer pack, and for Tesseract also Git, CMake and Visual Studio with C++.
#   build.ps1 -Tests    also builds .\test\NitSnap.exe with the tests inside
#   build.ps1 -Dev a    builds a test version, for example 1.5.0-dev.a: it is never published, and the published 1.5.0 replaces it
param([switch]$Tests, [string]$Dev)
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot 'out'
$dist = Join-Path $PSScriptRoot 'dist'
$version = @(); if ($Dev) { $version = @("-p:Version=$(([xml](Get-Content (Join-Path $PSScriptRoot 'src\NitSnap.csproj') -Encoding utf8)).Project.PropertyGroup[0].Version)-dev.$Dev") }

dotnet build (Join-Path $PSScriptRoot 'src\NitSnap.csproj') -c Release -o $out --nologo -v q @version
if ($LASTEXITCODE) { throw 'NitSnap did not build' }

& (Join-Path $PSScriptRoot 'ocr\build.ps1') -Out $out

if ($Tests) {
    $test = Join-Path $PSScriptRoot 'test'
    dotnet build (Join-Path $PSScriptRoot 'src\NitSnap.csproj') -c Release -p:Tests=true -o $test --nologo -v q
    if ($LASTEXITCODE) { throw 'The tests did not build' }
    Copy-Item (Join-Path $out 'tesseract.exe'), (Join-Path $out 'tessdata') $test -Recurse -Force
}

dotnet build (Join-Path $PSScriptRoot 'uninstall\Uninstall.csproj') -c Release -o (Join-Path $out 'uninstall') --nologo -v q @version
if ($LASTEXITCODE) { throw 'The uninstaller did not build' }

dotnet build (Join-Path $PSScriptRoot 'setup\Setup.csproj') -c Release -o $dist --nologo -v q @version
if ($LASTEXITCODE) { throw 'The installer did not build' }

Get-FileHash (Join-Path $dist 'NitSnapSetup.exe') -Algorithm SHA256 | Format-List Hash, Path
