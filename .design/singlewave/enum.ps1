Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class VitraWindow {
public delegate bool Callback(IntPtr h,IntPtr l);
[DllImport("user32.dll")] public static extern bool EnumWindows(Callback f,IntPtr l);
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h,System.Text.StringBuilder s,int n);
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h,System.Text.StringBuilder s,int n);
[DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,int m,IntPtr w,IntPtr l);
[DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string name,string title);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
}
"@

