using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

// The upstream window stays a top-level WebView2 window. Its hit testing, focus,
// tray menu, settings and input hooks continue to be managed by 7paws.
sealed class SevenPaws : IDisposable {
    public static readonly string Executable=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","7paws","original","7paws.exe");
    delegate bool WindowVisitor(IntPtr hwnd,IntPtr param);
    [DllImport("user32")] static extern bool EnumWindows(WindowVisitor visit,IntPtr param);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder value,int length);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd,out Bounds bounds);
    [DllImport("user32")] static extern bool PostMessage(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct Bounds { public int left,top,right,bottom; }

    // Listen only to native move starts on the hosted window thread. Petting,
    // right-click settings and VITRA-driven SetWindowPos never enter this loop.
    internal sealed class SlotLock : IDisposable {
        const uint MoveStart=0x000A,CancelMode=0x001F;
        delegate void WinEvent(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time);
        [DllImport("user32")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WinEvent callback,uint pid,uint thread,uint flags);
        [DllImport("user32")] static extern bool UnhookWinEvent(IntPtr hook);
        readonly WinEvent callback;
        IntPtr hook,host;
        public SlotLock(){callback=OnMove;}
        public bool Attach(IntPtr hwnd,int pid) {
            if(host==hwnd && hook!=IntPtr.Zero) return true;
            Dispose();
            int owner;
            uint thread=GetWindowThreadProcessId(hwnd,out owner);
            if(thread==0 || owner!=pid) return false;
            host=hwnd;
            hook=SetWinEventHook(MoveStart,MoveStart,IntPtr.Zero,callback,(uint)pid,thread,0);
            return hook!=IntPtr.Zero;
        }
        void OnMove(IntPtr listener,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time) {
            if(listener==hook && hwnd==host && hwnd!=IntPtr.Zero && evt==MoveStart)
                PostMessage(hwnd,CancelMode,IntPtr.Zero,IntPtr.Zero);
        }
        public void Dispose() {
            host=IntPtr.Zero;
            if(hook!=IntPtr.Zero) UnhookWinEvent(hook);
            hook=IntPtr.Zero;
        }
    }
    readonly SlotLock slotLock=new SlotLock();
    Process process;
    bool borrowed;
    Bounds original;
    bool restore;
    IntPtr window;
    Rect placed=Rect.Empty;
    bool attempted;
    public bool Ready {get { return window!=IntPtr.Zero && !placed.IsEmpty; }}
    public string Message="";
    public static Rect ScreenSlot(Board view) {
        if(view==null || view.PetAreas.Count==0 || PresentationSource.FromVisual(view)==null) return Rect.Empty;
        var area=view.PetAreas[0];
        return new Rect(view.PointToScreen(area.TopLeft),view.PointToScreen(area.BottomRight));
    }
    static IntPtr FindPet(int id) {
        IntPtr pet=IntPtr.Zero;
        EnumWindows((hwnd,param)=>{
            int pid;
            GetWindowThreadProcessId(hwnd,out pid);
            if(pid!=id) return true;
            var text=new StringBuilder(80);
            GetWindowText(hwnd,text,text.Capacity);
            Bounds bounds;
            if(text.ToString()=="7paws" && GetWindowRect(hwnd,out bounds) && bounds.right-bounds.left>bounds.bottom-bounds.top) {
                pet=hwnd;
                return false;
            }
            return true;
        },IntPtr.Zero);
        return pet;
    }
    static Process FindRunningCopy() {
        foreach(var candidate in Process.GetProcessesByName("7paws")) {
            try {
                if(String.Equals(candidate.MainModule.FileName,Executable,StringComparison.OrdinalIgnoreCase))
                    return candidate;
            } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
            candidate.Dispose();
        }
        return null;
    }
    public void Sync(Rect area) {
        if(area.IsEmpty) {Dispose();return;}
        if(!attempted) {
            attempted=true;
            try {
                process=FindRunningCopy();
                borrowed=process!=null;
                if(!borrowed) process=Process.Start(new ProcessStartInfo(Executable){
                    UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Executable)});
                Message="正在启动 7paws…";
            } catch(Exception ex) {Message="7paws 启动失败 · "+ex.Message;}
        }
        if(process==null) return;
        if(process.HasExited) {
            slotLock.Dispose();
            Message=process.ExitCode==0?"7paws 已退出或已有独立实例":"7paws 启动失败 · 退出码 "+process.ExitCode.ToString("X8");
            process.Dispose();process=FindRunningCopy();borrowed=process!=null;
            window=IntPtr.Zero;placed=Rect.Empty;restore=false;
            if(process==null) return;
        }
        if(window==IntPtr.Zero) window=FindPet(process.Id);
        Bounds current;
        int owner;
        if(window==IntPtr.Zero || GetWindowThreadProcessId(window,out owner)==0 || owner!=process.Id || !GetWindowRect(window,out current)) {
            slotLock.Dispose();
            window=IntPtr.Zero;placed=Rect.Empty;return;
        }
        if(borrowed && !restore) {original=current;restore=true;}
        double width=Math.Min(area.Width,area.Height*660/480);
        int height=Math.Max(1,(int)Math.Round(width*480/660));
        int w=Math.Max(1,(int)Math.Round(width));
        int x=(int)Math.Round(area.X+(area.Width-w)/2),y=(int)Math.Round(area.Y+(area.Height-height)/2);
        // 7paws restores its saved position asynchronously, even after the first placement.
        if((current.left==x && current.top==y && current.right-x==w && current.bottom-y==height)
            || Desktop.SetWindowPos(window,IntPtr.Zero,x,y,w,height,0x14)) {
            placed=area;
            Message=slotLock.Attach(window,process.Id)?"已固定在槽位 · 右键打开设置":"位置锁定失败 · 请检查运行权限";
        } else {
            placed=Rect.Empty;
            Message="无法将 7paws 移至组件槽位 · 请检查两个应用的运行权限";
        }
    }
    public void Dispose() {
        if(process==null && !attempted) return;
        slotLock.Dispose();
        if(process!=null) {
            if(!process.HasExited && borrowed) {
                if(restore && window!=IntPtr.Zero) Desktop.SetWindowPos(window,IntPtr.Zero,original.left,
                    original.top,original.right-original.left,original.bottom-original.top,0x14);
            } else if(!process.HasExited) {
                if(window==IntPtr.Zero) window=FindPet(process.Id);
                if(window!=IntPtr.Zero) PostMessage(window,0x10,IntPtr.Zero,IntPtr.Zero);
                if(!process.WaitForExit(500) && !process.HasExited) {
                    try {process.Kill();process.WaitForExit(500);} catch(InvalidOperationException) {}
                }
            }
            process.Dispose();process=null;
        }
        attempted=false;borrowed=false;restore=false;window=IntPtr.Zero;placed=Rect.Empty;Message="";
    }
}
