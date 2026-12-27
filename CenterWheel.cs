using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

// Page numbers >= 0 refer to configured slots. Transient pages never enter settings.
static class CenterPages {
    public const int Agent=-2,Media=-1;
    public static bool Available(int page,BarModule[] modules,bool agent,bool media) {
        if(page==Agent) return agent;
        if(page==Media) return media;
        return modules[page]!=BarModule.Empty && modules[page]!=BarModule.Music;
    }
    public static int Next(int current,int direction,BarModule[] modules,bool agent,bool media) {
        int page=current;
        for(int n=0;n<modules.Length+2;n++) {
            page+=direction;
            if(page>=modules.Length) page=Agent;
            if(page<Agent) page=modules.Length-1;
            if(Available(page,modules,agent,media)) return page;
        }
        return current;
    }
}

sealed partial class SmartBar {
    bool choseMedia;
    CenterWheel centerWheel;
    bool CenterMusic {
        get {
            return Board.Music.Playing && Board.Music.HasSession &&
                Config.Slots[0].Modules[Index(0)]!=BarModule.Music &&
                Config.Slots[2].Modules[Index(2)]!=BarModule.Music;
        }
    }
    bool CanCycleCenter() {
        int count=(HasAgent?1:0)+(CenterMusic?1:0);
        foreach(var m in Config.Slots[1].Modules)
            if(m!=BarModule.Empty && m!=BarModule.Music) count++;
        return count>1 || (count==1 && !Takeover && VisibleModule(1)==BarModule.Empty);
    }
    void StepCenter(int direction) {
        var modules=Config.Slots[1].Modules;
        var visible=VisibleModule(1);
        int current=Takeover?CenterPages.Agent:visible==BarModule.Music?CenterPages.Media:Index(1);
        if(current>=0 && modules[current]!=visible) current=Array.IndexOf(modules,visible);
        int next=CenterPages.Next(current,direction,modules,HasAgent,CenterMusic);
        ShowAgent=next==CenterPages.Agent;
        choseMedia=next==CenterPages.Media;
        if(next>=0) Select(1,next);
        CloseDetails();
        slider=null;
        Refresh(true);
    }
    [DllImport("user32.dll")]
    static extern bool LogicalToPhysicalPointForPerMonitorDPI(IntPtr window,ref System.Drawing.Point point);
    // Low-level wheel coordinates are physical pixels even on mixed-DPI monitors.
    static Point ScreenPixel(FrameworkElement cell,Point local) {
        var point=cell.PointToScreen(local);
        var pixel=new System.Drawing.Point((int)Math.Round(point.X),(int)Math.Round(point.Y));
        var source=PresentationSource.FromVisual(cell) as System.Windows.Interop.HwndSource;
        if(source!=null && LogicalToPhysicalPointForPerMonitorDPI(source.Handle,ref pixel))
            return new Point(pixel.X,pixel.Y);
        return point;
    }
    void UpdateCenterWheel() {
        if(!HasAgent || (!ShowAgent && VisibleModule(1)==BarModule.Empty)) ShowAgent=true;
        if(editor) return;
        if(!CenterMusic) {
            if(choseMedia && HasAgent) ShowAgent=true;
            choseMedia=false;
        }
        var cell=cells[1];
        if(!CanCycleCenter() || !cell.IsLoaded || cell.ActualWidth<=0) {StopCenterWheel();return;}
        if(centerWheel==null) centerWheel=new CenterWheel(Dispatcher,delta=>{
            if(IsVisible && Config.Enabled && CanCycleCenter()) StepCenter(delta<0?1:-1);
        });
        centerWheel.Area=new Rect(ScreenPixel(cell,new Point()),ScreenPixel(cell,new Point(cell.ActualWidth,cell.ActualHeight)));
    }
    void StopCenterWheel() {
        if(centerWheel!=null) centerWheel.Dispose();
        centerWheel=null;
    }
}

// A transparent WPF overlay cannot receive wheel events over click-through text.
// Keep the callback off the UI thread and pass all other mouse input straight on.
sealed class CenterWheel : IDisposable {
    delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookExW(int id,Hook callback,IntPtr module,uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandleW(IntPtr name);
    readonly Dispatcher ui;
    readonly Action<int> step;
    readonly Hook callback;
    volatile Dispatcher loop;
    volatile bool disposed;
    sealed class Region {public Rect Bounds;}
    volatile Region region;
    public Rect Area {set {if(region==null || region.Bounds!=value) region=new Region{Bounds=value};}}
    public CenterWheel(Dispatcher ui,Action<int> step) {
        this.ui=ui;this.step=step;callback=Handle;
        new Thread(Run){IsBackground=true,Name="VITRA center wheel"}.Start();
    }
    void Run() {
        loop=Dispatcher.CurrentDispatcher;
        if(disposed) return;
        var handle=SetWindowsHookExW(14,callback,GetModuleHandleW(IntPtr.Zero),0);
        if(handle==IntPtr.Zero) return;
        try {Dispatcher.Run();}
        finally {UnhookWindowsHookEx(handle);GC.KeepAlive(callback);}
    }
    int pending;
    IntPtr Handle(int code,IntPtr message,IntPtr data) {
        if(code>=0 && message==(IntPtr)0x020A && !disposed) {
            var area=region;
            if(area!=null && area.Bounds.Contains(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4))) {
                int delta=Marshal.ReadInt32(data,8)>>16;
                if(Math.Sign(pending)!=Math.Sign(delta)) pending=0;
                pending+=delta;
                while(Math.Abs(pending)>=120) {
                    int direction=Math.Sign(pending);
                    pending-=direction*120;
                    ui.BeginInvoke(new Action(()=>{if(!disposed) step(direction);}));
                }
                return (IntPtr)1;
            }
            pending=0;
        }
        return CallNextHookEx(IntPtr.Zero,code,message,data);
    }
    public void Dispose() {
        disposed=true;
        var dispatcher=loop;
        if(dispatcher!=null) dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
    }
}
