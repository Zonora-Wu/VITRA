using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using Screen=System.Windows.Forms.Screen;

static partial class Desktop {
    const int SetWorkArea=0x2f;
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern bool SystemParametersInfo(int action,int param,ref NativeRect area,int flags);
    [DllImport("user32")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out NativeRect rect,int size);
    delegate bool WindowVisitor(IntPtr hwnd,IntPtr data);
    [DllImport("user32")] static extern bool EnumWindows(WindowVisitor visit,IntPtr data);

    // Existing maximized windows may ignore WM_SETTINGCHANGE. Preserve their
    // invisible resize borders and normal placement. Never resize F11 windows.
    static void FitMaximized(NativeRect before,NativeRect after) {
        EnumWindows(delegate(IntPtr h,IntPtr unused) {
            NativeRect frame,outer;
            if(!IsWindowVisible(h) || !IsZoomed(h) || (GetWindowLong(h,-16)&0xc00000)!=0xc00000 ||
                DwmGetWindowAttribute(h,9,out frame,16)!=0 || !GetWindowRect(h,out outer)) return true;
            if(Math.Abs(frame.left-before.left)>2 || Math.Abs(frame.right-before.right)>2 ||
                Math.Abs(frame.top-before.top)>2 || Math.Abs(frame.bottom-before.bottom)>2) return true;
            int top=outer.top+after.top-before.top;
            // ASYNCWINDOWPOS | NOOWNERZORDER | NOACTIVATE | NOZORDER
            SetWindowPos(h,IntPtr.Zero,outer.left,top,outer.right-outer.left,
                outer.bottom+after.bottom-before.bottom-top,0x4214);
            return true;
        },IntPtr.Zero);
    }

    sealed class WorkArea {
        readonly string target;
        readonly IntPtr monitor;
        readonly NativeRect screen;
        NativeRect baseline,applied;
        bool owns;
        public WorkArea(string name) {
            target=name;
            foreach(var display in Screen.AllScreens) {
                if(display.Primary || display.DeviceName!=name) continue;
                var b=display.Bounds;
                screen=new NativeRect{left=b.Left,top=b.Top,right=b.Right,bottom=b.Bottom};
                monitor=MonitorFromRect(ref screen,0);
                break;
            }
        }
        public void Apply(int heightPpm,int release) {
            var m=new Monitor{size=Marshal.SizeOf(typeof(Monitor))};
            if(monitor==IntPtr.Zero || !GetMonitorInfo(monitor,ref m) || !Matches(target,m.name,m.flags) ||
                !screen.Equals(m.bounds)) return;
            // Keep changes made by Explorer or other desktop toolbars on each edge.
            var current=m.work;
            if(!owns || current.top!=applied.top) baseline.top=current.top;
            if(!owns || current.bottom!=applied.bottom) baseline.bottom=current.bottom;
            var next=current;
            // The WPF process can see DPI-virtualized bounds. Resolve the
            // displayed fraction using this guard's physical monitor height.
            int height=(int)Math.Round((screen.bottom-screen.top)*(heightPpm/1000000.0));
            next.top=Math.Max(baseline.top,screen.top+height);
            next.bottom=baseline.bottom;
            if(release>0 && screen.bottom-baseline.bottom>=release) next.bottom+=release;
            if(next.top>=next.bottom || next.Equals(current) || MonitorFromRect(ref next,0)!=monitor) return;
            // Session only. Broadcasting WM_SETTINGCHANGE here makes Explorer
            // immediately reapply its taskbar reservation on Windows 11.
            if(!SystemParametersInfo(SetWorkArea,0,ref next,0)) return;
            applied=next;
            owns=true;
            FitMaximized(current,next);
        }
    }

    // Keep the rollback state in the existing independent taskbar guard.
    // A single shared integer holds the latest height and taskbar toggle.
    public static void Guard(int parent,string target,string name) {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        using(var stop=EventWaitHandle.OpenExisting(name))
        using(var change=EventWaitHandle.OpenExisting(name+".change"))
        using(var map=MemoryMappedFile.OpenExisting(name+".area"))
        using(var state=map.CreateViewAccessor(0,4,MemoryMappedFileAccess.Read))
        using(var owner=Process.GetProcessById(parent))
        using(var exited=new ManualResetEvent(false)) {
            // Wait on the parent process directly, without a polling thread.
            exited.SafeWaitHandle=new Microsoft.Win32.SafeHandles.SafeWaitHandle(owner.Handle,false);
            var waits=new WaitHandle[]{stop,exited,change};
            var area=new WorkArea(target);
            ParkedTaskbar bar=null;
            try {
                while(!exited.WaitOne(0) && !stop.WaitOne(0)) {
                    int config=state.ReadInt32(0);
                    bool hide=(config&1)!=0;
                    if(hide && bar==null) bar=ParkedTaskbar.Find(target);
                    if(bar!=null && (!hide || !bar.Update())) {
                        bar.Restore();
                        bar=null;
                    }
                    area.Apply(config>>1,bar==null?0:bar.BottomInset);
                    if(WaitHandle.WaitAny(waits,hide?350:Timeout.Infinite)<2) break;
                }
            } finally {
                try {area.Apply(0,0);}
                finally {if(bar!=null) bar.Restore();}
            }
        }
    }
    static EventWaitHandle signal,workChanged;
    static MemoryMappedFile shared;
    static MemoryMappedViewAccessor stateWriter;
    static Process guard;
    static string watched;
    public static void Watch(string target,bool hide=false,int height=0,int screenHeight=1) {
        if(!hide && height==0) target=null;
        int heightPpm=(int)Math.Round(1000000.0*height/Math.Max(1,screenHeight));
        int config=(heightPpm<<1)|(hide?1:0);
        if(target!=null && target==watched && guard!=null && !guard.HasExited) {
            if(stateWriter.ReadInt32(0)!=config) {
                stateWriter.Write(0,config);
                workChanged.Set();
            }
            return;
        }
        if(signal!=null) {
            signal.Set();
            if(guard!=null) {guard.WaitForExit(1500);guard.Dispose();}
            stateWriter.Dispose();shared.Dispose();workChanged.Dispose();signal.Dispose();
            workChanged=signal=null;guard=null;watched=null;
        }
        if(String.IsNullOrEmpty(target)) return;
        var name="VitraBar"+Guid.NewGuid().ToString("N");
        signal=new EventWaitHandle(false,EventResetMode.ManualReset,name);
        workChanged=new EventWaitHandle(false,EventResetMode.AutoReset,name+".change");
        shared=MemoryMappedFile.CreateNew(name+".area",4);
        stateWriter=shared.CreateViewAccessor(0,4);
        stateWriter.Write(0,config);
        watched=target;
        using(var self=Process.GetCurrentProcess())
            guard=Process.Start(new ProcessStartInfo(self.MainModule.FileName,"guard "+self.Id+" "+target+" "+name){UseShellExecute=false,CreateNoWindow=true});
    }
}
