param($name)
(Get-Content LightingEditor.cs -Raw -Encoding UTF8).Replace('if(Profile==null || ActualWidth','VitraBench.Record();if(Profile==null || ActualWidth') | Set-Content .design/mousewave/editor.cs -Encoding UTF8
$files=(Get-ChildItem *.cs -Exclude LightingEditor.cs).Name -join ' '
$script=(Get-Content build.ps1 -Raw).Replace('tools\VitraBench.cs','.design\mousewave\bench.cs').Replace('Set-Location $PSScriptRoot','').Replace(' *.cs'," .design\mousewave\editor.cs $files")
& ([scriptblock]::Create($script)) -OutputFile "$name.exe" -Benchmark

