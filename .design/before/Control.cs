using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using System.Globalization;

partial class ControlCenter : Window {
    readonly Settings s=Board.Config;
    readonly Output output=new Output();
    readonly SevenPaws pet=new SevenPaws();
    readonly Board preview=new Board {Preview=true};
    readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
    readonly DispatcherTimer timer=new DispatcherTimer();
    readonly string[] sections={"设备","键盘主题","灯效","桌面组件","校准","设置"};
    readonly string[] titles={"输出显示器","键盘外观","按键灯效","组件布局","视角与键位","偏好设置"};
    readonly string[] themes={"Crystal","Bold","Pixel"};
    int page;
    bool night,testing;
    Brush ink,muted,panel,green,selection,control,divider;
    StackPanel options;
    TextBlock status;
    Border stage;
    double ratio=1.6,last,check=-2000,saveAt=double.MaxValue;
    bool keysDirty,wasLighting,mediaWasActive;
    int lastMinute=-1;
    double nextForegroundCheck;
    bool PreviewVisible {
        get { return stage!=null && stage.Child!=null && IsVisible && WindowState!=WindowState.Minimized; }
    }
    string screens;
    public ControlCenter(bool test) {
        testing=test;
        InitSmartBar();
        Title="VITRA";
        Width=1080;Height=784;MinWidth=880;MinHeight=650;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=Board.DefaultFont;
        FontSize=14;
        PreviewMouseMove+=MoveWidget;
        PreviewMouseLeftButtonUp+=DropWidget;
        LostMouseCapture+=(o,e)=>{if(!IsMouseCaptured) CancelWidgetDrag();};
        PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.Escape && drag!=null) {CancelWidgetDrag();e.Handled=true;}
        };
        PreviewMouseDown+=(o,e)=>{
            var editor=Keyboard.FocusedElement as TextBox;
            if(editor!=null && !editor.IsMouseOver) Keyboard.ClearFocus();
        };
        preview.Pick=i=>{
            if(page!=4) return;
            Board.Selected=i;
            preview.RefreshKeys(true);
            RefreshOptions();
            scroller.ScrollToEnd();
        };
        Desktop.InputChanged=OnInput;
        SourceInitialized+=(o,e)=>{
            if(testing) return;
            var handle=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle).AddHook(Desktop.Receive);
            if(!Desktop.Listen(handle)) MessageBox.Show("键盘输入注册失败，请重新启动 VITRA。");
        };
        Closing+=(o,e)=>{ if(!testing) { e.Cancel=true; Hide(); } };
        if(!testing) InitTray();
        DrawUI();
        timer.Interval=TimeSpan.FromMilliseconds(250);
        timer.Tick+=(o,e)=>Frame();
        if(!testing) {
            IsVisibleChanged+=(o,e)=>Wake();
            StateChanged+=(o,e)=>Wake();
            timer.Start();
        }
    }
    void InitTray() {
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("打开 VITRA",null,(o,e)=>Open());
        menu.Items.Add("显示 / 隐藏副屏标识",null,(o,e)=>{ ToggleContent(); });
        foreach(var theme in themes) {
            var id=Array.IndexOf(themes,theme);
            menu.Items.Add(theme,null,(o,e)=>{s.Theme=id;Changed();RefreshOptions();});
        }
        menu.Items.Add("退出",null,(o,e)=>{ Cleanup(); Application.Current.Shutdown(); });
        tray.Text="VITRA";
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
        tray.ContextMenuStrip=menu;
        tray.DoubleClick+=(o,e)=>Open();
        tray.Visible=true;
    }
    public void Cleanup() {
        pet.Dispose();
        timer.Stop();
        output.Close();
        tray.Visible=false;
        tray.Dispose();
        Save();
    }
    public void Open() { Show(); WindowState=WindowState.Normal;Activate(); }
    void Wake() {
        check=-2000;
        keysDirty=true;
        if(PreviewVisible) preview.InvalidateVisual();
        timer.Interval=TimeSpan.FromMilliseconds(16);
    }
    void OnInput() {
        Board.ReadInput();
        if(s.PressAnimation) PressMotion.Capture(Board.Now);
        if((s.LightingEnabled && (output.View!=null || Lighting.Background)) || (PreviewVisible && page==2))
            LightingEngine.Shared.CaptureInput(Lighting,Board.Now/1000);
        if(output.View==null && !PreviewVisible) return;
        if(keysDirty) return;
        keysDirty=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(Frame));
    }
    bool lightingDirty=true;
    void Frame() {
        double now=Board.Now;
        bool refresh=now-check>=1000;
        if(refresh) {
            var fingerprint=String.Join("|",Output.Screens().Select(m=>m.DeviceName+m.Bounds));
            if(screens!=fingerprint) {
                screens=fingerprint;
                output.Sync();
                if(page==0) RefreshOptions();
                else UpdateRatio();
            }
            Board.ClockNight=IsNight();
            if(s.Mode==0 && IsVisible && night!=Board.ClockNight) DrawUI();
            check=now;
        }
        if(now>saveAt) Save();
        bool show=PreviewVisible;
        var live=output.View;
        bool visible=show || live!=null || output.Bar!=null;
        bool keyboard=live!=null || (show && !preview.OnlyWidgets);
        bool widgetsVisible=live!=null || (show && !preview.OnlyKeys);
        bool smartActive=UpdateSmartBar(now,show,refresh);
        bool musicView=(widgetsVisible && Array.IndexOf(s.Widgets,WidgetLayout.Music)>=0) || musicPreview!=null || (show && page==3);
        bool media=musicView || (smartActive && s.Bar.Has(BarModule.Music));
        bool audioControls=media || (smartActive && s.Bar.Has(BarModule.System));
        if(!testing) SyncPet(live,show);
        bool performanceView=(widgetsVisible && Array.IndexOf(s.Widgets,3)>=0) || (show && page==3) || performancePreview!=null;
        bool monitor=performanceView;
        monitor|=smartActive && (s.Bar.Has(BarModule.Devices) || s.Bar.Has(BarModule.Performance));
        if(!testing) HardwareMonitor.Shared.Configure(monitor?s.Performance.Interval:0);
        if(media && (refresh || !mediaWasActive)) Board.Music.Update();
        mediaWasActive=media;
        if(refresh && widgetsVisible) {
            int minute=(int)(DateTime.Now.Ticks/TimeSpan.TicksPerMinute);
            bool minuteChanged=minute!=lastMinute;
            lastMinute=minute;
            if(minuteChanged && datePreview!=null) datePreview.RefreshWidgets();
            bool updateWidgets=minuteChanged;
            if(updateWidgets && show && !preview.OnlyKeys) preview.RefreshWidgets();
            if(updateWidgets && live!=null) live.RefreshWidgets();
            if(minuteChanged && show && page==3)
                foreach(var sample in widgetSamples) sample.RefreshWidgets();
        }
        bool photoshop=Board.Photoshop;
        if(now>=nextForegroundCheck || keysDirty || refresh) {
            photoshop=keyboard && s.Adapt && Desktop.Photoshop();
            nextForegroundCheck=now+200;
        }
        if(keysDirty || refresh || Board.Photoshop!=photoshop) {
            Board.Photoshop=photoshop;
            if(show) preview.RefreshKeys();
            if(live!=null) live.RefreshKeys();
            if(IsVisible) UpdateStatus();
        }
        bool lightingEditor=show && page==2;
        bool engineActive=lightingEditor || (s.LightingEnabled && (keyboard || Lighting.Background));
        bool audioLighting=engineActive && Lighting.NeedsAudio;
        var engine=LightingEngine.Shared;
        bool lighting=engineActive && engine.Animate(Lighting,now/1000);
        if(engineActive && (lightingDirty || keysDirty || lighting || wasLighting)) {
            engine.Render(Lighting,now/1000,(now-last)/1000);
            SwitchLight.Update(KeyboardLayout.All[Lighting.Layout],engine);
        }
        lightingDirty=!engineActive;
        keysDirty=false;
        wasLighting=lighting;
        double dt=Math.Min(.12,(now-last)/1000);
        last=now;
        bool pressing=s.PressAnimation && keyboard && PressMotion.Active(now);
        if(pressing) {
            if(lightingEditor) lightingPreview.UpdatePress(now);
            else if(show) preview.UpdatePress(now);
            if(live!=null) live.UpdatePress(now);
        }
        int interval=lighting || pressing?16:(visible || saveAt<double.MaxValue?250:1000);
        interval=Math.Min(interval,UpdateMusic(audioControls,musicView,show,live,now,dt,audioLighting));
        if(performanceView) interval=Math.Min(interval,UpdatePerformance(show,live));
        var time=DateTime.Now;
        if(clockPreview!=null) interval=Math.Min(interval,clockPreview.RefreshClocks(time,false));
        if(show) interval=Math.Min(interval,preview.RefreshClocks(time,false));
        if(live!=null) interval=Math.Min(interval,live.RefreshClocks(time,false));
        if(show && page==3)
            foreach(var sample in widgetSamples) interval=Math.Min(interval,sample.RefreshClocks(time,false));
        if(timer.Interval.TotalMilliseconds!=interval) timer.Interval=TimeSpan.FromMilliseconds(interval);
    }
    void Save() {
        saveAt=double.MaxValue;
        try { s.Save(); } catch(Exception ex) { MessageBox.Show("保存设置失败\n"+ex.Message); }
    }
    bool IsNight() {
        return s.Mode==2 || (s.Mode==0 && Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1),0));
    }
    void Changed() {
        lightingDirty=true;
        if(page==2) lightingPreview.InvalidateVisual();
        saveAt=Board.Now+320;
        if(musicPreview!=null) {
            musicPreview.InvalidateVisual();
            foreach(var sample in widgetSamples) if(sample.Sample==WidgetLayout.Music) sample.InvalidateVisual();
        }
        if(performancePreview!=null) {
            performancePreview.InvalidateVisual();
            foreach(var sample in widgetSamples) if(sample.Sample==3) sample.InvalidateVisual();
        }
        if(clockPreview!=null) {
            clockPreview.InvalidateVisual();
            foreach(var sample in widgetSamples) if(sample.Sample==1) sample.InvalidateVisual();
        }
        if(PreviewVisible) preview.InvalidateVisual();
        if(output.View!=null) output.View.InvalidateVisual();
        if(timer.Interval.TotalMilliseconds>250) timer.Interval=TimeSpan.FromMilliseconds(250);
        UpdateStatus();
    }
    void ToggleContent() {
        s.HideContent=s.Output && !s.HideContent;
        s.Output=true;
        SyncOutput();
        Changed();
        RefreshOptions();
    }
    void SyncOutput() {
        if(!testing) output.Sync();
        Wake();
        UpdateStatus();
    }
    static Brush Paint(string hex) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }
    TextBlock Label(string value,double size=14,Brush color=null) {
        return new TextBlock { Text=value,FontSize=size,Foreground=color??ink,VerticalAlignment=VerticalAlignment.Center };
    }
    Button ActionButton(string title,Action action,bool selected=false) {
        var button=new Button {Content=title,Foreground=ink,Background=selected?selection:control,BorderThickness=new Thickness(0),
            Cursor=Cursors.Hand,Margin=new Thickness(0,2,5,2),MinHeight=33 };
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));
        border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.MarginProperty,new Thickness(13,6,13,6));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        border.AppendChild(content);
        button.Template=new ControlTemplate(typeof(Button)){VisualTree=border};
        button.MouseEnter+=(o,e)=>button.Background=selection;
        button.MouseLeave+=(o,e)=>button.Background=selected?selection:control;
        button.Click+=(o,e)=>action();
        return button;
    }
    ScrollViewer scroller;
    Grid previewHost;
    Border previewPanel;
    Button[] tabs;
    TextBlock pageTitle;

    void DrawUI() {
        night=Board.ClockNight=IsNight();
        ink=Paint(night?"#F3F5F6":"#191D20");
        muted=Paint(night?"#A1AAB3":"#59636B");
        panel=Paint(night?"#DE25282E":"#DDFFFFFF");
        control=Paint(night?"#803F434A":"#A7E7EAEE");
        divider=Paint(night?"#13FFFFFF":"#10091118");
        green=Paint("#DF87EB00");
        selection=Paint(night?"#3D87EB00":"#5787EB00");
        Background=new LinearGradientBrush(night?Color.FromRgb(18,20,24):Color.FromRgb(234,238,241),
            night?Color.FromRgb(26,29,33):Color.FromRgb(248,249,250),55);
        if(stage!=null) stage.Child=null;
        UseLayoutRounding=true;
        var root=new DockPanel();
        var surface=new Grid();
        surface.Children.Add(root);
        dragCanvas=new Canvas {IsHitTestVisible=false,ClipToBounds=true};
        surface.Children.Add(dragCanvas);
        Content=surface;
        var top=new Border {Background=panel,Padding=new Thickness(30,0,30,0),BorderBrush=divider,BorderThickness=new Thickness(0,0,0,1)};
        DockPanel.SetDock(top,Dock.Top);
        root.Children.Add(top);
        var bar=new DockPanel {Height=61,MaxWidth=1110};
        top.Child=bar;
        var brand=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,24,0)};
        brand.Children.Add(new Image {Source=AppLogo,Width=36,Height=36,VerticalAlignment=VerticalAlignment.Center});
        var word=Label("VITRA",25);
        word.Margin=new Thickness(8,0,0,0);
        brand.Children.Add(word);
        bar.Children.Add(brand);
        var menu=new UniformGrid {Rows=1,Columns=sections.Length,Width=630,HorizontalAlignment=HorizontalAlignment.Right};
        bar.Children.Add(menu);
        tabs=new Button[sections.Length];
        for(int i=0;i<tabs.Length;i++) {
            int index=i;
            var tab=new Button {Cursor=Cursors.Hand,Background=Brushes.Transparent,BorderBrush=Brushes.Transparent};
            var frame=new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.BorderThicknessProperty,new Thickness(0,0,0,2));
            frame.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
            frame.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
            var content=new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            frame.AppendChild(content);
            tab.Template=new ControlTemplate(typeof(Button)){VisualTree=frame};
            tab.Content=sections[i];
            tab.FontSize=16;
            tab.MouseEnter+=(o,e)=>{if(page!=index) tab.Background=control;};
            tab.MouseLeave+=(o,e)=>{if(page!=index) tab.Background=Brushes.Transparent;};
            tab.Click+=(o,e)=>{if(page!=index) Navigate(index);};
            tabs[i]=tab;
            menu.Children.Add(tab);
        }

        var body=new DockPanel{Margin=new Thickness(34,21,34,20),MaxWidth=1080};
        root.Children.Add(body);
        var title=new DockPanel{Margin=new Thickness(0,0,0,15)};
        pageTitle=Label("",25);
        title.Children.Add(pageTitle);
        status=Label("",14,muted);
        status.HorizontalAlignment=HorizontalAlignment.Right;
        title.Children.Add(status);
        DockPanel.SetDock(title,Dock.Top);
        body.Children.Add(title);
        previewHost=new Grid {Margin=new Thickness(0,0,0,15)};
        DockPanel.SetDock(previewHost,Dock.Top);
        body.Children.Add(previewHost);
        previewPanel=new Border{CornerRadius=new CornerRadius(5),Background=panel};
        previewHost.Children.Add(previewPanel);
        stage=new Border {CornerRadius=new CornerRadius(5),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        previewHost.Children.Add(stage);
        slotGrid=new Grid {HorizontalAlignment=HorizontalAlignment.Center};
        for(int i=0;i<4;i++) slotGrid.ColumnDefinitions.Add(new ColumnDefinition());
        slotGrid.RowDefinitions.Add(new RowDefinition());
        slotGrid.RowDefinitions.Add(new RowDefinition {Height=new GridLength(SlotBarHeight)});
        previewHost.Children.Add(slotGrid);
        barPreview=new SmartBar(true){VerticalAlignment=VerticalAlignment.Top};
        previewHost.Children.Add(barPreview);
        previewHost.SizeChanged+=(o,e)=>Fit();
        SizeChanged-=ResizeStage;
        SizeChanged+=ResizeStage;
        options=new StackPanel();
        scroller=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=options};
        body.Children.Add(scroller);
        Navigate(page);
    }
    void Navigate(int index) {
        CancelWidgetDrag();
        page=index;
        if(page!=4) Board.Selected=-1;
        for(int i=0;i<tabs.Length;i++) {
            tabs[i].BorderBrush=i==page?green:Brushes.Transparent;
            tabs[i].Foreground=i==page?ink:muted;
            tabs[i].Background=Brushes.Transparent;
        }
        pageTitle.Text=titles[page];
        bool show=page>=1 && page<=4;
        previewHost.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        preview.OnlyWidgets=page==3;
        preview.OnlyKeys=page==2;
        slotGrid.Visibility=page==3?Visibility.Visible:Visibility.Collapsed;
        previewPanel.Visibility=page==3?Visibility.Collapsed:Visibility.Visible;
        stage.VerticalAlignment=VerticalAlignment.Top;
        stage.Child=page==2?(UIElement)lightingPreview:show?preview:null;
        if(page==2) lightingPreview.Profile=Lighting;
        RefreshOptions();
        scroller.ScrollToTop();
        if(show) preview.InvalidateVisual();
        Wake();
    }
    void UpdateStatus() {
        string mode=output.View!=null?"副屏已连接":output.Bar!=null?"仅显示智能栏":s.Output && s.HideContent && Output.Target()!=null?"副屏内容已隐藏":s.Output?"等待副屏连接":"副屏未启用";
        string keyboard=Board.Photoshop && s.Adapt?"Photoshop":"ANSI 84";
        status.Text=keyboard+"     ·     "+themes[s.Theme]+"     ·     "+mode;
    }
    void StylePreview() {
        previewPanel.Background=StudioSurface(s.Theme,night);
        stage.Background=Paint(s.Theme==0?"#292B3138":"#5307060B");
        stage.CornerRadius=new CornerRadius(s.Theme==2?0:5);
        if(page==3) stage.Background=previewPanel.Background;
    }
    void ResizeStage(object sender,SizeChangedEventArgs e) { Fit(); }
    void Fit() {
        if(previewHost.Visibility!=Visibility.Visible) return;
        double height=ActualHeight>0?ActualHeight:Height;
        double width=previewHost.ActualWidth>0?previewHost.ActualWidth:Width-64;
        double heightFraction=.47;
        if(page==4) heightFraction=.405;
        double limit=Math.Max(225,Math.Min(520,height*heightFraction));
        double displayWidth=Math.Min(width,limit*ratio);
        if(preview.OnlyWidgets) {
            displayWidth=width;
        }
        stage.Width=displayWidth;
        stage.Height=displayWidth/ratio*(preview.OnlyWidgets?s.Header:1);
        if(preview.OnlyWidgets) stage.Height=Math.Min(stage.Height,height*.37);
        if(preview.OnlyKeys) {
            limit=Math.Min(limit,height-422);
            stage.Width=Math.Min(width,limit*16/6);
            stage.Height=stage.Width*6/16;
        }
        if(preview.OnlyWidgets) {
            foreach(var sample in widgetSamples) sample.Height=SampleHeight(height);
        }
        slotGrid.Width=stage.Width;
        double barHeight=stage.Height*s.Bar.Fraction(s.Header)*(preview.OnlyWidgets?1/s.Header:1);
        barPreview.Visibility=s.Bar.Enabled && !preview.OnlyKeys?Visibility.Visible:Visibility.Collapsed;
        barPreview.Width=stage.Width;
        barPreview.Height=barHeight;
        barPreview.Resize();
        slotGrid.Margin=new Thickness(0,barHeight,0,0);
        previewHost.Height=stage.Height+(preview.OnlyWidgets?SlotBarHeight:0);
    }
    DockPanel Line(string name,Panel destination=null) {
        var row=new DockPanel{LastChildFill=false};
        var caption=Label(name,16);
        caption.Width=185;
        row.Children.Add(caption);
        (destination??options).Children.Add(new Border{Background=panel,CornerRadius=new CornerRadius(4),Padding=new Thickness(19,8,15,8),
            Margin=new Thickness(0,0,0,2),Child=row,MinHeight=53});
        return row;
    }
    void Toggle(string label,bool value,Action<bool> apply,Panel group=null,string detail=null) {
        var row=group??Line(label);
        if(detail!=null) row.Children.Add(Label(detail,14,muted));
        var toggle=ActionButton("",()=>{
            apply(!value);
            Changed();
            RefreshOptions();
        });
        var track=new Border {Width=36,Height=20,CornerRadius=new CornerRadius(10),Padding=new Thickness(3),
            Background=value?green:Paint(night?"#586060":"#ADB5B3")};
        track.Child=new System.Windows.Shapes.Ellipse{Width=14,Height=14,Fill=value?Paint("#172114"):Brushes.White,
            HorizontalAlignment=value?HorizontalAlignment.Right:HorizontalAlignment.Left};
        var contents=new StackPanel{Orientation=Orientation.Horizontal};
        contents.Children.Add(track);
        if(group==null) {
            DockPanel.SetDock(toggle,Dock.Right);
            toggle.Background=Brushes.Transparent;
            toggle.MouseLeave+=(o,e)=>toggle.Background=Brushes.Transparent;
        } else {
            var state=Label(label,15);
            state.Margin=new Thickness(10,0,0,0);
            contents.Children.Add(state);
        }
        toggle.Content=contents;
        System.Windows.Automation.AutomationProperties.SetName(toggle,label);
        row.Children.Add(toggle);
    }
    void Choice(string label,string[] values,int selected,Action<int> apply) {
        var row=Line(label);
        for(int i=0;i<values.Length;i++) {
            int index=i;
            row.Children.Add(ActionButton(values[i],()=>{
                if(index==selected) return;
                apply(index);
                Changed();
                RefreshOptions();
            },index==selected));
        }
    }
    static readonly ControlTemplate sliderStyle=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"
        <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                         xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
            <Grid Background='Transparent'>
                <Border Height='4' CornerRadius='2' Background='{TemplateBinding Background}'/>
                <Track x:Name='PART_Track'>
                    <Track.DecreaseRepeatButton>
                        <RepeatButton Command='Slider.DecreaseLarge' Focusable='False' Background='{TemplateBinding Foreground}'>
                            <RepeatButton.Template>
                                <ControlTemplate TargetType='RepeatButton'>
                                    <Border Height='4' CornerRadius='2' Background='{TemplateBinding Background}'/>
                                </ControlTemplate>
                            </RepeatButton.Template>
                        </RepeatButton>
                    </Track.DecreaseRepeatButton>
                    <Track.Thumb>
                        <Thumb Width='16' Height='16' Background='{TemplateBinding Foreground}'>
                            <Thumb.Template>
                                <ControlTemplate TargetType='Thumb'>
                                    <Ellipse Fill='#FF212624' Stroke='{TemplateBinding Background}' StrokeThickness='3'/>
                                </ControlTemplate>
                            </Thumb.Template>
                        </Thumb>
                    </Track.Thumb>
                    <Track.IncreaseRepeatButton>
                        <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
                            <RepeatButton.Template>
                                <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
                            </RepeatButton.Template>
                        </RepeatButton>
                    </Track.IncreaseRepeatButton>
                </Track>
            </Grid>
        </ControlTemplate>");
    Slider Range(string title,double min,double max,double value,Action<double> set,string suffix="",Panel destination=null) {
        var row=Line(title,destination);
        var slider=new Slider {Minimum=min,Maximum=max,Value=value,Height=32,Template=sliderStyle,
            Background=Paint(night?"#515758":"#D4DBD8"),Foreground=green,Cursor=Cursors.Hand,
            VerticalAlignment=VerticalAlignment.Center,IsMoveToPointEnabled=true,SmallChange=(max-min)/200};
        var number=new TextBox {
            Text=value.ToString("0.######"),TextAlignment=TextAlignment.Right,Width=89,Height=32,
            Foreground=ink,CaretBrush=ink,Background=control,BorderBrush=divider,SelectionBrush=green,
            VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(20,0,8,0),
            Padding=new Thickness(6,1,6,1),FontSize=16,ToolTip=String.Format("{0} – {1}{2}",min,max,suffix)
        };
        System.Windows.Automation.AutomationProperties.SetName(number,title);
        System.Windows.Automation.AutomationProperties.SetName(slider,title);
        slider.ValueChanged+=(o,e)=>{
            set(slider.Value);
            number.Text=slider.Value.ToString("0.######");
            number.BorderBrush=number.IsKeyboardFocused?green:divider;
            Changed();
        };
        number.PreviewMouseLeftButtonDown+=(o,e)=>{
            if(number.IsKeyboardFocused) return;
            e.Handled=true;
            number.Focus();
        };
        number.GotKeyboardFocus+=(o,e)=>{number.SelectAll();number.BorderBrush=green;};
        number.TextChanged+=(o,e)=>{
            if(!number.IsKeyboardFocused) return;
            double parsed;
            number.BorderBrush=ReadNumber(number.Text,min,max,out parsed)?green:Brushes.IndianRed;
        };
        Action commit=()=>{
            double parsed;
            if(ReadNumber(number.Text,min,max,out parsed) && number.Text!=slider.Value.ToString("0.######"))
                slider.Value=parsed;
            number.Text=slider.Value.ToString("0.######");
        };
        number.LostKeyboardFocus+=(o,e)=>{commit();number.BorderBrush=divider;};
        number.PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.Enter) {
                double parsed;
                if(!ReadNumber(number.Text,min,max,out parsed)) {
                    number.SelectAll();
                    e.Handled=true;
                    return;
                }
                commit();
            } else if(e.Key==Key.Escape) number.Text=slider.Value.ToString("0.######");
            else return;
            e.Handled=true;
            slider.Focus();
        };
        var unitLabel=Label(suffix.Trim(),14,muted);
        unitLabel.Width=34;
        row.LastChildFill=true;
        DockPanel.SetDock(unitLabel,Dock.Right);
        DockPanel.SetDock(number,Dock.Right);
        row.Children.Add(unitLabel);
        row.Children.Add(number);
        row.Children.Add(slider);
        return slider;
    }
    static bool ReadNumber(string text,double min,double max,out double value) {
        const NumberStyles format=NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign;
        string input=text.Trim();
        bool valid=double.TryParse(input,format,CultureInfo.CurrentCulture,out value) ||
            double.TryParse(input,format,CultureInfo.InvariantCulture,out value);
        return valid && value>=min && value<=max;
    }
}
