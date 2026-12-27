$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
Push-Location $root
try {
    & "$fx\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /r:System.ServiceProcess.dll /r:third_party\LibreHardwareMonitor\LibreHardwareMonitorLib.dll /out:tools\VitraCpuService.exe CpuChannel.cs tools\VitraCpuService.cs
    if($LASTEXITCODE){throw 'Service build failed'}
} finally {Pop-Location}
