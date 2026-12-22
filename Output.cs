using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using Forms=System.Windows.Forms;

class Output {
    Window layer;
    WallpaperBlur wallpaper;
    public string WallpaperError {get;private set;}
    public void SyncWallpaper() {
        var settings=Board.Config;
        WallpaperError=null;
        if(current==null || !settings.Output || settings.WallpaperStrength<=0) {
            ClearWallpaper();
            return;
        }
        try {
            if(wallpaper==null) {
                wallpaper=new WallpaperBlur();
                wallpaper.Start(bounds,settings.WallpaperStrength,settings.WallpaperFinish);
            } else wallpaper.SetAmount(settings.WallpaperStrength,settings.WallpaperFinish);
        } catch(Exception ex) {
            ClearWallpaper();
            System.Diagnostics.Trace.WriteLine(ex);
            WallpaperError="当前系统无法启用壁纸毛玻璃";
        }
    }
    void ClearWallpaper() {
        var old=wallpaper;
        wallpaper=null;
        if(old!=null) old.Dispose();
    }
    Window smartWindow,smartInput;
    public SmartBar Bar {get;private set;}
    public void SyncBar() {
        var settings=Board.Config;
        if(current==null || !settings.Bar.Enabled) {
            if(smartWindow!=null) {
                Bar.CloseDetails();
                smartInput.Close();smartInput=null;
                smartWindow.Close();smartWindow=null;Bar=null;
            }
            return;
        }
        if(smartWindow==null) {
            smartWindow=Popup(true);
            smartWindow.Content=Bar=new SmartBar(false);
            smartInput=Popup(false);
            smartInput.Background=Brushes.Transparent;
            smartInput.Content=Bar.InputSurface;
        }
        Bar.Resize();
        int height=(int)Math.Round(bounds.Height*settings.Bar.Fraction(settings.Header));
        Place(smartWindow,bounds.Left,bounds.Top,bounds.Width,height);
        Place(smartInput,bounds.Left,bounds.Top,bounds.Width,height);
        Bar.Refresh(true);
    }
    public Board View;
    readonly Window[] calendars=new Window[4];
    readonly List<Window> buttons=new List<Window>();
    System.Drawing.Rectangle bounds;
    string current;
    bool guarded;
    public static Forms.Screen[] Screens() { return Forms.Screen.AllScreens.Where(m=>!m.Primary).ToArray(); }
    public static Forms.Screen Target() { return Screens().FirstOrDefault(m=>m.DeviceName==Board.Config.Target); }
    static Window Popup(bool pass) {
        var panel=new Window {WindowStyle=WindowStyle.None,AllowsTransparency=true,Topmost=true,Focusable=false,
            ShowInTaskbar=false,ShowActivated=false,ResizeMode=ResizeMode.NoResize,Width=1,Height=1,
            Background=pass?Brushes.Transparent:new SolidColorBrush(Color.FromArgb(1,0,0,0))};
        var handle=new WindowInteropHelper(panel).EnsureHandle();
        Desktop.SetWindowLong(handle,-20,Desktop.GetWindowLong(handle,-20)|0x08000080|(pass?32:0));
        return panel;
    }
    static void Place(Window window,int x,int y,int width,int height) {
        if(!window.IsVisible) window.Show();
        Desktop.SetWindowPos(new WindowInteropHelper(window).Handle,new IntPtr(-1),x,y,width,height,0x10);
    }
    public void Sync() {
        var s=Board.Config;
        var target=Target();
        if(!s.Output || target==null) { Close(); return; }
        if(current!=target.DeviceName || bounds!=target.Bounds || guarded!=s.HideBar) {
            Close();
            current=target.DeviceName;
            bounds=target.Bounds;
            guarded=s.HideBar;
            if(guarded) Desktop.Watch(current);
        }
        if(s.HideContent) CloseContent();
        else if(layer==null) {
            layer=Popup(true);
            layer.Content=View=new Board();
            View.LayoutReady=QueueControls;
            Place(layer,bounds.X,bounds.Y,bounds.Width,bounds.Height);
        }
        SyncWallpaper();
        SyncBar();
    }
    bool controlsQueued;
    [DllImport("user32")] static extern bool EnableWindow(IntPtr window,bool enabled);
    public void KeepMusicInteractive(Window dialog) {
        // WPF disables all windows on this thread when entering ShowDialog.
        dialog.Loaded+=(sender,e)=>{
            foreach(var button in buttons) EnableWindow(new WindowInteropHelper(button).Handle,true);
            foreach(var w in calendars) if(w!=null) EnableWindow(new WindowInteropHelper(w).Handle,true);
            if(smartInput!=null) EnableWindow(new WindowInteropHelper(smartInput).Handle,true);
        };
    }
    void QueueControls() {
        if(controlsQueued) return;
        controlsQueued=true;
        layer.Dispatcher.BeginInvoke(new Action(PlaceControls));
    }
    void PlaceControls() {
        controlsQueued=false;
        if(View==null || View.ActualWidth<1) return;
        for(int i=0;i<4;i++) {
            var r=View.DateAreas[i];
            if(r.Width<=0 || r.Height<=0) {
                if(calendars[i]!=null) {calendars[i].Close();calendars[i]=null;}
                continue;
            }
            if(calendars[i]==null) {
                int slot=i;
                var w=calendars[i]=Popup(false);
                w.Cursor=System.Windows.Input.Cursors.Hand;
                w.MouseWheel+=(o,e)=>{if(View!=null) View.BrowseDate(slot,e.Delta);e.Handled=true;};
                w.MouseLeftButtonDown+=(o,e)=>{if(View!=null) View.BrowseDate(slot,0);e.Handled=true;};
            }
            var a=View.PointToScreen(r.TopLeft);
            var b=View.PointToScreen(r.BottomRight);
            Place(calendars[i],(int)a.X,(int)a.Y,(int)(b.X-a.X),(int)(b.Y-a.Y));
        }
        int used=0;
        for(int i=0;i<View.Buttons.Count;i++) {
            Rect rect=View.Buttons[i];
            if(rect.IsEmpty) continue;
            if(used>=buttons.Count) {
                var hit=Popup(false);
                hit.Cursor=System.Windows.Input.Cursors.Hand;
                var handle=new WindowInteropHelper(hit).Handle;
                var target=new MusicHitTarget();
                hit.Tag=target;
                HwndSource.FromHwnd(handle).AddHook(target.Receive);
                buttons.Add(hit);
            }
            var button=buttons[used++];
            ((MusicHitTarget)button.Tag).Action=i%MusicWidget.Controls;
            var start=View.PointToScreen(rect.TopLeft);
            var end=View.PointToScreen(rect.BottomRight);
            int left=(int)Math.Round(start.X),top=(int)Math.Round(start.Y);
            Place(button,left,top,Math.Max(1,(int)Math.Round(end.X)-left),Math.Max(1,(int)Math.Round(end.Y)-top));
        }
        while(buttons.Count>used) { buttons[used].Close(); buttons.RemoveAt(used); }
    }
    void CloseContent() {
        if(layer==null) return;
        View.LayoutReady=null;
        foreach(var button in buttons) button.Close();
        buttons.Clear();
        foreach(var w in calendars) if(w!=null) w.Close();
        Array.Clear(calendars,0,4);
        layer.Close();
        View=null;
        layer=null;
    }
    public void Close() {
        ClearWallpaper();
        WallpaperError=null;
        CloseContent();
        if(guarded) Desktop.Watch(null);
        guarded=false;
        current=null;
        SyncBar();
    }
}

