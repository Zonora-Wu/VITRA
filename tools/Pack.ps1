# Package the already built desktop application without workspace snapshots or build inputs.
param([string]$Executable='VITRA.exe')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem
Push-Location $root
try {
    $files=@('VITRA.exe','NAudio.dll','smiley-sans-v2.0.1/SmileySans-Oblique.ttf',
        'assets/7paws/LICENSE','assets/7paws/thumbnail.png','assets/7paws/original/7paws.exe',
        'tools/VitraCpuService.exe','tools/ManageCpuService.ps1',
        'third_party/lunar_python-1.5.0-LICENSE.txt','third_party/NAudio/LICENSE',
        'third_party/morphicons/LICENSE','third_party/lucide-static-0.468.0/LICENSE')
    foreach($dir in 'agents','third_party/LibreHardwareMonitor') {
        foreach($file in Get-ChildItem -LiteralPath $dir -File) {
            if($file.Extension -in '.txt','.json','.mjs','.dll') { $files+="$dir/$($file.Name)" }
        }
    }
    $dest=Join-Path $root 'dist'
    [IO.Directory]::CreateDirectory($dest) | Out-Null
    $temp=Join-Path $dest ([IO.Path]::GetRandomFileName())
    $zip=[IO.Compression.ZipFile]::Open($temp,'Create')
    try {
        foreach($file in $files) {
            $source=if($file -eq 'VITRA.exe'){$Executable}else{$file}
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root $source),$file) | Out-Null
        }
    } finally { $zip.Dispose() }
    Move-Item -LiteralPath $temp -Destination (Join-Path $dest 'VITRA.zip') -Force
} finally {
    if($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp }
    Pop-Location
}
