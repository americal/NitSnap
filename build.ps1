# Builds the program and the installer into .\out and .\dist.
# Needs the .NET SDK 9 or newer, the .NET Framework 4.8 developer pack, and for Tesseract also Git, CMake and Visual Studio with C++.
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot 'out'
$dist = Join-Path $PSScriptRoot 'dist'

dotnet build (Join-Path $PSScriptRoot 'src\NitSnap.csproj') -c Release -o $out --nologo -v q
if ($LASTEXITCODE) { throw 'NitSnap did not build' }

& (Join-Path $PSScriptRoot 'ocr\build.ps1') -Out $out

dotnet build (Join-Path $PSScriptRoot 'setup\Setup.csproj') -c Release -o $dist --nologo -v q
if ($LASTEXITCODE) { throw 'The installer did not build' }

Get-FileHash (Join-Path $dist 'NitSnapSetup.exe') -Algorithm SHA256 | Format-List Hash, Path
