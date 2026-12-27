using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Globalization;
using System.Diagnostics;

public enum BarModule { Launcher,Shortcuts,System,Devices,Music,Performance,Empty }
public class BarSlot {
    public BarModule[] Modules;
    public bool Rotate;
    public double Seconds=10;
    public bool HasMediaFallback {
        get {return Modules.Any(m=>m!=BarModule.Music && m!=BarModule.Empty);}
    }
    public BarModule DisplayModule(int index,bool switchIdle,bool hasSession) {
        var selected=Modules[index];
        if(selected==BarModule.Music && switchIdle && !hasSession) {
            foreach(var module in Modules)
                if(module!=BarModule.Music && module!=BarModule.Empty) return module;
        }
        return selected;
    }
    public BarSlot() {}
    public BarSlot(BarModule module) {Modules=new[]{module};}
}
public class SmartSettings {
    public bool Enabled=true,Agent=true,Privacy,Glass,Motion=true,HideMedia=true;
    public double Height=.05,Left=.25,Right=.25,Linger=5;
    public BarSlot[] Slots={new BarSlot(BarModule.Launcher),new BarSlot(BarModule.Shortcuts),new BarSlot(BarModule.System)};
    public string[] OtherAgents=new string[0];
    public string[] Apps={"explorer.exe","notepad.exe","calc.exe"};
    public string[] Controls={"音量","麦克风","亮度","截图","快捷设置"};
    public bool ShowSystemTime=true;
    public string[] Metrics={"CPU","GPU","RAM"};
    public int MetricStyle;
    public string[] CustomActions=new string[0];
    public void Normalize() {
        if(Controls==null) Controls=new string[0];
        if(Array.IndexOf(Controls,"静音")>=0) Controls=Controls.Where(c=>c!="静音").ToArray();
        if(OtherAgents==null) OtherAgents=new string[0];
        if(Slots==null || Slots.Length!=3) Slots=new SmartSettings().Slots;
        for(int i=0;i<3;i++) {
            if(Slots[i]==null || Slots[i].Modules==null || Slots[i].Modules.Length==0) Slots[i]=new BarSlot(BarModule.Empty);
            Slots[i].Seconds=Math.Max(3,Slots[i].Seconds);
        }
        Left=Math.Max(.15,Math.Min(.4,Left));Right=Math.Max(.15,Math.Min(.4,Right));
        Height=Math.Max(.03,Math.Min(.1,Height));
    }
    // Resolve against the displayed side modules, including idle fallbacks and rotation.
    public BarModule CenterModule(int left,int center,int right,bool switchIdle,bool hasSession,bool playing,bool editor=false) {
        var slot=Slots[1];
        var module=slot.DisplayModule(center,switchIdle,hasSession);
        if(module==BarModule.Music && !editor && (!hasSession || !playing)) return BarModule.Empty;
        if(module!=BarModule.Music ||
            (Slots[0].DisplayModule(left,switchIdle,hasSession)!=BarModule.Music &&
             Slots[2].DisplayModule(right,switchIdle,hasSession)!=BarModule.Music)) return module;
        for(int offset=1;offset<slot.Modules.Length;offset++) {
            var next=slot.Modules[(center+offset)%slot.Modules.Length];
            if(next!=BarModule.Music && next!=BarModule.Empty) return next;
        }
        return BarModule.Empty;
    }
    public double Fraction(double header) {return Enabled?Math.Min(Height,header*.65):0;}
    public bool Has(BarModule module) {
        if(Enabled) foreach(var slot in Slots) if(Array.IndexOf(slot.Modules,module)>=0) return true;
        return false;
    }
}

