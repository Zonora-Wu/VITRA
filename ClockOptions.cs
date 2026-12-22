using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

partial class ControlCenter {
    Board clockPreview;
    StackPanel clockControls;
    void OpenClockSettings() {
        var dialog=new Window {
            Owner=this,Title="时钟设置",WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=672,Height=Math.Min(740,SystemParameters.WorkArea.Height-32),
            ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Background=Background,
            FontFamily=FontFamily,FontSize=14
        };
        var body=new DockPanel{Margin=new Thickness(22,14,22,18)};
        dialog.Content=body;
        var heading=new DockPanel{Margin=new Thickness(2,0,0,12)};
        var done=ActionButton("完成",dialog.Close,true);
        DockPanel.SetDock(done,Dock.Right);
        heading.Children.Add(done);
        heading.Children.Add(Label("时钟设置",22));
        DockPanel.SetDock(heading,Dock.Top);
        body.Children.Add(heading);
        clockPreview=new Board{OnlyWidgets=true,Sample=1,LiveClockPreview=true,Height=172,Width=320};
        var previewBox=new Border{Background=Paint("#24262A"),Child=clockPreview,CornerRadius=new CornerRadius(7),
            Margin=new Thickness(0,0,0,10),Padding=new Thickness(0,8,0,8)};
        DockPanel.SetDock(previewBox,Dock.Top);
        body.Children.Add(previewBox);
        clockControls=new StackPanel();
        body.Children.Add(new ScrollViewer{Content=clockControls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.PreviewKeyDown+=(sender,e)=>{if(e.Key==Key.Escape && !(e.OriginalSource is TextBox)) dialog.Close();};
        try {
            ClockOptions();
            output.KeepMusicInteractive(dialog);
            PrepareDialog(dialog);dialog.ShowDialog();
        } finally {
            clockPreview=null;
            clockControls=null;
            RefreshOptions();
        }
    }
    void UpdateClockControls() {
        Changed();
        ClockOptions();
    }
    void ClockChoice(string title,string[] names,int selected,Action<int> apply) {
        var row=Line(title,clockControls);
        for(int i=0;i<names.Length;i++) {
            int index=i;
            row.Children.Add(ActionButton(names[i],()=>{
                if(index==selected) return;
                apply(index);
                UpdateClockControls();
            },index==selected));
        }
    }
    void ClockOptions() {
        clockControls.Children.Clear();
        var time=s.Time;
        bool legacyOnly=s.Widgets.Contains(WidgetLayout.Analog) && !s.Widgets.Contains(1);
        var styles=new UniformGrid{Rows=1,Columns=6,Margin=new Thickness(0,0,-5,10)};
        foreach(ClockStyle style in Enum.GetValues(typeof(ClockStyle))) {
            var button=ActionButton(style.ToString(),()=>{
                time.Style=style;
                if(legacyOnly) s.Widgets=s.Widgets.Select(type=>type==WidgetLayout.Analog?1:type).ToArray();
                UpdateClockControls();
            },style==(legacyOnly?ClockStyle.Analog:time.Style));
            styles.Children.Add(button);
        }
        clockControls.Children.Add(styles);
        clockPreview.Sample=legacyOnly?WidgetLayout.Analog:1;
        clockPreview.InvalidateVisual();
        ClockChoice("时间格式",new[]{"24 小时制","12 小时制"},time.TwelveHour?1:0,index=>time.TwelveHour=index==1);
        ClockChoice("显示秒数",new[]{"显示","隐藏"},time.ShowSeconds?0:1,index=>time.ShowSeconds=index==0);
        ClockChoice("日期与星期",new[]{"显示","隐藏"},time.ShowDate?0:1,index=>time.ShowDate=index==0);
        if(time.ShowSeconds && (time.Style==ClockStyle.Analog || s.Widgets.Contains(WidgetLayout.Analog)))
            ClockChoice("秒针运动",new[]{"平滑","跳秒"},time.SmoothSeconds?0:1,index=>time.SmoothSeconds=index==0);
        ClockChoice("配色",new[]{"跟随 VITRA","自定义"},time.FollowTheme?0:1,index=>time.FollowTheme=index==0);
        if(!time.FollowTheme) {
            ClockColor("主题色",time.Foreground,value=>time.Foreground=value);
            ClockColor("背景色",time.Background,value=>time.Background=value);
        }
        Range("背景不透明度",0,100,time.Opacity*100,value=>time.Opacity=value/100,"%",clockControls);
        if(time.Style==ClockStyle.Matrix && !legacyOnly) {
            ClockColor("点阵颜色",time.PixelColor,value=>time.PixelColor=value);
            Range("点阵亮度",10,100,time.PixelBrightness*100,value=>time.PixelBrightness=value/100,"%",clockControls);
        }
    }
    void ClockColor(string name,string hex,Action<string> apply) {
        var button=ActionButton("",()=>{
            using(var picker=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(hex)}) {
                if(picker.ShowDialog()!=Forms.DialogResult.OK) return;
                apply(String.Format("#{0:X2}{1:X2}{2:X2}",picker.Color.R,picker.Color.G,picker.Color.B));
                UpdateClockControls();
            }
        });
        var content=new StackPanel{Orientation=Orientation.Horizontal};
        content.Children.Add(new Border{Width=16,Height=16,Background=ClockFace.Paint(hex,Brushes.Gray),Margin=new Thickness(0,0,8,0)});
        content.Children.Add(Label(hex));
        button.Content=content;
        Line(name,clockControls).Children.Add(button);
    }
}
