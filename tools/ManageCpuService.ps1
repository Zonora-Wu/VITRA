param([Parameter(Mandatory=$true)][ValidateSet('Install','Disable','Enable','Uninstall')][string]$Action)
$ErrorActionPreference='Stop'
$name='VitraCpuSensors'
$dir=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'VITRA Sensors'
$exe=Join-Path $dir 'VitraCpuService.exe'
$lib=Join-Path (Split-Path $PSScriptRoot) 'third_party\LibreHardwareMonitor'
$files=@('LibreHardwareMonitorLib.dll','BlackSharp.Core.dll','System.Memory.dll','System.Buffers.dll','System.Numerics.Vectors.dll','System.Runtime.CompilerServices.Unsafe.dll','HidSharp.dll','DiskInfoToolkit.dll','RAMSPDToolkit-NDD.dll','MPL-2.0.txt','packages.txt','dotnet-LICENSE.txt','HidSharp-LICENSE.txt')
$service=Get-Service -Name $name -ErrorAction SilentlyContinue
if($service){
    $path=(Get-ItemProperty -LiteralPath "HKLM:\SYSTEM\CurrentControlSet\Services\$name").ImagePath
    if($path.Trim('"') -ne $exe){throw 'Unexpected service path'}
}
if((Test-Path -LiteralPath $dir) -and ((Get-Item -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected installation directory'}
switch($Action) {
    'Install' {
        if($service -or (Test-Path -LiteralPath $dir)){throw 'Installation already exists'}
        New-Item -ItemType Directory -Path $dir | Out-Null
        $registered=$false
        try {
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'VitraCpuService.exe') -Destination $exe
            foreach($file in $files){Copy-Item -LiteralPath (Join-Path $lib $file) -Destination $dir}
            New-Service -Name $name -BinaryPathName ('"'+$exe+'"') -StartupType Automatic -DisplayName 'VITRA CPU Sensors' -Description 'Reads CPU package temperature, maximum core temperature and package power on demand for VITRA.' | Out-Null
            $registered=$true
            Start-Service -Name $name
        } catch {
            if($registered){& "$env:WINDIR\System32\sc.exe" delete $name | Out-Null}
            foreach($file in ($files+@('VitraCpuService.exe'))){Remove-Item -LiteralPath (Join-Path $dir $file) -ErrorAction SilentlyContinue}
            if(!(Get-ChildItem -LiteralPath $dir -Force)){[IO.Directory]::Delete($dir)}
            throw
        }
    }
    'Disable' {
        Stop-Service -Name $name
        Set-Service -Name $name -StartupType Disabled
    }
    'Enable' {
        Set-Service -Name $name -StartupType Automatic
        Start-Service -Name $name
    }
    'Uninstall' {
        if(!$service){throw 'Service not found'}
        Stop-Service -Name $name
        $service.Dispose()
        & "$env:WINDIR\System32\sc.exe" delete $name | Out-Null
        if($LASTEXITCODE){throw 'Service removal failed'}
        foreach($file in ($files+@('VitraCpuService.exe'))){
            $target=Join-Path $dir $file
            if(Test-Path -LiteralPath $target){Remove-Item -LiteralPath $target}
        }
        if(!(Get-ChildItem -LiteralPath $dir -Force)){[IO.Directory]::Delete($dir)}
    }
}
