$ErrorActionPreference='Stop'
. .\.design\workarea\probe.ps1
$proc=Get-Process VITRA | Where-Object MainWindowTitle -eq 'VITRA'
if(!$proc){throw 'No VITRA window'}
$s=(Get-Content .design/water-speed/restart.ps1 -Raw -Encoding UTF8).Replace('3012',"$($proc.Id)")
$idx=$s.IndexOf('$new=Start-Process')
. ([scriptblock]::Create($s.Substring(0,$idx)))
try{
Show-Areas
.\AreaCheck.exe
Show-Areas
.\AreaCheck.exe simulate
Start-Sleep -Milliseconds 850
Show-Areas
}finally{
. ([scriptblock]::Create($s.Substring($idx)))
}
