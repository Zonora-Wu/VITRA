Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class AreaProbe {
 [StructLayout(LayoutKind.Sequential)] public struct R {public int l,t,r,b; public override string ToString(){return l+","+t+","+r+","+b;}}
 [StructLayout(LayoutKind.Sequential)] public struct M {public int cb; public R screen,work;public int flags;}
 [DllImport("user32")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr d);
 [DllImport("user32")] public static extern IntPtr MonitorFromRect(ref R r,int mode);
 [DllImport("user32")] public static extern bool GetMonitorInfo(IntPtr h,ref M m);
 [DllImport("user32")] public static extern bool SystemParametersInfo(int a,int p,ref R r,int flags);
 [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h,int a,out R r,int size);
 public static M Read(int x,int y){
 R r=new R{l=x,t=y,r=x+1,b=y+1}; M m=new M{cb=40};
 if(!GetMonitorInfo(MonitorFromRect(ref r,0),ref m))throw new Exception("monitor missing");return m;
 }
}
"@
[void][AreaProbe]::SetThreadDpiAwarenessContext(-4)
function Show-Areas {
foreach($scr in [Windows.Forms.Screen]::AllScreens){$m=[AreaProbe]::Read($scr.Bounds.Left,$scr.Bounds.Top);Write-Host $scr.DeviceName $m.flags $m.screen $m.work}
}
function Test-MaxWindow {
 $m=[AreaProbe]::Read(1100,2600)
 if($m.flags -ne 0){throw 'not secondary'}
 $f=[Windows.Forms.Form]::new()
 try {
 $f.StartPosition='Manual';$f.ShowInTaskbar=$false;$f.SetBounds($m.screen.l+100,$m.screen.t+200,780,450);$f.Text='VITRA 工作区验证'
 $f.Show();$f.WindowState='Maximized';[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 350
 $r=[AreaProbe+R]::new();[void][AreaProbe]::DwmGetWindowAttribute($f.Handle,9,[ref]$r,16)
 Write-Host 'maximized' $r 'work' $m.work
 }finally{$f.Dispose()}
}
