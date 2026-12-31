# Builds NitSnap.Ocr.exe with the C# compiler and the Windows metadata that every Windows 10/11 has.
param([string]$Out = "$PSScriptRoot\..\out\NitSnap.Ocr.exe")
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wm = "$env:WINDIR\System32\WinMetadata"
$refs = @("$fw\System.Runtime.dll", "$fw\System.Runtime.WindowsRuntime.dll", "$fw\System.Runtime.InteropServices.WindowsRuntime.dll") +
    ('Foundation', 'Globalization', 'Graphics', 'Media', 'Storage' | ForEach-Object { "$wm\Windows.$_.winmd" }) | ForEach-Object { "/r:$_" }
& "$fw\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 "/out:$Out" $refs "$PSScriptRoot\Ocr.cs"
