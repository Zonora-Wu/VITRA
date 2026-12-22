using System;
using System.Runtime.InteropServices;
using System.Text;
public static class InspectDesktop {
    [DllImport("user32")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
    [DllImport("user32")] static extern IntPtr GetTopWindow(IntPtr w);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr w,int cmd);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("user32")] static extern int GetClassName(IntPtr w,StringBuilder sb,int size);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr w,out RECT rect);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w);
    struct RECT {public int x,y,right,bottom;}
    public static void Find(IntPtr parent,string inset) {
        var ctx=SetThreadDpiAwarenessContext(new IntPtr(-4));
        int rank=0;
        for(var h=GetTopWindow(parent);h!=IntPtr.Zero;h=GetWindow(h,2)){
            rank++;
            var n=new StringBuilder(128);GetClassName(h,n,n.Capacity);int pid;GetWindowThreadProcessId(h,out pid);
            if(parent==IntPtr.Zero && n.ToString()!="Progman" && n.ToString()!="WorkerW")continue;
            RECT r;GetWindowRect(h,out r);
            Console.WriteLine(inset+rank+" "+h+" "+n+" "+IsWindowVisible(h)+" "+pid+" "+r.x+","+r.y+","+r.right+","+r.bottom);
            if(inset.Length<5) Find(h,inset+"  ");
        }
        SetThreadDpiAwarenessContext(ctx);
    }
}
