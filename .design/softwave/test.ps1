powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 VITRA-Soft.exe
if($LASTEXITCODE){throw 'build failed'}
$env:VITRA_WATER_PREVIEW="$PWD\.design\softwave\preview.png"
$p=Start-Process .\VITRA-Soft.exe -ArgumentList 'test .design/softwave/result' -WindowStyle Hidden -PassThru
$p.WaitForExit(25000)
Get-Content .design/softwave/result
