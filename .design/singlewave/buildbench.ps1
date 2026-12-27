param($name)
$script=(Get-Content build.ps1 -Raw).Replace('tools\VitraBench.cs','.design\singlewave\bench.cs').Replace('Set-Location $PSScriptRoot','')
& ([scriptblock]::Create($script)) -OutputFile "$name.exe" -Benchmark
