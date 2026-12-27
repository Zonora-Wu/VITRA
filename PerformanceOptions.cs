using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

partial class ControlCenter {
    Board performancePreview;
    StackPanel performanceControls;
    TextBlock cpuStatus;
    Button cpuButton;
    bool serviceActive,serviceInstalled,managingService;
    double nextCpuStatus;
    void RefreshCpuStatus() {
        if(cpuStatus==null || Board.Now<nextCpuStatus) return;
        nextCpuStatus=Board.Now+500;
        var sample=HardwareMonitor.Shared.History.Latest;
        bool running=CpuAccess.Running;
        cpuStatus.Text=managingService?"正在更新服务…":sample.CpuSource!=null?
            sample.CpuSource+"  "+Metric.All["CPU °C"].Format(sample["CPU °C"]):
            serviceActive?"服务运行中 · 暂无读数":serviceInstalled?"服务已停用":
            running?"正在等待传感器读数…":CpuAccess.Elevated?"未读取到温度，请检查 PawnIO":"未安装温度服务";
        if(cpuButton!=null) cpuButton.Content=running?"停止授权":"仅本次授权";
    }
    async void ManageSensors(string operation) {
        if(managingService) return;
        var dialog=Window.GetWindow(performanceControls);
        if(operation=="Uninstall" && MessageBox.Show(dialog,"卸载 VITRA 温度服务？PawnIO 驱动将保留。","系统性能",
            MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return;
        managingService=true;
        try {
            await System.Threading.Tasks.Task.Run(()=>CpuAccess.Manage(operation));
            if(operation=="Install" || operation=="Enable") CpuAccess.Stop();
        } catch(System.ComponentModel.Win32Exception ex) {
            if(ex.NativeErrorCode!=1223) MessageBox.Show(this,ex.Message,"温度服务");
        } catch(Exception ex) {MessageBox.Show(this,ex.Message,"温度服务");}
        finally {
            managingService=false;
            if(performanceControls!=null) PerformanceOptions();
        }
    }
    int UpdatePerformance(bool show,Board live) {
        int interval=250;
        if(live!=null) interval=Math.Min(interval,live.RefreshPerformance());
        if(show) interval=Math.Min(interval,preview.RefreshPerformance());
        if(show && page==3)
            foreach(var sample in widgetSamples) if(sample.Sample==3) sample.RefreshPerformance();
        if(performancePreview!=null) {
            interval=Math.Min(interval,performancePreview.RefreshPerformance());
            RefreshCpuStatus();
        }
        return interval;
    }
    void OpenPerformanceSettings() {
        var dialog=new Window {
            Owner=this,Title="系统性能设置",WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=766,Height=Math.Min(820,SystemParameters.WorkArea.Height-32),
            ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Background=Background,
            FontFamily=FontFamily,FontSize=14
        };
        var body=new DockPanel{Margin=new Thickness(20,12,20,16)};
        dialog.Content=body;
        var heading=new DockPanel{Margin=new Thickness(0,0,0,8)};
        var done=ActionButton("完成",dialog.Close,true);
        DockPanel.SetDock(done,Dock.Right);
        heading.Children.Add(done);
        heading.Children.Add(Label("系统性能设置",22));
        DockPanel.SetDock(heading,Dock.Top);
        body.Children.Add(heading);
        performancePreview=new Board{OnlyWidgets=true,Sample=3,PerformancePreview=true,Height=176,Width=336};
        var box=new Border{Background=Paint("#24262A"),Child=performancePreview,CornerRadius=new CornerRadius(6),Padding=new Thickness(0,6,0,6)};
        DockPanel.SetDock(box,Dock.Top);
        body.Children.Add(box);
        performanceControls=new StackPanel();
        body.Children.Add(new ScrollViewer{Content=performanceControls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.PreviewKeyDown+=(sender,e)=>{
            if(e.Key==Key.Escape && !(e.OriginalSource is TextBox) && !(e.OriginalSource is ComboBox)) dialog.Close();
        };
        try {
            PerformanceOptions();
            output.KeepMusicInteractive(dialog);
            PrepareDialog(dialog);dialog.ShowDialog();
        } finally {
            performancePreview=null;
            performanceControls=null;
            cpuStatus=null;cpuButton=null;
            RefreshOptions();
        }
    }
    void RefreshPerformanceOptions() {
        Changed();
        PerformanceOptions();
    }
    void MonitorChoice(string title,string[] names,int selected,Action<int> set) {
        var row=Line(title,performanceControls);
        for(int i=0;i<names.Length;i++) {
            int index=i;
            row.Children.Add(ActionButton(names[i],()=>{
                if(index==selected) return;
                set(index);
                RefreshPerformanceOptions();
            },index==selected));
        }
    }
    void ChangeMetrics(string[] items) {
        var p=s.Performance;
        var primary=p.Items[p.Primary];
        p.Items=items;
        p.Primary=Math.Max(0,Array.IndexOf(items,primary));
        RefreshPerformanceOptions();
    }
    void MoveMetric(int index,int offset) {
        var items=(string[])s.Performance.Items.Clone();
        string key=items[index];
        items[index]=items[index+offset];
        items[index+offset]=key;
        ChangeMetrics(items);
    }
    void MetricOptions() {
        var p=s.Performance;
        for(int i=0;i<p.Items.Length;i++) {
            int index=i;
            var m=Metric.All[p.Items[i]];
            var row=Line("指标 "+(i+1),performanceControls);
            var name=Label(m.Name,15);
            name.Width=206;
            row.Children.Add(name);
            if(p.Style==PerformanceStyle.Orbit)
                row.Children.Add(ActionButton("中心",()=>{p.Primary=index;RefreshPerformanceOptions();},i==p.Primary));
            if(i>0) row.Children.Add(ActionButton("上移",()=>MoveMetric(index,-1)));
            if(i<p.Items.Length-1) row.Children.Add(ActionButton("下移",()=>MoveMetric(index,1)));
            if(p.Items.Length>1) row.Children.Add(ActionButton("移除",()=>ChangeMetrics(p.Items.Where(key=>key!=m.Key).ToArray())));
        }
        if(p.Items.Length==6) return;
        var add=Line("添加指标",performanceControls);
        var picker=new ComboBox{Width=306,Height=32,VerticalContentAlignment=VerticalAlignment.Center,
            MaxDropDownHeight=310,FontFamily=FontFamily,FontSize=15};
        foreach(var m in Metric.All.Values.Where(metric=>!p.Items.Contains(metric.Key))) {
            string value=m.Format(HardwareMonitor.Shared.History.Latest[m.Key]);
            picker.Items.Add(new ComboBoxItem{Content=m.Name+"   "+value,Tag=m.Key});
        }
        picker.SelectedIndex=0;
        add.Children.Add(picker);
        add.Children.Add(ActionButton("添加",()=>{
            var item=picker.SelectedItem as ComboBoxItem;
            if(item!=null) ChangeMetrics(p.Items.Concat(new[]{(string)item.Tag}).ToArray());
        }));
    }
    void PerformanceOptions() {
        performanceControls.Children.Clear();
        var p=s.Performance;
        var styles=new UniformGrid{Rows=1,Columns=8,Margin=new Thickness(0,8,-5,8)};
        foreach(PerformanceStyle style in Enum.GetValues(typeof(PerformanceStyle))) {
            var button=ActionButton(style.ToString(),()=>{p.Style=style;RefreshPerformanceOptions();},style==p.Style);
            button.FontSize=13;
            styles.Children.Add(button);
        }
        performanceControls.Children.Add(styles);
        if(p.Style==PerformanceStyle.Linear)
            MonitorChoice("进度条",new[]{"连续","分段"},p.Segments?1:0,i=>p.Segments=i==1);
        if(p.Style==PerformanceStyle.Graph) {
            var seconds=new[]{30,60,300};
            MonitorChoice("历史范围",new[]{"30 秒","60 秒","5 分钟"},Array.IndexOf(seconds,p.Seconds),i=>p.Seconds=seconds[i]);
        }
        if(p.Style==PerformanceStyle.Matrix)
            MonitorChoice("点阵形状",new[]{"圆形","方形"},p.RoundDots?0:1,i=>p.RoundDots=i==0);
        if(p.Style==PerformanceStyle.Terminal)
            MonitorChoice("字符进度条",new[]{"显示","隐藏"},p.Bars?0:1,i=>p.Bars=i==0);
        bool palette=p.Style==PerformanceStyle.Matrix || p.Style==PerformanceStyle.Terminal;
        if(palette) MonitorChoice("显示颜色",new[]{"单色","复古绿","自定义"},p.Palette,i=>p.Palette=i);
        cpuStatus=null;cpuButton=null;
        serviceInstalled=CpuAccess.Installed;
        serviceActive=CpuAccess.ServiceActive;
        var sensors=Line("CPU 温度",performanceControls);
        cpuStatus=Label("",13,muted);
        cpuStatus.Width=238;
        sensors.Children.Add(cpuStatus);
        if(serviceInstalled) {
            sensors.Children.Add(ActionButton(serviceActive?"停用服务":"启用服务",()=>ManageSensors(serviceActive?"Disable":"Enable")));
            sensors.Children.Add(ActionButton("卸载服务",()=>ManageSensors("Uninstall")));
        } else {
            sensors.Children.Add(ActionButton("安装温度服务",()=>ManageSensors("Install")));
            if(!CpuAccess.Elevated) {
                cpuButton=ActionButton("仅本次授权",()=>{
                    try {
                        if(CpuAccess.Running) CpuAccess.Stop();
                        else CpuAccess.Start();
                    } catch(Exception ex) {MessageBox.Show(this,ex.Message,"CPU 温度");}
                    nextCpuStatus=0;
                    RefreshCpuStatus();
                });
                sensors.Children.Add(cpuButton);
            }
        }
        nextCpuStatus=0;
        RefreshCpuStatus();
        MetricOptions();
        MonitorChoice("辅助信息",new[]{"显示","隐藏"},p.Details?0:1,i=>p.Details=i==0);
        var intervals=new[]{500,1000,2000};
        MonitorChoice("刷新间隔",new[]{"500 ms","1000 ms","2000 ms"},Array.IndexOf(intervals,p.Interval),i=>p.Interval=intervals[i]);
        MonitorChoice("外观",new[]{"跟随 VITRA","自定义"},p.FollowTheme?0:1,i=>p.FollowTheme=i==0);
        if(palette?p.Palette==2:!p.FollowTheme) {
            var row=Line("主题色",performanceControls);
            var swatch=new Border{Width=24,Height=24,Margin=new Thickness(0,0,12,0),Background=ClockFace.Paint(p.Color,Brushes.White)};
            row.Children.Add(swatch);
            row.Children.Add(ActionButton(p.Color,()=>{
                using(var picker=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(p.Color)}) {
                    if(picker.ShowDialog()!=Forms.DialogResult.OK) return;
                    p.Color=String.Format("#{0:X2}{1:X2}{2:X2}",picker.Color.R,picker.Color.G,picker.Color.B);
                    RefreshPerformanceOptions();
                }
            }));
        }
        Range("背景不透明度",0,100,p.Opacity*100,v=>p.Opacity=v/100,"%",performanceControls);
        MonitorChoice("超限红点提醒",new[]{"开启","关闭"},p.Alerts?0:1,i=>p.Alerts=i==0);
        if(p.Alerts) {
            Range("负载阈值",1,100,p.LoadLimit,v=>p.LoadLimit=v,"%",performanceControls);
            Range("温度阈值",1,120,p.TempLimit,v=>p.TempLimit=v,"°C",performanceControls);
        }
    }
}
