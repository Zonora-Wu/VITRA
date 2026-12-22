using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

partial class ControlCenter {
    void UpdateRatio() {
        var target=Output.Target();
        ratio=target==null?1.6:(double)target.Bounds.Width/target.Bounds.Height;
        Fit();
    }
    void RefreshOptions() {
        widgetSamples.Clear();
        options.Children.Clear();
        UpdateRatio();
        UpdateStatus();
        if(stage.Child!=null) StylePreview();
        switch(page) {
            case 0:
                var target=Output.Target();
                DisplayPicker();
                if(target!=null || s.Output) Toggle("副屏输出",s.Output,v=>{s.Output=v;s.HideContent=false;SyncOutput();RefreshOptions();});
                else Line("副屏输出").Children.Add(Label("选择副屏后可开启输出",14,muted));
                if(s.Output) Toggle("键盘和桌面组件",!s.HideContent,v=>{s.HideContent=!v;SyncOutput();});
                Toggle("下移副屏任务栏",s.HideBar,v=>{s.HideBar=v;SyncOutput();});
                Section("应用适配");
                Toggle("跟随前台应用",s.Adapt,v=>s.Adapt=v,null,"Photoshop CC 2019 快捷键提示");
                break;
            case 1:
                ThemePicker();
                break;
            case 2: LightingOptions();break;
            case 3:
                SmartLibrary();
                WidgetLibrary();
                SmartOptions();
                OriginalPetOptions();
                Choice("组件材质",new[]{"玻璃","哑光","透明"},s.WidgetFinish,i=>s.WidgetFinish=i);
                Range("组件区高度",10,45,s.Header*100,v=>{s.Header=v/100;Fit();output.SyncBar();},"%");
                break;
            case 4: Calibration();break;
            case 5:
                Choice("控制中心外观",new[]{"跟随系统","白天","黑夜"},s.Mode,i=>{s.Mode=i;DrawUI();});
                Section("启动与退出");
                Toggle("开机自启动",s.AutoStart,v=>{
                    try {
                        using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) {
                            if(v) key.SetValue("VITRA","\""+Forms.Application.ExecutablePath+"\" tray");
                            else key.DeleteValue("VITRA",false);
                        }
                        s.AutoStart=v;
                    } catch(Exception ex) {MessageBox.Show(ex.Message);}
                });
                Line("关闭窗口").Children.Add(Label("最小化到系统托盘"));
                Line("运行管理").Children.Add(ActionButton("退出 VITRA",()=>{Cleanup();Application.Current.Shutdown();}));
                break;
        }
    }

    void Calibration() {
        Choice("坐姿预设",new[]{"正常","后靠","平面预览"},s.PoseIndex,i=>s.PoseIndex=i);
        var pose=s.Current;
        var view=new Canvas{Height=154,Width=420,Background=Paint("#151B1D"),ClipToBounds=true};
        var eye=new System.Windows.Shapes.Ellipse{Width=15,Height=15,Fill=green};
        var ray=new System.Windows.Shapes.Line{Stroke=green,StrokeThickness=1.5,X2=358,Y2=140};
        var surface=new System.Windows.Shapes.Line{Stroke=Brushes.White,StrokeThickness=3,X1=305,Y1=140,X2=410,Y2=140};
        var cap=new System.Windows.Shapes.Line{Stroke=Brushes.LightGray,StrokeThickness=2,X1=339,X2=369};
        view.Children.Add(surface);view.Children.Add(cap);view.Children.Add(ray);view.Children.Add(eye);
        var info=Label("",12,Brushes.White);
        Canvas.SetLeft(info,10);Canvas.SetTop(info,128);view.Children.Add(info);
        Action draw=()=>{
            ray.X1=357-pose.Distance*.37;ray.Y1=140-pose.Height*.155;
            cap.Y1=cap.Y2=140-pose.Gap*.65;
            ray.X2=354+(354-ray.X1)*(140-cap.Y1)/(cap.Y1-ray.Y1);
            Canvas.SetLeft(eye,ray.X1-7);Canvas.SetTop(eye,ray.Y1-7);
            info.Text=String.Format("眼高 {0:0} mm     距离 {1:0} mm",pose.Height,pose.Distance);
        };
        draw();
        Line("拖动视点").Children.Add(view);
        var height=Range("眼高",220,820,pose.Height,v=>{pose.Height=v;draw();}," mm");
        var distance=Range("水平距离",80,920,pose.Distance,v=>{pose.Distance=v;draw();}," mm");
        view.MouseLeftButtonDown+=(o,e)=>view.CaptureMouse();
        view.MouseMove+=(o,e)=>{
            if(!view.IsMouseCaptured) return;
            var p=e.GetPosition(view);
            height.Value=(140-p.Y)/.155;
            distance.Value=(357-p.X)/.37;
        };
        view.MouseLeftButtonUp+=(o,e)=>view.ReleaseMouseCapture();
        Section("键盘与屏幕");
        Range("键帽距屏幕",0,35,pose.Gap,v=>{pose.Gap=v;draw();}," mm");
        Range("倾斜角",0,25,pose.Tilt,v=>pose.Tilt=v,"°");
        Range("屏幕实际宽度",200,800,s.PanelWidth,v=>s.PanelWidth=v," mm");
        Range("键盘缩放",55,120,s.Scale*100,v=>s.Scale=v/100,"%");
        Range("水平偏移",-25,25,s.X*100,v=>s.X=v/100,"%");
        Range("垂直偏移",-25,25,s.Y*100,v=>s.Y=v/100,"%");
        Section("单键校准");
        int k=Board.Selected;
        if(k>=0) {
            Range(Keycap.All[k].Label+" 横向微调",-1,1,s.Dx[k],v=>s.Dx[k]=v," u");
            Range(Keycap.All[k].Label+" 纵向微调",-1,1,s.Dy[k],v=>s.Dy[k]=v," u");
        } else Line("单键微调").Children.Add(Label("点选上方预览中的键名"));
        Line("恢复默认").Children.Add(ActionButton("重置位置与当前坐姿",()=>{
            s.X=s.Y=0;s.Scale=1;s.Dx=new double[84];s.Dy=new double[84];
            s.Poses[s.PoseIndex]=new Settings().Poses[s.PoseIndex];Changed();RefreshOptions();
        }));
    }
}
