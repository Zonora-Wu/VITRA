powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 VITRA-MouseWave.exe
if($LASTEXITCODE){throw 'build failed'}
$env:VITRA_WATER_PREVIEW="$PWD\.design\mousewave\preview.png"
$p=Start-Process .\VITRA-MouseWave.exe -ArgumentList 'test .design/mousewave/result' -WindowStyle Hidden -PassThru
$p.WaitForExit(25000)
Get-Content .design/mousewave/result



