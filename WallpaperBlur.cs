using System;
using System.Drawing;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

// WinRT composition draws the backdrop on the GPU. The keyboard and controls
// remain in their own independent windows above this layer.
sealed class WallpaperBlur : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct QueueOptions { public int Size,ThreadType,Apartment; }
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options,out IntPtr controller);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateWindowEx(int ex,string cls,string name,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint color,byte alpha,uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopInterop {
        void CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)]bool topmost,out IntPtr result);
    }
    // One dispatcher queue for the WPF UI thread, shared across display reconnects.
    static IntPtr queue;
    IntPtr hwnd;
    Compositor compositor;
    DesktopWindowTarget target;
    ContainerVisual root;
    SpriteVisual shade,sheen;
    readonly List<SpriteVisual> bands=new List<SpriteVisual>();
    readonly List<float> density=new List<float>();
    readonly List<IDisposable> resources=new List<IDisposable>();
    CompositionBackdropBrush backdrop;
    public IntPtr Handle {get{return hwnd;}}
    public void Start(Rectangle area,int amount,int finish=0) {
        if(queue==IntPtr.Zero && Windows.System.DispatcherQueue.GetForCurrentThread()==null)
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new QueueOptions{Size=12,ThreadType=2,Apartment=2},out queue));
        compositor=new Compositor();
        // No redirection bitmap, no activation, hidden from Alt+Tab, click-through.
        int style=0x00200000|0x08000000|0x80|0x20|0x80000;
        hwnd=CreateWindowEx(style,"STATIC","VITRA Wallpaper",unchecked((int)0x80000000),area.Left,area.Top,area.Width,area.Height,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(hwnd==IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        int yes=1;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd,17,ref yes,4));
        DwmSetWindowAttribute(hwnd,3,ref yes,4);
        if(!SetLayeredWindowAttributes(hwnd,0,255,2)) throw new InvalidOperationException("无法启用鼠标穿透");
        IntPtr ptr;
        ((IDesktopInterop)(object)compositor).CreateDesktopWindowTarget(hwnd,false,out ptr);
        try {target=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(ptr);}
        finally {Marshal.Release(ptr);}
        backdrop=compositor.CreateHostBackdropBrush();
        root=compositor.CreateContainerVisual();
        root.Size=new Vector2(area.Width,area.Height);
        // Host backdrop brushes cannot be masked. Share one brush over disjoint
        // pixel-aligned strips, keeping their total area equal to one full screen.
        int count=Math.Min(48,area.Height);
        for(int i=0;i<count;i++) {
            int y=i*area.Height/count,end=(i+1)*area.Height/count;
            var band=Layer(backdrop);
            band.Offset=new Vector3(0,y,0);
            band.Size=new Vector2(area.Width,end-y);
            bands.Add(band);
            float distance=Math.Abs((2*i+1f)/count-1);
            float edge=distance*distance*(3-2*distance);
            density.Add(.24f+.64f*edge*edge);
        }
        // A neutral smoky base keeps the white legends readable on bright backgrounds.
        shade=Layer(Gradient(new Vector2(.5f,0),new Vector2(.5f,1),
            0,0x5C0B121D, .16,0x3C101925, .43,0x34121B28, .75,0x54101721, 1,0x90060B13));
        sheen=Layer(Gradient(new Vector2(0,0),new Vector2(.84f,1),
            0,0x46E7F6FF, .17,0x18D5EBFF, .37,0x02D5EBFF, .53,0x14F4FAFF,
            .69,0x00F4FAFF, .93,0x06C7DEFF, 1,0x1ED7F2FF));
        target.Root=root;
        SetAmount(amount,finish);
        if(!Desktop.SetWindowPos(hwnd,new IntPtr(1),area.Left,area.Top,area.Width,area.Height,0x0050))
            throw new InvalidOperationException("无法定位壁纸层");
    }
    T Keep<T>(T item) where T:IDisposable {
        resources.Add(item);
        return item;
    }
    SpriteVisual Layer(CompositionBrush brush) {
        var visual=Keep(compositor.CreateSpriteVisual());
        visual.Size=root.Size;
        visual.Brush=brush;
        root.Children.InsertAtTop(visual);
        return visual;
    }
    CompositionLinearGradientBrush Gradient(Vector2 start,Vector2 end,params double[] pairs) {
        var brush=Keep(compositor.CreateLinearGradientBrush());
        brush.StartPoint=start;
        brush.EndPoint=end;
        for(int i=0;i<pairs.Length;i+=2) {
            uint argb=(uint)pairs[i+1];
            var color=Windows.UI.Color.FromArgb((byte)(argb>>24),(byte)(argb>>16),(byte)(argb>>8),(byte)argb);
            brush.ColorStops.Add(Keep(compositor.CreateColorGradientStop((float)pairs[i],color)));
        }
        return brush;
    }
    public void SetAmount(int value,int finish=0) {
        float t=Math.Max(0,Math.Min(100,value))/100f;
        bool classic=finish==2,smoke=finish==1;
        for(int i=0;i<bands.Count;i++)
            bands[i].Opacity=classic?t:t*density[i]*(smoke?.82f:.62f);
        shade.Opacity=classic?0:t*(smoke?1f:.49f);
        sheen.Opacity=classic?0:t*(smoke?.46f:.82f);
    }
    public void Dispose() {
        if(hwnd==IntPtr.Zero && compositor==null) return;
        if(target!=null) target.Root=null;
        if(root!=null) {root.Children.RemoveAll();root.Dispose();}
        for(int i=resources.Count-1;i>=0;i--) resources[i].Dispose();
        resources.Clear();
        if(backdrop!=null) backdrop.Dispose();
        if(target!=null) target.Dispose();
        if(compositor!=null) compositor.Dispose();
        compositor=null;
        if(hwnd!=IntPtr.Zero) DestroyWindow(hwnd);
        hwnd=IntPtr.Zero;
    }
}