// The overlay never activates. Handle its small control windows in client pixels,
// including drags that continue outside the volume or seek bar.
sealed class MusicHitTarget {
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int Left,Top,Right,Bottom; }
    [DllImport("user32")] static extern bool GetClientRect(IntPtr window,out Bounds bounds);
    [DllImport("user32")] static extern IntPtr SetCapture(IntPtr window);
    [DllImport("user32")] static extern IntPtr GetCapture();
    [DllImport("user32")] static extern bool ReleaseCapture();
    public int Action;
    bool dragging;
    static double Fraction(IntPtr window,IntPtr position) {
        Bounds bounds;
        GetClientRect(window,out bounds);
        int x=unchecked((short)position.ToInt64());
        return (double)x/Math.Max(1,bounds.Right-1);
    }
    public IntPtr Receive(IntPtr window,int message,IntPtr wParam,IntPtr lParam,ref bool handled) {
        switch(message) {
            case 0x201: // WM_LBUTTONDOWN
            case 0x203: // WM_LBUTTONDBLCLK
                handled=true;
                if(Action==3 || Action==5) {
                    SetCapture(window);
                    dragging=GetCapture()==window;
                    MusicWidget.Adjust(Action,Fraction(window,lParam),!dragging);
                } else MusicWidget.Click(Action);
                break;
            case 0x200: // WM_MOUSEMOVE
                if(dragging) {
                    handled=true;
                    MusicWidget.Adjust(Action,Fraction(window,lParam),false);
                }
                break;
            case 0x202: // WM_LBUTTONUP
                handled=true;
                if(dragging) {
                    dragging=false;
                    MusicWidget.Adjust(Action,Fraction(window,lParam),true);
                    ReleaseCapture();
                }
                break;
            case 0x215: // WM_CAPTURECHANGED
                if(dragging && Action==3) MusicWidget.DragPosition=-1;
                dragging=false;
                break;
        }
        return IntPtr.Zero;
    }
}
