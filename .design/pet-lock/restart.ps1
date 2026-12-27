$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
function Find-Button($root,$label){
 $condition=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$label)
 $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,$condition) | Where-Object {$_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button'} | Select-Object -First 1
}
function Press-Button($button){$button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()}
$p=Get-Process -Id 62816 -ErrorAction SilentlyContinue
if(!$p -or $p.MainWindowTitle -ne 'VITRA' -or $p.Path -ne (Join-Path $PWD 'VITRA.exe')){throw 'Running window changed'}
$root=[System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$focus=[System.Windows.Automation.AutomationElement]::FocusedElement
if($focus.Current.ProcessId -eq $p.Id -and $focus.Current.ControlType.ProgrammaticName -eq 'ControlType.Edit'){throw 'Editing'}
$restore=if(Find-Button $root 'Crystal'){'键盘外观'}elseif(Find-Button $root '灯效参数'){'灯光与反馈'}elseif(Find-Button $root '智能栏设置'){'桌面组件'}elseif(Find-Button $root '键位与屏幕'){'视角校准'}else{'概览'}
$quit=Find-Button $root '退出 VITRA'
if(!$quit){Press-Button (Find-Button $root '偏好设置');Start-Sleep -Milliseconds 700;$quit=Find-Button $root '退出 VITRA'}
if(!$quit){throw 'No preference exit button'}
Press-Button $quit
if(!$p.WaitForExit(5000)){throw 'Not closed'}
Start-Sleep -Milliseconds 500
$new=Start-Process -FilePath (Join-Path $PWD 'VITRA.exe') -WindowStyle Hidden -PassThru
Start-Sleep -Milliseconds 2200
$new.Refresh()
$new | Select-Object Id,MainWindowTitle,Responding
if($new.MainWindowTitle -eq 'VITRA'){
 $root=[System.Windows.Automation.AutomationElement]::FromHandle($new.MainWindowHandle)
 $b=Find-Button $root $restore
 if($b){Press-Button $b}
}

