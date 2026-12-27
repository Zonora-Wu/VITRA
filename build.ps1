param([string]$OutputFile = 'VITRA.exe',[switch]$Benchmark)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& ".\tools\BuildCpuService.ps1"
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$branding = @('/win32icon:assets\vitra.ico', '/resource:VITRA_03.png,VITRA.Logo.png', '/resource:assets\keyboard.png,VITRA.Keyboard.png')
$audioLibrary = 'third_party\NAudio\NAudio.dll'
if (!(Test-Path -LiteralPath 'NAudio.dll') -or (Get-FileHash $audioLibrary).Hash -ne (Get-FileHash 'NAudio.dll').Hash) {
    Copy-Item -LiteralPath $audioLibrary -Destination 'NAudio.dll' -Force
}
$branding += @('/r:NAudio.dll','/resource:third_party\NAudio\LICENSE,NAudio.License')
$branding += @('/resource:assets\morphicons.paths,VITRA.Morphicons','/resource:third_party\morphicons\LICENSE,Morphicons.License','/resource:third_party\lucide-static-0.468.0\LICENSE,Lucide.License')
$references = @('PresentationCore','WindowsBase','PresentationFramework') | ForEach-Object { "/r:$fx\WPF\$_.dll" }
$references += "/r:$env:WINDIR\System32\WinMetadata\Windows.Devices.winmd"
$references += @('Foundation','Media','Storage','System','Graphics','UI') | ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\Windows.$_.winmd" }
$references += @('/r:System.Runtime.Serialization.dll','/r:System.Numerics.dll','/r:System.Numerics.Vectors.dll')
$references += @('/r:System.Web.Extensions.dll','/r:third_party\LibreHardwareMonitor\LibreHardwareMonitorLib.dll')
if ($Benchmark) {
    if ($OutputFile -eq 'VITRA.exe') { $OutputFile = 'VITRA-Bench.exe' }
    $references += @('/main:VitraBench','/target:exe','tools\VitraBench.cs')
}
& "$fx\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 "/out:$OutputFile" /optimize+ /r:System.Management.dll /r:System.Xaml.dll /r:System.Runtime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll /r:System.Threading.Tasks.dll /r:System.Runtime.WindowsRuntime.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll $branding $references *.cs
exit $LASTEXITCODE
