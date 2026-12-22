using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Pixels=System.Drawing;
using Forms=System.Windows.Forms;

partial class ControlCenter {
    Window trayPanel;
    void DismissTray() {if(trayPanel!=null) trayPanel.Close();}
    const int TrayInset=8;
    static Pixels.Point TrayOrigin(Pixels.Point anchor,Pixels.Rectangle work,int width,int height) {
        int left=work.Left+TrayInset,top=work.Top+TrayInset;
        int x=Math.Max(left,Math.Min(anchor.X-width/2,work.Right-width-TrayInset));
        int y=anchor.Y-height-10;
        if(y<top && anchor.Y+10+height<=work.Bottom-TrayInset) y=anchor.Y+10;
        return new Pixels.Point(x,Math.Max(top,Math.Min(y,work.Bottom-height-TrayInset)));
    }
    void ShowTray() {
        var point=Forms.Cursor.Position;
        ShowTrayAt(point,Forms.Screen.FromPoint(point).WorkingArea);
    }
    static DoubleAnimation TrayTween(double from,double to,int ms) {
        return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
    }
    static void RevealTray(Border surface,Pixels.Point anchor,Pixels.Rectangle rect) {
        // Only the content moves. The HWND, backdrop and hit area stay at the final bounds.
        bool above=anchor.Y>=rect.Top+rect.Height/2;
        double pivot=Math.Max(0,Math.Min(1,(anchor.X-rect.Left)/(double)Math.Max(1,rect.Width)));
        surface.RenderTransformOrigin=new Point(pivot,above?1:0);
        var zoom=new ScaleTransform();
        var slide=new TranslateTransform();
        surface.RenderTransform=new TransformGroup{Children={zoom,slide}};
        surface.Opacity=1;
        surface.BeginAnimation(OpacityProperty,TrayTween(0,1,145));
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty,TrayTween(.975,1,185));
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty,TrayTween(.975,1,185));
        slide.BeginAnimation(TranslateTransform.YProperty,TrayTween(above?6:-6,0,185));
    }
    void HideTray(Window window) {
        if(trayPanel!=window || !window.IsHitTestVisible) return;
        if(!SystemParameters.ClientAreaAnimation) {DismissTray();return;}
        window.IsHitTestVisible=false;
        var surface=(Border)window.Content;
        var fade=TrayTween(surface.Opacity,0,90);
        fade.EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseIn};
        fade.Completed+=(o,e)=>{if(trayPanel==window) DismissTray();};
        surface.Opacity=0;
        surface.BeginAnimation(OpacityProperty,fade);
    }
    void ShowTrayAt(Pixels.Point point,Pixels.Rectangle bounds) {
        DismissTray();
        if(s.Mode==0 && IsNight()!=night) DrawUI();
        var window=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            Topmost=!testing,ShowActivated=!testing,FontFamily=FontFamily,FontSize=14,Width=324,SizeToContent=SizeToContent.Height,
            UseLayoutRounding=true,WindowStartupLocation=WindowStartupLocation.Manual};
        trayPanel=window;
        bool animate=SystemParameters.ClientAreaAnimation;
        var surface=new Border{Child=TrayContents(),Opacity=animate?0:1};
        window.Content=surface;
        var handle=new WindowInteropHelper(window).EnsureHandle();
        Glass(window);
        const int disableTransitions=3; // DWMWA_TRANSITIONS_FORCEDISABLED
        int enabled=1;
        DwmSetWindowAttribute(handle,disableTransitions,ref enabled,4);
        const int moveOnly=0x0001|0x0004|0x0010;
        // Measure before showing so even the first native placement is next to the tray.
        surface.Measure(new Size(window.Width,double.PositiveInfinity));
        var initialScale=HwndSource.FromHwnd(handle).CompositionTarget.TransformToDevice;
        int width=Math.Min(bounds.Width-2*TrayInset,(int)Math.Ceiling(window.Width*initialScale.M11));
        int height=Math.Min(bounds.Height-2*TrayInset,(int)Math.Ceiling(surface.DesiredSize.Height*initialScale.M22));
        var start=TrayOrigin(point,bounds,width,height);
        Desktop.SetWindowPos(handle,IntPtr.Zero,start.X,start.Y,width,height,0x0014);
        Action position=()=>{
            if(trayPanel!=window) return;
            var source=HwndSource.FromHwnd(handle);
            if(source==null || source.CompositionTarget==null) return;
            var scale=source.CompositionTarget.TransformToDevice;
            window.MaxHeight=Math.Floor((bounds.Height-2*TrayInset)/scale.M22);
            window.MaxWidth=Math.Floor((bounds.Width-2*TrayInset)/scale.M11);
            window.UpdateLayout();
            var rect=Desktop.WindowBounds(handle);
            var origin=TrayOrigin(point,bounds,rect.Width,rect.Height);
            if(rect.Location!=origin) Desktop.SetWindowPos(handle,IntPtr.Zero,origin.X,origin.Y,0,0,moveOnly);
        };
        // SizeToContent can resize the native window after WPF raises SizeChanged.
        window.SizeChanged+=(o,e)=>window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,position);
        window.ContentRendered+=(o,e)=>position();
        // Close can synchronously raise Deactivated before Closed. Detach first.
        window.Closing+=(o,e)=>{if(window==trayPanel) trayPanel=null;};
        window.Deactivated+=(o,e)=>HideTray(window);
        window.KeyDown+=(o,e)=>{if(e.Key==Key.Escape) HideTray(window);};
        position();
        window.Show();
        position();
        if(animate && trayPanel==window && window.IsHitTestVisible)
            RevealTray(surface,point,Desktop.WindowBounds(handle));
        if(!testing) window.Activate();
    }
    void UpdateTray() {
        Changed();RefreshOptions();
        if(trayPanel!=null) ((Border)trayPanel.Content).Child=TrayContents();
    }
    Button TraySwitch(string icon,string title,bool active,Action command) {
        var button=ActionButton("",command);
        var line=new DockPanel{Width=245};
        line.Children.Add(IconText(icon,title,ink));
        line.Children.Add(SwitchTrack(active));
        button.Content=line;
        System.Windows.Automation.AutomationProperties.SetHelpText(button,active?"已开启":"已关闭");
        button.Height=42;
        button.Background=panel;
        button.Margin=new Thickness(0,0,0,4);
        button.MouseLeave+=(o,e)=>button.Background=panel;
        System.Windows.Automation.AutomationProperties.SetName(button,title);
        return button;
    }
    FrameworkElement TrayContents() {
        var content=new StackPanel{Margin=new Thickness(16,15,16,12)};
        var header=new DockPanel{Margin=new Thickness(3,0,0,13)};
        header.Children.Add(new Image{Source=AppLogo,Width=36,Height=36,Margin=new Thickness(0,0,12,0)});
        var info=new StackPanel();
        var name=Label("VITRA",17);
        name.FontWeight=FontWeights.SemiBold;
        info.Children.Add(name);
        info.Children.Add(Label(OutputState(),12,muted));
        header.Children.Add(info);
        var open=ActionButton("打开",()=>{DismissTray();Open();},true);
        open.HorizontalAlignment=HorizontalAlignment.Right;
        header.Children.Add(open);
        content.Children.Add(header);
        if(Output.Target()!=null || s.Output) {
            content.Children.Add(TraySwitch("image","副屏输出",s.Output,()=>{
                s.Output=!s.Output;s.HideContent=false;SyncOutput();UpdateTray();
            }));
            if(s.Output && s.TrayContent) content.Children.Add(TraySwitch("layers","键盘和桌面组件",!s.HideContent,()=>{
                ToggleContent();if(trayPanel!=null) ((Border)trayPanel.Content).Child=TrayContents();
            }));
        } else {
            var choose=ActionButton("",()=>{DismissTray();Open();Navigate(0);});
            choose.Content=IconText("image","选择副屏",accentText);
            choose.Margin=new Thickness(0,0,0,4);
            choose.Height=40;
            content.Children.Add(choose);
        }
        if(s.TrayLighting) content.Children.Add(TraySwitch("sun","屏幕灯效",s.LightingEnabled,()=>{s.LightingEnabled=!s.LightingEnabled;UpdateTray();}));
        if(s.TrayThemes) {
            var label=Label("键盘外观",12,muted);
            label.Margin=new Thickness(4,10,0,3);
            content.Children.Add(label);
            var group=new UniformGrid{Rows=1,Columns=3};
            for(int i=0;i<themes.Length;i++) {
                int index=i;
                var theme=ActionButton(themes[i],()=>{s.Theme=index;UpdateTray();},i==s.Theme);
                var fill=i==s.Theme?panel:Brushes.Transparent;
                theme.Background=fill;
                theme.MouseLeave+=(o,e)=>theme.Background=fill;
                theme.Margin=new Thickness(2);
                if(i==s.Theme) theme.FontWeight=FontWeights.SemiBold;
                group.Children.Add(theme);
            }
            content.Children.Add(new Border{Child=group,CornerRadius=new CornerRadius(10),Background=control,Padding=new Thickness(1)});
        }
        var footer=new DockPanel{Margin=new Thickness(0,12,0,0)};
        var prefs=ActionButton("",()=>{DismissTray();Open();OpenSheet("偏好设置",Preferences);});
        prefs.Content=IconText("settings","偏好设置",ink,13);
        footer.Children.Add(prefs);
        var quit=ActionButton("退出 VITRA",()=>{Cleanup();Application.Current.Shutdown();});
        quit.HorizontalAlignment=HorizontalAlignment.Right;
        quit.Margin=new Thickness(0,2,0,2);
        footer.Children.Add(quit);
        content.Children.Add(new Border{Child=footer,BorderThickness=new Thickness(0,1,0,0),BorderBrush=divider,Margin=new Thickness(0,12,0,0)});
        var scroll=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        return new Border{Background=Frost(),Child=scroll,BorderBrush=divider,BorderThickness=new Thickness(1)};
    }
}
