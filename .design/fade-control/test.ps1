powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 VITRA-FadeControl.exe
if($LASTEXITCODE){throw 'build failed'}
$env:VITRA_WATER_PREVIEW="$PWD\.design\fade-control\preview.png"
$p=Start-Process .\VITRA-FadeControl.exe -ArgumentList 'test .design/fade-control/result' -WindowStyle Hidden -PassThru
$p.WaitForExit(25000)
Get-Content .design/fade-control/result


