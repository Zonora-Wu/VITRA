using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

partial class ControlCenter {
    Brush accentText;
    Window sheet;
    StackPanel sheetBody;
    Action renderSheet;
    bool renderingSheet;
    readonly string[] accents={"蓝色","紫色","青色","玫红"};
    readonly string[] navIcons={"image","type","sun","layers","crop"};
    void Palette() {
        frost=null;
        ink=Paint(night?"#F6F7FA":"#192233");
        muted=Paint(night?"#BEC6D4":"#536178");
        panel=Paint(night?"#92333641":"#CDFFFFFF");
        control=Paint(night?"#20FFFFFF":"#0F223455");
        divider=Paint(night?"#21FFFFFF":"#140D2541");
        int i=Math.Max(0,Math.Min(3,s.InterfaceColor));
        string color=(night?new[]{"#69B2FF","#BB94FF","#4ADCCA","#FF85B1"}:new[]{"#1479EC","#884CE0","#008C81","#D93674"})[i];
        green=Paint(color);
        accentText=night?green:Paint(new[]{"#065EC5","#6D32C4","#006A62","#B51B5C"}[i]);
        selection=Paint((night?"#2A":"#22")+color.Substring(1));
    }
    LinearGradientBrush frost;
    Brush Frost() {
        if(frost!=null) return frost;
        frost=new LinearGradientBrush(new GradientStopCollection{
            new GradientStop(Tint(night?"#233149":"#D1E5FF"),0),
            new GradientStop(Tint(night?"#1F222C":"#F1F4FC"),.47),
            new GradientStop(Tint(night?"#2C253D":"#DCD9F5"),1)},55);
        SetTransparency();
        return frost;
    }
    void SetTransparency() {
        frost.Opacity=s.UseGlass?1-Math.Max(0,Math.Min(50,s.GlassTransparency))/100.0:1;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Insets { public int Left,Right,Top,Bottom; }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr handle,int attr,ref int value,int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr handle,ref Insets margins);
    void Glass(Window window) {
        StyleControls(window);
        var handle=new WindowInteropHelper(window).Handle;
        var fallback=Paint(night?"#1B1E25":"#EFF3FA");
        window.Background=fallback;
        if(handle==IntPtr.Zero) return;
        var source=HwndSource.FromHwnd(handle);
        if(source==null || source.CompositionTarget==null) return;
        int dark=night?1:0,rounded=2,material=s.UseGlass && !SystemParameters.HighContrast?3:1;
        DwmSetWindowAttribute(handle,20,ref dark,4);
        DwmSetWindowAttribute(handle,33,ref rounded,4);
        bool supported=DwmSetWindowAttribute(handle,38,ref material,4)==0;
        var margins=new Insets{Left=supported && material==3?-1:0};
        bool clear=DwmExtendFrameIntoClientArea(handle,ref margins)==0 && supported && material==3;
        if(clear) window.Background=Brushes.Transparent;
        source.CompositionTarget.BackgroundColor=clear?Colors.Transparent:((SolidColorBrush)fallback).Color;
    }
    void PrepareDialog(Window dialog) {
        var content=(UIElement)dialog.Content;
        StyleControls(dialog);
        dialog.Content=null;
        dialog.Content=new Border{Background=Frost(),Child=content};
        dialog.SourceInitialized+=(o,e)=>Glass(dialog);
    }
    StackPanel IconText(string icon,string text,Brush color,double size=14) {
        var stack=new StackPanel{Orientation=Orientation.Horizontal};
        stack.Children.Add(MorphIcons.View(icon,color,16));
        var label=Label(text,size,color);
        label.Margin=new Thickness(11,0,0,0);
        stack.Children.Add(label);
        return stack;
    }
    Grid NavLabel(int index,Brush color) {
        var grid=new Grid{Width=139};
        grid.Children.Add(IconText(index<0?"settings":navIcons[index],index<0?"偏好设置":sections[index],color,15));
        return grid;
    }
    Border Navigation() {
        var nav=new DockPanel{Margin=new Thickness(14,21,14,16),LastChildFill=false};
        var logo=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(8,0,0,32)};
        logo.Children.Add(new Image{Source=AppLogo,Width=39,Height=39});
        var mark=Label("VITRA",22);
        mark.FontWeight=FontWeights.SemiBold;
        mark.Margin=new Thickness(10,0,0,0);
        logo.Children.Add(mark);
        DockPanel.SetDock(logo,Dock.Top);
        nav.Children.Add(logo);
        tabs=new Button[sections.Length];
        for(int i=-1;i<tabs.Length;i++) {
            int index=i;
            var button=ActionButton("",()=>{
                if(index<0) OpenSheet("偏好设置",Preferences);
                else if(page!=index) Navigate(index);
            });
            button.Background=Brushes.Transparent;
            button.Height=43;button.Margin=new Thickness(0,2,0,2);
            button.MouseLeave+=(o,e)=>button.Background=page==index?selection:Brushes.Transparent;
            DockPanel.SetDock(button,i<0?Dock.Bottom:Dock.Top);
            if(i<0) button.Content=NavLabel(-1,ink);
            else tabs[i]=button;
            System.Windows.Automation.AutomationProperties.SetName(button,i<0?"偏好设置":sections[i]);
            nav.Children.Add(button);
        }
        return new Border{Width=199,BorderBrush=divider,BorderThickness=new Thickness(0,0,1,0),Child=nav};
    }
    void CloseSheet() {
        if(sheet!=null) sheet.Close();
    }
    void OpenSheet(string title,Action builder) {
        if(sheet!=null && renderSheet==builder) {RefreshSheet();sheet.Activate();return;}
        CloseSheet();
        renderSheet=builder;
        sheetBody=new StackPanel();
        sheet=new Window{Title=title,Owner=this,ShowInTaskbar=false,FontFamily=FontFamily,FontSize=14,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(780,SystemParameters.WorkArea.Width),
            SizeToContent=SizeToContent.Height,MaxHeight=Math.Min(794,SystemParameters.WorkArea.Height-20),MinWidth=Math.Min(700,SystemParameters.WorkArea.Width),
            MinHeight=195,UseLayoutRounding=true};
        if(testing) {sheet.WindowStartupLocation=WindowStartupLocation.Manual;sheet.Left=-12000;sheet.Top=-12000;sheet.ShowActivated=false;}
        var window=sheet;
        window.Closed+=(o,e)=>{sheet=null;renderSheet=null;sheetBody=null;petStatus=null;};
        window.KeyDown+=(o,e)=>{if(e.Key==Key.Escape && !(e.OriginalSource is TextBox)) window.Close();};
        RefreshSheet();
        window.SourceInitialized+=(o,e)=>Glass(window);
        window.Show();
    }
    void RefreshSheet() {
        if(sheet==null || renderingSheet) return;
        renderingSheet=true;
        var original=options;
        try {
            var host=sheet.Content as Border;
            if(host==null) {
                host=new Border{Padding=new Thickness(22,18,22,16)};
                sheet.Content=host;
            }
            if(host.Child==null) {
                var body=new DockPanel();
                var top=new DockPanel{Margin=new Thickness(1,0,0,12)};
                var close=ActionButton("完成",CloseSheet,true);
                DockPanel.SetDock(close,Dock.Right);
                top.Children.Add(close);
                var title=Label(sheet.Title,20);
                title.FontWeight=FontWeights.SemiBold;
                top.Children.Add(title);
                DockPanel.SetDock(top,Dock.Top);
                body.Children.Add(top);
                body.Children.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=sheetBody});
                host.Child=body;
            }
            var header=(DockPanel)((DockPanel)host.Child).Children[0];
            ((TextBlock)header.Children[1]).Foreground=ink;
            var done=(Button)header.Children[0];
            done.Foreground=accentText;
            done.Background=selection;
            host.Background=Frost();

            sheetBody.Children.Clear();
            options=sheetBody;
            renderSheet();
        } finally {options=original;renderingSheet=false;}
    }
    void DetailLinks(params Button[] items) {
        var line=new WrapPanel{Margin=new Thickness(0,10,0,3)};
        foreach(var item in items) line.Children.Add(item);
        options.Children.Add(line);
    }
    Button Detail(string icon,string label,Action builder) {
        var button=ActionButton("",()=>OpenSheet(label,builder));
        button.Content=IconText(icon,label,accentText);
        button.Margin=new Thickness(0,0,9,4);
        button.MinHeight=38;
        System.Windows.Automation.AutomationProperties.SetName(button,label);
        return button;
    }
}
