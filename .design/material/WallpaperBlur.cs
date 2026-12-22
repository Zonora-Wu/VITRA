using System;
using System.Drawing;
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
    SpriteVisual sprite;
    CompositionBackdropBrush backdrop;
    public IntPtr Handle {get{return hwnd;}}
    public void Start(Rectangle area,int amount) {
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
        sprite=compositor.CreateSpriteVisual();
        sprite.Size=new System.Numerics.Vector2(area.Width,area.Height);
        sprite.Brush=backdrop;
        target.Root=sprite;
        SetAmount(amount);
        if(!Desktop.SetWindowPos(hwnd,new IntPtr(1),area.Left,area.Top,area.Width,area.Height,0x0050))
            throw new InvalidOperationException("无法定位壁纸层");
    }
    public void SetAmount(int value) {
        float intensity=Math.Max(0,Math.Min(100,value))/100f;
        sprite.Opacity=intensity;
    }
    public void Dispose() {
        if(hwnd==IntPtr.Zero && compositor==null) return;
        if(target!=null) target.Root=null;
        if(sprite!=null) sprite.Dispose();
        if(backdrop!=null) backdrop.Dispose();
        if(target!=null) target.Dispose();
        if(compositor!=null) compositor.Dispose();
        compositor=null;
        if(hwnd!=IntPtr.Zero) DestroyWindow(hwnd);
        hwnd=IntPtr.Zero;
    }
}
