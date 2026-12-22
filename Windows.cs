using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Screen = System.Windows.Forms.Screen;

static class Desktop {
    [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32")] public static extern int GetWindowLong(IntPtr w,int index);
    [DllImport("user32")] public static extern int SetWindowLong(IntPtr w,int index,int value);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr w,IntPtr order,int x,int y,int width,int height,int flags);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern int GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("user32")] public static extern short GetKeyState(int key);
    [DllImport("user32")] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr w,int mode);
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr w,int mode);
    [DllImport("user32")] static extern IntPtr MonitorFromRect(ref NativeRect rect,int mode);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
    public static System.Drawing.Rectangle WindowBounds(IntPtr handle) {
        NativeRect r;
        return GetWindowRect(handle,out r)?System.Drawing.Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom):System.Drawing.Rectangle.Empty;
    }
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder name,int count);
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect {
        public int left,top,right,bottom;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Monitor {
        public int size;
        public NativeRect bounds,work;
        public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
    }
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr handle,ref Monitor info);
    [DllImport("user32")] static extern bool RegisterRawInputDevices(InputDevice[] devices,int count,int size);
    [DllImport("user32")] static extern uint GetRawInputData(IntPtr l,uint command,out Input data,ref uint size,uint headerSize);
    [StructLayout(LayoutKind.Sequential)]
    struct InputDevice { public ushort page,usage; public uint flags; public IntPtr target; }
    [StructLayout(LayoutKind.Sequential)]
    struct Input {
        public uint type,length;
        public IntPtr device,param;
        public ushort scan,flags,reserved,key;
        public uint message,extra;
    }
    public static bool Listen(IntPtr window) {
        var device=new InputDevice {page=1,usage=6,flags=0x2100,target=window};
        return RegisterRawInputDevices(new[]{device},1,Marshal.SizeOf(device));
    }
    public static readonly Dictionary<IntPtr,HashSet<int>> Devices=new Dictionary<IntPtr,HashSet<int>>();
    public const int NumpadEnter=0x10D;
    public static bool Held(int key) {
        foreach(var keys in Devices.Values)
            if(keys.Contains(key) || (key==13 && keys.Contains(NumpadEnter))) return true;
        return false;
    }
    public static bool HeldPhysical(int key) {
        foreach(var keys in Devices.Values) if(keys.Contains(key)) return true;
        return false;
    }
    public static Action InputChanged;
    public static IntPtr Receive(IntPtr w,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
        if(msg==0xfe && wp.ToInt32()==2 && Devices.Remove(lp)) InputChanged();
        if(msg==0x218 || msg==0x7e) {
            Devices.Clear();
            InputChanged();
        }
        if(msg!=0xff) return IntPtr.Zero;
        Input data;
        uint size=(uint)Marshal.SizeOf(typeof(Input));
        if(GetRawInputData(lp,0x10000003,out data,ref size,24)!=size || data.type!=1) return IntPtr.Zero;
        int key=data.key;
        bool extended=(data.flags&2)!=0;
        if(key==16) key=data.scan==54?161:160;
        if(key==17) key=extended?163:162;
        if(key==18) key=extended?165:164;
        if(key==13 && extended) key=NumpadEnter;
        HashSet<int> keys;
        if(!Devices.TryGetValue(data.device,out keys)) Devices[data.device]=keys=new HashSet<int>();
        bool changed=(data.flags&1)!=0 ? keys.Remove(key) : keys.Add(key);
        if(changed) InputChanged();
        return IntPtr.Zero;
    }
    static int previousPid;
    static bool isPhotoshop;
    public static bool Photoshop() {
        int pid;
        GetWindowThreadProcessId(GetForegroundWindow(),out pid);
        if(pid==previousPid) return isPhotoshop;
        try {
            using(var process=Process.GetProcessById(pid))
                isPhotoshop=process.ProcessName.Equals("Photoshop",StringComparison.OrdinalIgnoreCase);
            previousPid=pid;
            return isPhotoshop;
        }
        catch(Exception) { return false; }
    }
    public static bool Matches(string target,string actual,int flags) {
        return !String.IsNullOrEmpty(target) && actual==target && (flags&1)==0;
    }
    public static IntPtr SecondaryBar(string target) {
        IntPtr bar=IntPtr.Zero;
        while((bar=FindWindowEx(IntPtr.Zero,bar,"Shell_SecondaryTrayWnd",null))!=IntPtr.Zero) {
            var info=new Monitor {size=Marshal.SizeOf(typeof(Monitor))};
            if(GetMonitorInfo(MonitorFromWindow(bar,0),ref info) && Matches(target,info.name,info.flags)) return bar;
        }
        return IntPtr.Zero;
    }
    // Once parked, the taskbar no longer intersects a monitor. Keep its original
    // handle and monitor instead of looking it up by its new screen coordinates.
    sealed class ParkedTaskbar {
        const int MoveOnly=0x0001|0x0004|0x0010; // NOSIZE | NOZORDER | NOACTIVATE
        readonly IntPtr window,monitor;
        readonly int processId;
        readonly string target;
        readonly NativeRect screen;
        readonly NativeRect original;
        bool moved,hidden;
        ParkedTaskbar(IntPtr bar,IntPtr display,string device,NativeRect bounds,NativeRect rect) {
            window=bar;monitor=display;target=device;screen=bounds;original=rect;
            GetWindowThreadProcessId(window,out processId);
        }
        public static ParkedTaskbar Find(string target) {
            var bar=SecondaryBar(target);
            if(bar==IntPtr.Zero) return null;
            var display=MonitorFromWindow(bar,0);
            var info=new Monitor {size=Marshal.SizeOf(typeof(Monitor))};
            NativeRect rect;
            if(!GetMonitorInfo(display,ref info) || !Matches(target,info.name,info.flags) ||
                !GetWindowRect(bar,out rect) || rect.right<=rect.left || rect.bottom<=rect.top) return null;
            return new ParkedTaskbar(bar,display,target,info.bounds,rect);
        }
        bool SameWindow() {
            int pid;
            GetWindowThreadProcessId(window,out pid);
            if(pid!=processId) return false;
            var name=new StringBuilder(64);
            return GetClassName(window,name,name.Capacity)>0 && name.ToString()=="Shell_SecondaryTrayWnd";
        }
        bool SameDisplay() {
            var info=new Monitor {size=Marshal.SizeOf(typeof(Monitor))};
            return GetMonitorInfo(monitor,ref info) && Matches(target,info.name,info.flags) &&
                info.bounds.left==screen.left && info.bounds.top==screen.top &&
                info.bounds.right==screen.right && info.bounds.bottom==screen.bottom;
        }
        public bool Update() {
            NativeRect rect;
            if(!SameWindow() || !SameDisplay() || !GetWindowRect(window,out rect)) return false;
            int y=screen.bottom+2;
            if(moved && rect.top==y && MonitorFromWindow(window,0)==IntPtr.Zero) return true;
            if(MonitorFromWindow(window,0)!=monitor) return false;
            if(!hidden) {
                var parked=new NativeRect {left=original.left,right=original.left+rect.right-rect.left,
                    top=y,bottom=y+rect.bottom-rect.top};
                if(MonitorFromRect(ref parked,0)==IntPtr.Zero &&
                    SetWindowPos(window,IntPtr.Zero,parked.left,y,0,0,MoveOnly)) {
                    moved=true;
                    if(GetWindowRect(window,out rect) && rect.top==y) return true;
                }
            }
            // A stacked display or a shell that rejects repositioning needs the visibility fallback.
            if(IsWindowVisible(window)) hidden=ShowWindowAsync(window,0) || hidden;
            return true;
        }
        public void Restore() {
            if(!SameWindow()) return;
            NativeRect rect;
            if(moved && GetWindowRect(window,out rect) && rect.top==screen.bottom+2)
                SetWindowPos(window,IntPtr.Zero,original.left,original.top,0,0,MoveOnly);
            if(hidden) ShowWindowAsync(window,8);
        }
    }
    public static void Guard(int parent,string target,string eventName) {
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        using(var stop=EventWaitHandle.OpenExisting(eventName))
        using(var owner=Process.GetProcessById(parent)) {
            ParkedTaskbar bar=null;
            try {
                do {
                    if(bar==null) bar=ParkedTaskbar.Find(target);
                    if(bar!=null && !bar.Update()) {
                        bar.Restore();
                        bar=null;
                    }
                } while(!owner.HasExited && !stop.WaitOne(350));
            } finally {
                if(bar!=null) bar.Restore();
            }
        }
    }
    static EventWaitHandle signal;
    static Process guard;
    public static void Watch(string target) {
        if(signal!=null) {
            signal.Set();
            if(guard!=null) { guard.WaitForExit(1500); guard.Dispose(); }
            signal.Dispose();
            signal=null;
            guard=null;
        }
        if(String.IsNullOrEmpty(target)) return;
        var name="VitraBar"+Guid.NewGuid().ToString("N");
        signal=new EventWaitHandle(false,EventResetMode.ManualReset,name);
        using(var self=Process.GetCurrentProcess())
            guard=Process.Start(new ProcessStartInfo(self.MainModule.FileName,"guard "+self.Id+" "+target+" "+name){UseShellExecute=false,CreateNoWindow=true});
    }
}
