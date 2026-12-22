param([string]$Exe="VITRA.exe")
$ErrorActionPreference='Stop'
$env:VITRA_AGENT_TEST='1'
Add-Type -AssemblyName PresentationCore,WindowsBase,PresentationFramework
$path=(Resolve-Path $Exe).Path
$a=[Reflection.Assembly]::LoadFrom($path)
$feed=$a.GetType('AgentFeed')
$bar=$a.GetType('SmartBar')
$turn=$a.GetType('AgentTurn')
$board=$a.GetType('Board')
$board.GetField('Config').SetValue($null,[Activator]::CreateInstance($a.GetType('Settings')))
$hub=$bar.GetField('Agent').GetValue($null)
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$map=[Collections.Generic.Dictionary[string,object]]::new()
$map['model']='Test'
$map['credits']='77'
$map['five']='66'
$map['balance']='55'
$map['remaining']='44'
$map['requests']='33'
$map['cost']='22'
$map['provider']='Provider'
$map['at']=[DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
$names=@('Codex','Claude Code','GitHub Copilot','Cursor','Antigravity','Gemini Code Assist','OpenCode','TRAE')
$expected=@('','66%','77','55','44%','33','22','44%')
$items=[Array]::CreateInstance($turn,$names.Length)
for($i=0;$i -lt $names.Length;$i++){
$t=[Activator]::CreateInstance($turn)
$t.Name=$t.Id=$names[$i]
$t.Idle=$true
$t.State='Idle'
if($i -gt 0){$feed.GetMethod('Apply').Invoke($null,@($t,$map,$false,5))}
if(!$t.Balance.Contains($expected[$i]) -or $t.Details($true).Contains('Test')){throw "wrong data $i"}
$items[$i]=$t
}
$hub.GetType().GetProperty('Active').SetValue($hub,$items,$null)
$ui=[Activator]::CreateInstance($bar,@($true))
$ui.Measure([Windows.Size]::new(1700,52))
$ui.Arrange([Windows.Rect]::new(0,0,1700,52))
foreach($width in @(190,420,850,1850)){
foreach($active in @($false,$true)){
$items[0].Idle=!$active
$items[0].Started=[DateTime]::UtcNow
$row=[Windows.Controls.StackPanel]::new()
$row.Orientation='Horizontal'
$bar.GetMethod('AgentRow',$flags).Invoke($ui,@($row,[double]$width))
$row.Measure([Windows.Size]::new([Double]::PositiveInfinity,52))
if($row.DesiredSize.Width -gt $width+1 -or !$row.Children[0].Tag){throw "row overflow $width $($row.DesiredSize)"}
}}
'PASS formats, privacy, WPF layouts'
$hub.Dispose()
$mm=[IO.MemoryMappedFiles.MemoryMappedFile]::CreateOrOpen('Local\VITRA.AgentFeed.1.test',65536)
try{
$info=New-Object Diagnostics.ProcessStartInfo
$info.FileName=$path
$info.Arguments='agent "Claude Code" wait'
$info.UseShellExecute=$false
$info.RedirectStandardInput=$true
$info.CreateNoWindow=$true
$p=[Diagnostics.Process]::Start($info)
$p.StandardInput.WriteLine('{"model":{"display_name":"testModel"},"rate_limits":{"five_hour":{"used_percentage":17}},"prompt":"forbidden"}')
$p.StandardInput.Close()
if(!$p.WaitForExit(4000)){throw 'bridge stalled'}
$v=$mm.CreateViewAccessor()
try{
$data=$feed.GetMethod('Load',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,@($v))
if($data['Claude Code']['five'] -ne 83 -or $data['Claude Code']['state'] -ne 'wait' -or $data['Claude Code'].ContainsKey('prompt')){throw 'bridge failed'}
'PASS live command bridge, filtered input'
}finally{$v.Dispose()}
}finally{$mm.Dispose()}