sealed partial class SmartBar : FrameworkElement {
    public static readonly string[] Names={"快捷启动","应用操作","系统控制","设备状态","媒体控制","性能摘要","留空"};
    public static readonly string[] Icons={"folder-open","layers","sliders-horizontal","wifi","music","activity","x"};
    public static readonly IAgentSource Agent=new AgentHub();
    public static Action<int> Edit;
    public static Action WidthChanged;
    public static Action ToggleOutput;
    bool ShowAgent=true;
    static string pinned;
    static readonly int[] indices=new int[3];
    static readonly double[] rotateAt=new double[3];
    public static void Tick(double now) {
        var settings=Board.Config.Bar;
        if(pinned!=null && !Agent.Active.Any(t=>t.Id==pinned)) pinned=null;

        for(int i=0;i<3;i++) {
            var slot=settings.Slots[i];
            if(slot.Rotate && slot.Modules.Length>1 && now>=rotateAt[i]) {
                if(rotateAt[i]>0) indices[i]++;
                rotateAt[i]=now+slot.Seconds*1000;
            }
        }
    }
    public static void Select(int slot,int index) {
        indices[slot]=index;
        rotateAt[slot]=Board.Now+Board.Config.Bar.Slots[slot].Seconds*1000;
    }
    static SmartSettings Config {get {return Board.Config.Bar;}}
    BarModule VisibleModule(int i) {
        if(i==1 && choseMedia && CenterMusic) return BarModule.Music;
        bool switchIdle=!editor && Config.HideMedia;
        bool session=Board.Music.HasSession;
        return i==1?Config.CenterModule(Index(0),Index(1),Index(2),switchIdle,session,Board.Music.Playing,editor)
                   :Config.Slots[i].DisplayModule(Index(i),switchIdle,session);
    }
    public static int Index(int i) {return indices[i]%Config.Slots[i].Modules.Length;}
    readonly bool editor;
    readonly Grid grid=new Grid();
    readonly Border[] cells=new Border[3];
    readonly StackPanel[] rows=new StackPanel[3];
    // Compare values directly. The polling path should not format layout dimensions
    // or allocate a new key just to find that the row is unchanged.
    struct RowState {
        public double Width,Height;
        public bool Slide,Playing,Muted,MicMuted;
        public string State,Notice,Content;
        public object Cover;
        public long Revision;
        public bool Same(RowState other) {
            return Width==other.Width && Height==other.Height && Slide==other.Slide &&
                Playing==other.Playing && Muted==other.Muted && MicMuted==other.MicMuted &&
                State==other.State && Notice==other.Notice && Content==other.Content &&
                Cover==other.Cover && Revision==other.Revision;
        }
    }
    static readonly string[] moduleStates=Enum.GetNames(typeof(BarModule));
    readonly RowState[] signatures=new RowState[3];
    readonly WeakReference<AgentTurn[]> lastTurns=new WeakReference<AgentTurn[]>(null);
    long signatureSecond;
    string agentSignature,lastPin;
    bool privateSignature;
    string AgentSignature(bool force) {
        // The hub publishes snapshots. Quota reset times can also change once per second.
        long second=DateTime.UtcNow.Ticks/TimeSpan.TicksPerSecond;
        var turns=Agent.Active;
        AgentTurn[] snapshot;
        if(force || !lastTurns.TryGetTarget(out snapshot) || snapshot!=turns || signatureSecond!=second || lastPin!=pinned || privateSignature!=Config.Privacy) {
            lastTurns.SetTarget(turns);signatureSecond=second;lastPin=pinned;privateSignature=Config.Privacy;
            agentSignature=pinned+"|"+Config.Privacy+String.Join("|",turns.Select(t=>t.Id+t.IconPath+t.State+t.Brief(Config.Privacy)));
        }
        return agentSignature;
    }
    readonly string[] visualStates=new string[3];
    readonly Border[] progress=new Border[3];
    readonly Popup detail=new Popup{StaysOpen=false,AllowsTransparency=true,Placement=PlacementMode.Bottom};
    int launcherOffset;
    string notice;
    double until;
    public SmartBar(bool preview) {
        editor=preview;
        Unloaded+=(o,e)=>{StopCenterWheel();CloseDetails();};
        if(!editor) InitializeInput();
        AddVisualChild(grid);AddLogicalChild(grid);
        grid.Background=new SolidColorBrush(Color.FromArgb(1,0,0,0));
        for(int i=0;i<3;i++) {
            int index=i;
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var row=rows[i]=new StackPanel{Orientation=Orientation.Horizontal,
                HorizontalAlignment=i==0?HorizontalAlignment.Left:i==2?HorizontalAlignment.Right:HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center};
            var host=new Grid();
            host.Children.Add(row);
            progress[i]=new Border{Height=1.4,Width=0,Background=Brushes.White,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom};
            host.Children.Add(progress[i]);
            var cell=cells[i]=new Border{Background=Brushes.Transparent,Child=host,ClipToBounds=true,CornerRadius=new CornerRadius(4)};
            Grid.SetColumn(cell,i);grid.Children.Add(cell);
            cell.MouseWheel+=(o,e)=>Wheel(index,e);
            cell.MouseRightButtonUp+=(o,e)=>RequestEdit(index);
            cell.TouchDown+=(o,e)=>{touch=e.GetTouchPoint(this).Position;touchTime=Board.Now;};
            cell.PreviewTouchUp+=(o,e)=>{
                double dx=e.GetTouchPoint(this).Position.X-touch.X;
                if(Math.Abs(dx)>30) {Cycle(index,dx<0?1:-1);e.Handled=true;}
                else if(Board.Now-touchTime>550) {RequestEdit(index);e.Handled=true;}
            };
            if(editor) {
                BindDrop(cell,index);
                if(index!=1) {
                    var handle=new Thumb{Width=8,Background=Brushes.White,Opacity=.01,Cursor=Cursors.SizeWE,
                        HorizontalAlignment=index==0?HorizontalAlignment.Right:HorizontalAlignment.Left};
                    handle.MouseEnter+=(o,e)=>handle.Opacity=.35;
                    handle.MouseLeave+=(o,e)=>handle.Opacity=.01;
                    handle.DragDelta+=(o,e)=>{
                        double x=Mouse.GetPosition(this).X/Math.Max(1,ActualWidth);
                        if(index==0) Config.Left=Math.Round(x*100)/100;else Config.Right=Math.Round((1-x)*100)/100;
                        Config.Normalize();Resize();
                    };
                    handle.DragCompleted+=(o,e)=>WidthChanged();
                    host.Children.Add(handle);
                }
            }
        }
        Unloaded+=(o,e)=>{detail.IsOpen=false;};
        Resize();
    }
    Point touch;
    double touchTime;
    public static Action<int,BarModule> DropModule;
    public static Action<int,int> SwapSlots;
    void BindDrop(Border cell,int index) {
        cell.AllowDrop=true;
        cell.DragOver+=(o,e)=>{
            e.Effects=e.Data.GetDataPresent("VitraModule") || e.Data.GetDataPresent("VitraSlot")?DragDropEffects.Move:DragDropEffects.None;
            e.Handled=true;
        };
        cell.Drop+=(o,e)=>{
            if(e.Data.GetDataPresent("VitraModule")) DropModule(index,(BarModule)(int)e.Data.GetData("VitraModule"));
            if(e.Data.GetDataPresent("VitraSlot")) SwapSlots((int)e.Data.GetData("VitraSlot"),index);
            e.Handled=true;
        };
        Point start=new Point();
        bool pressed=false;
        cell.PreviewMouseLeftButtonDown+=(o,e)=>{
            pressed=!cell.IsMouseCaptureWithin && !(e.OriginalSource is FrameworkElement && ((FrameworkElement)e.OriginalSource).TemplatedParent is Thumb);
            start=e.GetPosition(cell);
        };
        cell.PreviewMouseLeftButtonUp+=(o,e)=>pressed=false;
        cell.PreviewMouseMove+=(o,e)=>{
            if(pressed && !cell.IsMouseCaptureWithin && e.LeftButton==MouseButtonState.Pressed && (e.GetPosition(cell)-start).Length>7) {
                pressed=false;
                DragDrop.DoDragDrop(cell,new DataObject("VitraSlot",index),DragDropEffects.Move);
            }
        };
    }
    void Wheel(int index,MouseWheelEventArgs e) {
        var slot=Config.Slots[index];
        if(index==1 && CanCycleCenter()) StepCenter(e.Delta<0?1:-1);
        else if(VisibleModule(index)==BarModule.Music && !(index==1 && Takeover) &&
            (slot.Modules.Length==1 || Keyboard.Modifiers==ModifierKeys.Control)) {
            var audio=AudioAnalyzer.Shared;
            audio.SetVolume(audio.Volume+Math.Sign(e.Delta)*.03,false);
        } else Cycle(index,e.Delta<0?1:-1);
        e.Handled=true;
    }
    void RequestEdit(int i) {if(Edit!=null) Edit(i);}
    void Cycle(int i,int delta) {
        var slot=Config.Slots[i];
        if(i==1 && CanCycleCenter()) {StepCenter(delta);return;}

        if(slot.Modules.Length==1 && slot.Modules[0]==BarModule.Launcher && Config.Apps.Length>0)
            launcherOffset=(launcherOffset+Config.Apps.Length+delta)%Config.Apps.Length;
        else Select(i,(Index(i)+slot.Modules.Length+delta)%slot.Modules.Length);
        slider=null;Refresh(true);
    }
    bool HasAgent {get {return Config.Agent && Agent.Active.Length>0;}}
    bool Takeover {get {return HasAgent && ShowAgent;}}
    protected override int VisualChildrenCount {get {return 1;}}
    protected override Visual GetVisualChild(int index) {return grid;}
    protected override Size MeasureOverride(Size size) {grid.Measure(size);return grid.DesiredSize;}
    protected override Size ArrangeOverride(Size size) {grid.Arrange(new Rect(size));return size;}
    public void Resize() {
        var s=Config;
        double[] widths={s.Left,1-s.Left-s.Right,s.Right};
        for(int i=0;i<3;i++) grid.ColumnDefinitions[i].Width=new GridLength(widths[i],GridUnitType.Star);
        grid.Background=new SolidColorBrush(Color.FromArgb((byte)(s.Glass?162:1),12,14,17));
    }
    public void CloseDetails() {detail.IsOpen=false;audioMenu.IsOpen=false;levelPopup.IsOpen=false;}
    double SizeUnit {get {return Math.Max(12,Math.Min(28,ActualHeight*.43));}}
    double EdgeInset {get {return Math.Round(Math.Max(10,Math.Min(24,ActualHeight*.36)));}}
    TextBlock Text(string value,double width,bool digits=false) {
        return new TextBlock{Text=value,FontFamily=digits?new FontFamily("Consolas"):Board.DefaultFont,Foreground=Brushes.White,
            FontSize=SizeUnit*.79,MaxWidth=Math.Max(1,width),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,
            Margin=new Thickness(5,0,5,0)};
    }
    Border Hit(FrameworkElement content,string hint,Action click) {
        var hit=new Border{Background=Brushes.Transparent,Child=content,ToolTip=hint,Tag=click,Cursor=Cursors.Hand,Padding=new Thickness(SizeUnit*.36,2,SizeUnit*.36,2)};
        hit.MouseLeftButtonUp+=(o,e)=>{if(hit.IsMouseOver) click();e.Handled=true;};
        hit.MouseEnter+=(o,e)=>Hover(content,true);
        hit.MouseLeave+=(o,e)=>Hover(content,false);
        return hit;
    }
    void Hover(FrameworkElement content,bool active) {
            if(active && Config.Motion) {
                var zoom=new ScaleTransform(1,1);
                content.RenderTransformOrigin=new Point(.5,.5);content.RenderTransform=zoom;
                var animation=new DoubleAnimation(1,1.12,TimeSpan.FromMilliseconds(125));
                zoom.BeginAnimation(ScaleTransform.ScaleXProperty,animation);zoom.BeginAnimation(ScaleTransform.ScaleYProperty,animation);
            } else content.RenderTransform=Transform.Identity;
    }
    void Icon(StackPanel row,string icon,string label,Action click) {
        row.Children.Add(Hit(MorphIcons.View(icon,Brushes.White,SizeUnit),label,click));
    }
    void Say(string text) {notice=text;until=Board.Now+2000;Refresh(true);}
    Slider slider;
    int sliderCell;
    double sliderUntil;
    void AdjustBrightness(int index) {
        double value=SmartActions.Brightness;
        if(value<0) {Say("设备不可用");return;}
        sliderCell=index;
        sliderUntil=Board.Now+4000;
        slider=new Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,SmallChange=1,Value=Math.Round((double)value),Width=Math.Max(45,cells[index].ActualWidth-70),VerticalAlignment=VerticalAlignment.Center};
        slider.ValueChanged+=(o,e)=>{
            sliderUntil=Board.Now+3000;
            SmartActions.SetBrightness((int)e.NewValue);
        };
        Refresh(true);
    }
    public void Refresh(bool force=false) {
        if(levelPopup.IsOpen && Board.Now>=levelUntil) levelPopup.IsOpen=false;
        if(!IsVisible || !Config.Enabled || ActualWidth<=0) return;
        UpdateCenterWheel();
        if(slider!=null && Board.Now>sliderUntil && !slider.IsMouseCaptureWithin) slider=null;
        for(int i=0;i<3;i++) {
            var module=VisibleModule(i);
            bool agent=i==1 && Takeover;
            string state=agent?Agent.Active[0].State:moduleStates[(int)module];
            double inset=i==1?0:EdgeInset;
            double width=cells[i].ActualWidth-inset;
            if(width<1) continue;
            bool slide=slider!=null && sliderCell==i && !agent;
            var key=new RowState{State=state,Width=width,Height=ActualHeight,Slide=slide,Notice=i==2 && Board.Now<until?notice:null};
            bool periodic=agent?!Agent.Active[0].Idle:(module==BarModule.Devices || module==BarModule.Performance);
            if(agent) key.Content=AgentSignature(force);
            else if(i==1 && agentSignature!=null) {lastTurns.SetTarget(null);agentSignature=null;}
            if(periodic) key.Revision=(long)(Board.Now/1000);
            if(module==BarModule.Music && !agent) {
                double length=width*Board.Music.Progress;
                if(progress[i].Width!=length) progress[i].Width=length;
                key.Content=Board.Music.Title;key.Playing=Board.Music.Playing;key.Cover=Board.Music.Art;
            } else if(!agent && progress[i].Width!=0) progress[i].Width=0;
            if(!agent && module==BarModule.Shortcuts) key.Content=SmartActions.Current;
            if(module==BarModule.System && !slide && !agent) {
                key.Muted=AudioAnalyzer.Shared.Muted;key.MicMuted=SmartActions.MicMuted;
                if(Config.ShowSystemTime) key.Revision=DateTime.Now.Ticks/TimeSpan.TicksPerMinute;
            }
            if(!agent && module==BarModule.Launcher) key.Revision=SmartActions.AppRevision;
            if(!force && signatures[i].Same(key)) continue;
            signatures[i]=key;
            if(!editor && (force || visualStates[i]!=state || agent || !periodic)) QueueInput();
            var row=rows[i];
            row.Margin=new Thickness(i==0?inset:0,0,i==2?inset:0,0);
            row.Cursor=null;
            row.Children.Clear();
            if(agent || visualStates[i]!=state) {
                progress[i].RenderTransform=Transform.Identity;
                if(agent) progress[i].Width=0;
            }
            if(i==2 && Board.Now<until) row.Children.Add(Text(notice,width-16));
            else if(agent) AgentRow(row,width);
            else if(slide) {
                Icon(row,"x","收起",()=>{slider=null;Refresh(true);});
                row.Children.Add(slider);
            } else DrawModule(i,module,row,width);
            if(i!=1 && row.Children.Count>0) {
                var outer=row.Children[i==0?0:row.Children.Count-1] as Border;
                if(outer!=null) {
                    double gap=SizeUnit*.36;
                    outer.Padding=new Thickness(i==0?2:gap,2,i==2?2:gap,2);
                }
            }
            if(Config.Motion && visualStates[i]!=state) {
                var shift=new TranslateTransform();
                row.RenderTransform=shift;
                shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(5,0,TimeSpan.FromMilliseconds(210)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
                row.BeginAnimation(OpacityProperty,new DoubleAnimation(.15,1,TimeSpan.FromMilliseconds(180)));
            }
            visualStates[i]=state;
        }
        if(detail.IsOpen) RefreshDetails();
    }
    void SystemControls(int index,StackPanel row,double width) {
        double unit=SizeUnit;
        bool left=index==0;
        double gap=Config.Controls.Length==0?0:unit*.42;
        double clockWidth=Config.ShowSystemTime?Math.Min(unit*3.05,width):0;
        double available=width-clockWidth-(Config.ShowSystemTime?gap:0);
        double pitch=Math.Max(unit*1.38,Math.Min(unit*1.72,available/Math.Max(1,Config.Controls.Length)));
        int count=Math.Max(0,Math.Min(Config.Controls.Length,(int)Math.Floor(available/pitch+.001)));
        for(int i=0;i<count;i++) {
            string label=Config.Controls[i];
            var icon=MorphIcons.View(SmartActions.ControlIcon(label),Brushes.White,unit);
            if(label=="音量" && AudioAnalyzer.Shared.Muted) icon.Opacity=.55;
            bool audioControl=label=="音量" || label=="麦克风";
            bool mic=label=="麦克风";
            string hint=audioControl?label+" · 滚轮调节，点击切换"+(mic?"输入":"输出")+"设备":label;
            if(label=="副屏显示") {
                bool hidden=Board.Config.HideContent || !Board.Config.Output;
                hint=hidden?"显示键盘和桌面组件":"隐藏键盘和桌面组件";
                if(hidden) icon.Opacity=.6;
            }
            var button=Hit(icon,hint,()=>{
                if(audioControl) ShowDevices(icon,mic);
                else if(label=="亮度") AdjustBrightness(index);
                else if(label=="副屏显示") ToggleOutput();
                else if(!SmartActions.Control(label)) Say("设备或操作不可用");
            });
            if(audioControl) {
                icon.Tag=(Action<MouseWheelEventArgs>)(e=>AudioWheel(icon,mic,e));
                button.PreviewMouseWheel+=(o,e)=>AudioWheel(icon,mic,e);
            }
            button.Padding=new Thickness((pitch-unit)/2,2,(pitch-unit)/2,2);
            row.Children.Add(button);
        }
        if(!Config.ShowSystemTime) return;
        var clock=new BarClock(DateTime.Now) {
            Width=clockWidth,Height=unit,VerticalAlignment=VerticalAlignment.Center,
            Margin=left?new Thickness(0,0,gap,0):new Thickness(gap,0,0,0),
            IsHitTestVisible=false
        };
        row.Children.Insert(left?0:count,clock);
    }
    void DrawModule(int index,BarModule module,StackPanel row,double width) {
        double u=SizeUnit;
        int limit=Math.Max(1,(int)(width/(u*1.72)));
        switch(module) {
            case BarModule.Launcher:
                for(int j=0;j<Math.Min(limit,Config.Apps.Length);j++) {
                    string path=Config.Apps[(j+launcherOffset)%Config.Apps.Length];
                    var icon=SmartActions.AppIcon(path,u);
                    var app=Hit(icon,System.IO.Path.GetFileName(path),()=>{if(!SmartActions.Open(path)) Say("无法打开应用");});
                    if(SmartActions.Running(path)) app.BorderBrush=Brushes.White;
                    app.BorderThickness=new Thickness(0,0,0,1);
                    row.Children.Add(app);
                }
                break;
            case BarModule.Shortcuts:
                foreach(var command in SmartActions.Commands().Take(limit)) {
                    var action=command;
                    Icon(row,action.Icon,action.Title,()=>{if(!SmartActions.Invoke(action)) Say("请先激活目标应用");});
                }
                break;
            case BarModule.System:
                SystemControls(index,row,width);
                break;
            case BarModule.Devices:
                Icon(row,"wifi","网络设置",()=>SmartActions.Open("ms-settings:network-status"));
                string status=SmartActions.DeviceText();
                var devices=Text(status,width-u*2-14);
                devices.ToolTip=status;
                row.Children.Add(devices);
                break;
            case BarModule.Music:
                if(width>u*9) {
                    FrameworkElement cover=Board.Music.Art==null?MorphIcons.View("music",Brushes.White,u):
                        (FrameworkElement)new Image{Source=Board.Music.Art,Width=u*1.3,Height=u*1.3};
                    row.Children.Add(Hit(cover,"打开播放器",()=>SmartActions.OpenPlayer()));
                    double available=Math.Max(1,width-u*7.4-16);
                    var song=Text(Board.Music.Title,Config.Motion?4000:available);
                    song.Measure(new Size(4000,ActualHeight));
                    double overflow=song.DesiredSize.Width-available;
                    var viewport=new Canvas{Width=available,Height=song.DesiredSize.Height,ClipToBounds=true};
                    viewport.Children.Add(song);
                    if(Config.Motion && overflow>1) {
                        var pan=new TranslateTransform();
                        song.RenderTransform=pan;
                        pan.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(0,-overflow,TimeSpan.FromSeconds(Math.Max(2,overflow/28))) {
                            AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,BeginTime=TimeSpan.FromSeconds(1)});
                    }
                    row.Children.Add(viewport);
                }
                Icon(row,"skip-back","上一曲",()=>Board.Music.Control(-1));
                Icon(row,Board.Music.Playing?"pause":"play","播放或暂停",()=>Board.Music.Control(0));
                Icon(row,"skip-forward","下一曲",()=>Board.Music.Control(1));
                break;
            case BarModule.Performance:
                var history=HardwareMonitor.Shared.History;
                foreach(string key in Config.Metrics.Where(Metric.All.ContainsKey)) {
                    var metric=Metric.All[key];
                    double cell=Math.Max(1,(width-6)/Math.Max(1,Config.Metrics.Length));
                    row.Children.Add(SummaryCell(metric,history,cell));
                }
                break;
            case BarModule.Empty:
                if(editor) Icon(row,"plus","选择模块",()=>RequestEdit(index));
                break;
        }
    }
    internal FrameworkElement SummaryCell(Metric metric,MonitorHistory history,double width) {
        var group=new StackPanel{Width=width,VerticalAlignment=VerticalAlignment.Center};
        var data=history.Latest;
        bool paired=metric.HasThermalReading && !Config.Metrics.Contains(metric.Extra);
        bool anyPair=(Config.Metrics.Contains("CPU") && !Config.Metrics.Contains("CPU °C")) ||
                     (Config.Metrics.Contains("GPU") && !Config.Metrics.Contains("GPU °C"));
        string title=metric.Temperature?metric.Key.Split(' ')[0]:metric.Key;
        string value=metric.Format(data[metric.Key]);
        if(metric.Temperature && double.IsNaN(data[metric.Key])) title=metric.Key;
        string heat=paired?Metric.All[metric.Extra].Format(data[metric.Extra]):"";
        double trend=Config.MetricStyle==0?0:Config.MetricStyle==2?2:SizeUnit*.39;
        double room=Math.Max(1,width-Math.Min(width*.16,21));
        double line=Math.Max(1,ActualHeight-trend-3);
        // Decide line breaks once by available space, never by the sampled value.
        bool stack=anyPair && room<SizeUnit*4.5 && line>=20;
        double size=Math.Min(SizeUnit*.79,Math.Min(room/(stack?5.4:anyPair?7.7:5.2),line/(stack?2.5:1.3)));
        var labels=new Canvas{Width=room,Height=size*(stack?2.45:1.28),HorizontalAlignment=HorizontalAlignment.Center};
        if(stack) {
            SummaryLabel(labels,title,0,0,room,size*.81,TextAlignment.Center,.8);
            double split=paired?room*.45:room;
            SummaryLabel(labels,value,0,size*1.07,split,size,paired?TextAlignment.Right:TextAlignment.Center,1);
            if(paired) SummaryLabel(labels,heat,room*.55,size*1.15,room*.45,size*.86,TextAlignment.Left,.84);
        } else {
            double block=Math.Min(room,size*(paired?7.7:5.2));
            double start=(room-block)*.5;
            double end=block*(paired?.575:1);
            double titleWidth=block*(paired?.25:.4);
            SummaryLabel(labels,title,start,size*.09,titleWidth,size*.86,TextAlignment.Left,.82);
            SummaryLabel(labels,value,start+titleWidth,0,end-titleWidth,size,TextAlignment.Right,1);
            if(paired) SummaryLabel(labels,heat,start+end,size*.09,block-end,size*.86,TextAlignment.Right,.82);
        }
        group.Children.Add(labels);
        if(trend>0) group.Children.Add(Trend(metric,history,room,trend));
        return group;
    }
    void SummaryLabel(Canvas row,string text,double x,double y,double width,double size,TextAlignment align,double opacity) {
        var label=Text(text,width,true);
        label.Width=width;
        label.FontSize=Math.Min(size,width/(.56*Math.Max(1,text.Length)));
        label.TextTrimming=TextTrimming.None;
        label.TextAlignment=align;
        label.Margin=new Thickness(0);
        label.Opacity=opacity;
        Canvas.SetLeft(label,x);
        Canvas.SetTop(label,y+(size-label.FontSize)*.6);
        row.Children.Add(label);
    }
    static FrameworkElement Trend(Metric metric,MonitorHistory history,double width,double height) {
        width=Math.Max(1,width);
        if(Config.MetricStyle==2) return new Border{Width=width,Height=2,Background=ClockFace.Alpha(Brushes.White,.2),
            Child=new Border{Background=Brushes.White,HorizontalAlignment=HorizontalAlignment.Left,Width=width*metric.Fraction(history.Latest[metric.Key],history.Latest)}};
        var line=new System.Windows.Shapes.Polyline{Stroke=Brushes.White,StrokeThickness=1,Width=width,Height=height};
        int start=Math.Max(0,history.Samples.Length-30);
        for(int i=start;i<history.Samples.Length;i++) {
            var sample=history.Samples[i];
            if(!double.IsNaN(sample[metric.Key])) line.Points.Add(new Point(width*(i-start)/29,height*(1-metric.Fraction(sample[metric.Key],sample))));
        }
        return line;
    }
    AgentTurn MainTurn() {
        var list=Agent.Active;
        return list.FirstOrDefault(t=>t.Id==pinned && t.Priority>=list[0].Priority)??list[0];
    }
    void AgentRow(StackPanel row,double width) {
        var turn=MainTurn();
        string symbol=turn.Idle?"terminal":turn.Done?(turn.State=="已完成"?"check":"x"):turn.Waiting?"circle-alert":
            turn.State=="编辑文件"?"pen-tool":turn.State=="执行命令"?"terminal":turn.State=="思考中"?"ellipsis":"activity";
        if(turn.Idle) {IdleRow(row,width,turn);return;}
        var others=Agent.Active.Where(t=>t.Name!=turn.Name).GroupBy(t=>t.Name).Select(g=>g.First())
            .Take(Math.Max(0,Math.Min(4,(int)((width/SizeUnit-13)/1.6)))).ToArray();
        width-=others.Length*(SizeUnit+8);
        if(Config.Motion && turn.State=="思考中") {
            var dots=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            for(int i=0;i<3;i++) {
                var dot=new System.Windows.Shapes.Ellipse{Width=SizeUnit*.18,Height=SizeUnit*.18,
                    Margin=new Thickness(SizeUnit*.06,0,SizeUnit*.06,0),Fill=Brushes.White};
                var rise=new TranslateTransform();
                dot.RenderTransform=rise;
                rise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,-SizeUnit*.23,TimeSpan.FromMilliseconds(230)){
                    AutoReverse=true,BeginTime=TimeSpan.FromMilliseconds(i*125),EasingFunction=new SineEase()});
                dots.Children.Add(dot);
            }
            row.Children.Add(dots);
        } else {
            var icon=MorphIcons.View(symbol,Brushes.White,SizeUnit);
            if(Config.Motion && turn.Waiting)
                icon.BeginAnimation(OpacityProperty,new DoubleAnimation(.4,1,TimeSpan.FromMilliseconds(475)){AutoReverse=true});
            row.Children.Add(icon);
        }
        if(Config.Motion && !turn.Idle && !turn.Done && !turn.Waiting && turn.State!="思考中") {
            var line=progress[1];
            line.Width=width*.22;
            var move=new TranslateTransform();
            line.RenderTransform=move;
            move.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(-line.Width,width,TimeSpan.FromSeconds(1)));
        }
        double u=SizeUnit;
        var symbolView=(FrameworkElement)row.Children[0];
        BindAgent(symbolView,turn);
        string title=width>u*9?turn.Name+"   "+turn.State:turn.State;
        int hidden=Agent.Active.Length-1-others.Length;
        if(hidden>0) title+="  +"+hidden;
        if(!Config.Privacy && width>u*12 && turn.Balance!="") title+="     "+turn.Balance;
        if(!Config.Privacy && width>u*20) title+="    "+(turn.File!=""?turn.File:turn.Task!=""?turn.Task:turn.Project);
        string suffix=turn.Clock(DateTime.UtcNow);
        double timeWidth=suffix.Length*u*.46+12;
        if(width>timeWidth+u*3) row.Children.Add(Text(title,width-timeWidth-u-22));
        row.Children.Add(Text(suffix,Math.Min(width-u-12,timeWidth),true));
        foreach(var item in others) row.Children.Add(AgentIcon(item));
    }
    void BindAgent(FrameworkElement icon,AgentTurn t) {
        string id=t.Id;
        icon.Uid=id;
        icon.Tag=(Action)(()=>{if(Takeover) {selectedAgent=id;OpenDetails();}});
        icon.Cursor=Cursors.Hand;icon.ToolTip=t.Name+"  ·  "+t.State;
    }
    string selectedAgent;
    void FocusAgent(string id) {
        var target=Agent.Active.FirstOrDefault(t=>t.Id==id);
        if(!SmartActions.OpenAgent(target)) Say("未找到独立窗口");
    }
    FrameworkElement AgentIcon(AgentTurn t) {
        string glyph=t.Name=="Codex"?"terminal":t.Name=="Claude Code"?"agent-claude":t.Name=="GitHub Copilot"?"agent-copilot":
            t.Name=="Cursor"?"agent-cursor":t.Name=="Antigravity"?"agent-gravity":t.Name=="Gemini Code Assist"?"agent-gemini":
            t.Name=="OpenCode"?"agent-open":"cpu";
        FrameworkElement icon=t.IconPath!=""?SmartActions.AppIcon(t.IconPath,SizeUnit):MorphIcons.View(glyph,Brushes.White,SizeUnit);
        icon.Margin=new Thickness(4,0,4,0);
        BindAgent(icon,t);return icon;
    }
    void IdleRow(StackPanel row,double width,AgentTurn main) {
        double u=SizeUnit;
        var items=Agent.Active.OrderByDescending(t=>t.Id==main.Id).ToArray();
        int count=Math.Min(items.Length,Math.Max(1,(int)(width/(u*8))));
        double available=width/count-u-20;
        for(int i=0;i<count;i++) {
            var t=items[i];
            row.Children.Add(AgentIcon(t));
            string extra=i==count-1 && items.Length>count?"  +"+(items.Length-count):"";
            double room=available-(extra==""?0:u*2);
            string brief=t.Brief(Config.Privacy);
            string metric=Config.Privacy?"":t.Balance.Replace(" 剩余 "," ").Replace("小时","H").Replace("天","D");
            string choice=t.Name;
            foreach(var candidate in new[]{t.Name+"    "+brief,t.Name+"   "+metric,metric,t.Name+"   "+(Config.Privacy?"":t.Model),t.Name}) {
                if(String.IsNullOrWhiteSpace(candidate)) continue;
                var label=Text(candidate,10000);
                label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                if(label.DesiredSize.Width<=room+10) {choice=candidate;break;}
            }
            row.Children.Add(Text(choice.Trim(),room));
            if(extra!="") row.Children.Add(Text(extra,u*2-10,true));
        }
    }
    string detailKey;
    void RefreshDetails() {
        if(!Takeover) {detail.IsOpen=false;return;}
        var turn=Agent.Active.FirstOrDefault(t=>t.Id==selectedAgent)??MainTurn();
        string text=turn.Details(Config.Privacy);
        string key=turn.Id+text+pinned+String.Join("|",Agent.Active.Select(t=>t.Id+t.State+(t.Idle?t.Brief(Config.Privacy):t.Clock(DateTime.UtcNow))));
        if(key==detailKey) return;
        detailKey=key;
        var body=new StackPanel();
        body.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontFamily=Board.DefaultFont,
            FontSize=16,Foreground=Brushes.White,LineHeight=26});
        foreach(var item in Agent.Active) {
            string id=item.Id;
            if(Agent.Active.Length<2) break;
            var label=Text((id==pinned?"已固定  ":"")+item.Name+"   "+(item.Idle?item.Brief(Config.Privacy):item.State+"   "+item.Clock(DateTime.UtcNow)),300);
            body.Children.Add(Hit(label,"固定或取消固定",()=>{selectedAgent=id;pinned=pinned==id?null:id;detailKey=null;Refresh(true);}));
        }
        body.Children.Add(Hit(Text("打开 "+turn.Name+"  ↗",280),"打开应用",()=>{detail.IsOpen=false;FocusAgent(turn.Id);}));
        detail.Child=new Border{Width=354,Background=new SolidColorBrush(Color.FromArgb(242,19,20,23)),Padding=new Thickness(19),
            CornerRadius=new CornerRadius(7),Child=new ScrollViewer{MaxHeight=430,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=body}};
    }
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) {
        if(!Takeover) return;
        foreach(FrameworkElement icon in rows[1].Children) {
            var click=icon.Tag as Action;
            if(click==null || !icon.IsMouseOver) continue;
            if(e.ClickCount>=2) {detail.IsOpen=false;FocusAgent(icon.Uid);}
            else click();
            e.Handled=true;break;
        }
    }
    void OpenDetails() {
        if(Takeover) {
            detail.PlacementTarget=cells[1];
            detail.HorizontalOffset=(cells[1].ActualWidth-354)/2;
            detail.PopupAnimation=Config.Motion?PopupAnimation.Slide:PopupAnimation.None;
            detailKey=null;RefreshDetails();detail.IsOpen=true;
        }
    }
}

