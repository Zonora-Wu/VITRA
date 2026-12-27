powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 VITRA-Fade.exe
if($LASTEXITCODE){throw 'build failed'}
$env:VITRA_WATER_PREVIEW="$PWD\.design\fade\preview.png"
$p=Start-Process .\VITRA-Fade.exe -ArgumentList 'test .design/fade/result' -WindowStyle Hidden -PassThru
$p.WaitForExit(25000)
Get-Content .design/fade/result

