Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class VitraWindow {
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string name,string title);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
}
"@
$h=[VitraWindow]::FindWindow($null,"VITRA")
$owner=0
[void][VitraWindow]::GetWindowThreadProcessId($h,[ref]$owner)
if($owner -ne 20672){throw "owner $owner"}
