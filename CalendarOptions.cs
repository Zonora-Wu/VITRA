using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class ControlCenter {
    Board datePreview;
    StackPanel dateControls;
    void OpenCalendarSettings() {
        var dialog=new Window{Owner=this,Title="日历设置",Width=680,Height=Math.Min(770,SystemParameters.WorkArea.Height-32),
            Background=Background,FontFamily=FontFamily,FontSize=14,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var body=new DockPanel{Margin=new Thickness(22,14,22,18)};
        dialog.Content=body;
        var heading=new DockPanel{Margin=new Thickness(2,0,0,12)};
        var done=ActionButton("完成",dialog.Close,true);
        DockPanel.SetDock(done,Dock.Right);
        heading.Children.Add(done);
        heading.Children.Add(Label("日历设置",22));
        DockPanel.SetDock(heading,Dock.Top);body.Children.Add(heading);
        datePreview=new Board{Sample=2,LiveDatePreview=true,OnlyWidgets=true,Height=172,Width=320};
        var box=new Border{Child=datePreview,Background=Paint("#24262A"),Padding=new Thickness(0,8,0,8),
            CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,0,10),Cursor=Cursors.Hand,ToolTip="滚轮切换月份，点击回到今天"};
        box.MouseWheel+=(o,e)=>{datePreview.BrowseDate(0,e.Delta);e.Handled=true;};
        box.MouseLeftButtonDown+=(o,e)=>datePreview.BrowseDate(0,0);
        DockPanel.SetDock(box,Dock.Top);body.Children.Add(box);
        dateControls=new StackPanel();
        body.Children.Add(new ScrollViewer{Content=dateControls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape) dialog.Close();};
        try {DateOptions();output.KeepMusicInteractive(dialog);PrepareDialog(dialog);dialog.ShowDialog();}
        finally {datePreview=null;dateControls=null;RefreshOptions();}
    }
    void DateChoice(string title,string[] names,int selected,Action<int> action,bool save=true) {
        var row=Line(title,dateControls);
        if(names.Length==4) ((FrameworkElement)row.Children[0]).Width=115;
        for(int i=0;i<names.Length;i++) {
            int index=i;
            row.Children.Add(ActionButton(names[i],()=>{
                if(index==selected) return;
                action(index);
                if(save) {
                    Changed();
                    foreach(var sample in widgetSamples) if(sample.Sample==2) sample.InvalidateVisual();
                }
                DateOptions();
            },index==selected));
        }
    }
    void DateFlag(string label,bool value,Action<bool> set) {
        DateChoice(label,new[]{"显示","隐藏"},value?0:1,i=>set(i==0));
    }
    void DateOptions() {
        var d=s.Dates;
        dateControls.Children.Clear();
        datePreview.InvalidateVisual();
        DateChoice("日历样式",new[]{"Mono","Orbit","Matrix","Linear"},(int)d.Style,i=>d.Style=(CalendarStyle)i);
        DateChoice("预览尺寸",new[]{"单格","双格"},datePreview.WideDate?1:0,i=>{
            datePreview.WideDate=i==1;datePreview.Width=i==1?516:320;
        },false);
        if(d.Style==CalendarStyle.Mono)
            DateChoice("双格周起始",new[]{"周一","周日"},d.Sunday?1:0,i=>d.Sunday=i==1);
        if(d.Style==CalendarStyle.Matrix)
            DateChoice("进度范围",new[]{"全年","当月"},d.Monthly?1:0,i=>d.Monthly=i==1);
        if(d.Style==CalendarStyle.Matrix || d.Style==CalendarStyle.Linear)
            DateChoice("动态效果",new[]{"开启","关闭"},d.Motion?0:1,i=>d.Motion=i==0);
        DateChoice("语言",new[]{"中文","English"},d.English?1:0,i=>d.English=i==1);
        DateFlag("年份",d.Year,v=>d.Year=v);
        DateFlag("月份",d.Month,v=>d.Month=v);
        DateFlag("星期",d.Weekday,v=>d.Weekday=v);
        DateFlag("农历",d.Lunar,v=>d.Lunar=v);
        DateFlag("节气",d.Terms,v=>d.Terms=v);
        DateFlag("常用节日",d.Festivals,v=>d.Festivals=v);
    }
}
