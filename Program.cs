using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Linq;
using System.Diagnostics;

partial class ControlCenter {
    [System.Runtime.InteropServices.DllImport("user32")]
    static extern void NotifyWinEvent(uint evt,IntPtr hwnd,int obj,int child);
    void VerifyPetLock(Action<bool,string> assert) {
        var handle=new WindowInteropHelper(this).Handle;
        var source=HwndSource.FromHwnd(handle);
        int cancels=0;
        HwndSourceHook watch=delegate(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled) {
            if(msg==0x1F) cancels++;
            return IntPtr.Zero;
        };
        source.AddHook(watch);
        try {
            using(var guard=new SevenPaws.SlotLock()) {
                int pid=Process.GetCurrentProcess().Id;
                assert(!guard.Attach(handle,pid+1),"reject foreign window");
                assert(guard.Attach(handle,pid) && guard.Attach(handle,pid),"lock hosted window");
                NotifyWinEvent(0xA,handle,0,0);
                RunTrayFrames(120);
                assert(cancels==1,"cancel move once");
            }
            NotifyWinEvent(0xA,handle,0,0);
            RunTrayFrames(120);
            assert(cancels==1,"release pet move lock");
        } finally {source.RemoveHook(watch);}
    }
    void VerifySmartBar(Action<bool,string> assert) {
        Navigate(3);
        UpdateLayout();
        var original=s.Bar;
        s.Bar=new SmartSettings();
        try {
            var center=new[]{BarModule.Performance};
            assert(CenterPages.Next(-2,1,center,true,true)==-1,"agent to live media");
            assert(CenterPages.Next(-1,1,center,true,true)==0,"media to pinned performance");
            assert(CenterPages.Next(0,1,center,true,true)==-2,"performance to agent");
            assert(CenterPages.Next(-2,-1,center,true,true)==0,"reverse center navigation");
            assert(CenterPages.Next(-2,1,center,true,false)==0,"skip unavailable or side media");
            assert(CenterPages.Next(0,1,center,false,true)==-1,"media without agent");
            assert(CenterPages.Next(-1,1,new[]{BarModule.Music,BarModule.Empty,BarModule.System},true,true)==2,"skip duplicate media and empty");
            var bar=new SmartSettings();
            bar.Slots[0].Modules=new[]{BarModule.Music,BarModule.Launcher,BarModule.Performance};
            bar.Slots[1].Modules=new[]{BarModule.Music};
            assert(bar.CenterModule(0,0,0,true,true,true)==BarModule.Empty,"left media takes precedence");
            assert(bar.CenterModule(1,0,0,true,true,true)==BarModule.Music,"rotation restores center media");
            assert(bar.CenterModule(0,0,0,true,false,false)==BarModule.Empty,"idle center is blank");
        assert(bar.CenterModule(1,0,0,false,true,false)==BarModule.Empty,"paused center is blank");
        assert(bar.CenterModule(1,0,0,false,false,false)==BarModule.Empty,"no session without idle switching");
        assert(bar.CenterModule(1,0,0,false,false,false,true)==BarModule.Music,"editor retains media slot");
            assert(bar.CenterModule(0,0,0,false,false,false,true)==BarModule.Empty,"fixed preview deduplication");
            bar.Slots[2].Modules=new[]{BarModule.Music};
            assert(bar.CenterModule(1,0,0,true,true,true)==BarModule.Empty,"right media takes precedence");
            bar.Slots[1].Modules=new[]{BarModule.Music,BarModule.Empty,BarModule.Shortcuts};
            assert(bar.CenterModule(0,0,0,true,true,true)==BarModule.Shortcuts,"center non-media fallback");
            assert(bar.CenterModule(0,2,0,true,true,true)==BarModule.Shortcuts,"explicit center selection");
            SmartBar.DropModule(0,BarModule.Music);
            var media=s.Bar.Slots[0];
            assert(media.DisplayModule(0,true,false)==BarModule.Music,"idle media stays visible");
            media.Modules=new[]{BarModule.Music,BarModule.Empty,BarModule.System};
            assert(media.DisplayModule(0,true,false)==BarModule.System,"skip blank fallback");
            assert(media.DisplayModule(0,true,true)==BarModule.Music,"paused session keeps controls");
            assert(media.DisplayModule(0,false,false)==BarModule.Music,"preview keeps media controls");
            media.Modules=new[]{BarModule.Music};
            SmartBar.DropModule(0,BarModule.Performance);
            SmartBar.SwapSlots(0,2);
            assert(s.Bar.Slots[2].Modules[0]==BarModule.Performance,"smart slot swap");
            var position=preview.Position(20);
            foreach(BarModule module in Enum.GetValues(typeof(BarModule))) {
                SmartBar.DropModule(1,module);
                UpdateLayout();
                barPreview.Refresh(true);
                UpdateLayout();
                assert(barPreview.ActualHeight>0 && preview.Buttons.All(r=>r.Top>=barPreview.ActualHeight-.5),"smart bar control bounds");
                assert(preview.Position(20)==position,"smart bar keyboard calibration");
            }
            s.Bar.Enabled=false;
            BarChanged();
            UpdateLayout();
            assert(barPreview.Visibility==Visibility.Collapsed && slotGrid.Margin.Top==0,"smart bar disabled");
            s.Bar.Enabled=true;
            s.Bar.Privacy=true;
            s.Bar.Slots[1].Modules=new[]{BarModule.Devices,BarModule.Music};
            var serializer=new System.Xml.Serialization.XmlSerializer(typeof(Settings));
            using(var stream=new MemoryStream()) {
                serializer.Serialize(stream,s);
                stream.Position=0;
                var restored=((Settings)serializer.Deserialize(stream)).Bar;
                assert(restored.Privacy && restored.Slots[1].Modules.SequenceEqual(s.Bar.Slots[1].Modules),"smart settings round trip");
            }
        } finally {
            s.Bar=original;
            BarChanged();
            UpdateLayout();
        }
    }
    void VerifyMusic(Action<bool,string> assert) {
        var sample=widgetSamples.Single(item=>item.Sample==WidgetLayout.Music);
        var card=(StackPanel)((Border)sample.Parent).Parent;
        var settings=((Panel)card.Children[1]).Children.OfType<Button>().Single();
        var original=s.Music;
        s.Music=new MusicSettings();
        int count=0;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            var dialog=OwnedWindows.OfType<Window>().Single();
            try {
                Rect[] targets=null;
                foreach(MusicStyle style in Enum.GetValues(typeof(MusicStyle))) {
                    var styles=(Panel)musicControls.Children[0];
                    var button=(Button)styles.Children[(int)style];
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.UpdateLayout();
                    var bitmap=new RenderTargetBitmap(560,210,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(musicPreview);
                    assert(s.Music.Style==style,"music theme "+style);
                    if(targets==null) targets=musicPreview.Buttons.ToArray();
                    assert(targets.Length==6 && targets.SequenceEqual(musicPreview.Buttons),"stable playback controls");
                    assert(targets.All(rect=>new Rect(0,0,560,210).Contains(rect)),"music bounds");
                    count++;
                }
                s.Music.Columns=43;
                var serializer=new System.Xml.Serialization.XmlSerializer(typeof(Settings));
                using(var stream=new MemoryStream()) {
                    serializer.Serialize(stream,s);
                    stream.Position=0;
                    var saved=((Settings)serializer.Deserialize(stream)).Music;
                    assert(saved.Style==MusicStyle.VU && saved.Columns==43,"music persistence");
                }
            } finally {dialog.Close();}
        }));
        settings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        assert(count==8 && musicPreview==null,"music dialog cleanup");
        s.Music=original;
        RefreshOptions();
        UpdateLayout();
    }
    void VerifyPerformance(Action<bool,string> assert) {
        var sample=widgetSamples.Single(item=>item.Sample==3);
        var card=(StackPanel)((Border)sample.Parent).Parent;
        var settings=((Panel)card.Children[1]).Children.OfType<Button>().Single();
        assert(System.Windows.Automation.AutomationProperties.GetName(settings)=="系统性能设置","performance settings entry");
        var original=s.Performance;
        s.Performance=new PerformanceSettings{Items=new[]{"CPU","GPU","RAM","TX","FAN","BAT"},Primary=2};
        int count=0;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            var dialog=OwnedWindows.OfType<Window>().Single();
            try {
                foreach(PerformanceStyle style in Enum.GetValues(typeof(PerformanceStyle))) {
                    var styles=(Panel)performanceControls.Children[0];
                    var button=(Button)styles.Children[(int)style];
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.UpdateLayout();
                    assert(s.Performance.Style==style,"performance style "+style);
                    assert(performancePreview.ActualWidth==336 && performancePreview.ActualHeight==176,"stable monitor preview");
                    var bitmap=new RenderTargetBitmap(336,176,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(performancePreview);
                    count++;
                }
                MoveMetric(2,-1);
                assert(s.Performance.Primary==1 && s.Performance.Items[1]=="RAM","primary follows order");
                s.Performance.Interval=500;
                var serializer=new System.Xml.Serialization.XmlSerializer(typeof(Settings));
                using(var stream=new MemoryStream()) {
                    serializer.Serialize(stream,s);
                    stream.Position=0;
                    var saved=((Settings)serializer.Deserialize(stream)).Performance;
                    assert(saved.Items.SequenceEqual(s.Performance.Items) && saved.Interval==500 &&
                        saved.Style==PerformanceStyle.Terminal,"performance settings persistence");
                }
            } finally {dialog.Close();}
        }));
        settings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        assert(count==8 && performancePreview==null,"monitor dialog cleanup");
        assert(ThermalSensors.Required(new[]{"CPU","RAM","DISK"},false)==SensorNeeds.None,"thermal demand disabled");
        assert(ThermalSensors.Required(new[]{"CPU","GPU","SSD °C","FAN"},true)==SensorNeeds.All,"thermal demand");
        var shared=AidaSensors.Parse("<temp><id>TCPUPKG</id><value>49.5</value></temp>"+
            "<temp><id>TCC-1-2</id><value>48</value></temp><temp><id>TCC-1-1</id><value>51</value></temp>"+
            "<temp><id>TMOBO</id><value>34</value></temp><fan><id>FCPU</id><value>1000</value></fan>");
        assert(shared["CPU °C"]==49.5 && shared["MAX °C"]==51 && shared["MB °C"]==34 && shared["FAN"]==1000,"AIDA values");
        var native=new HardwareSample();
        SensorReader.Map("/intelcpu/0","Temperature","CPU Core #1 Distance to TjMax",65,native);
        assert(double.IsNaN(native["CPU °C"]) && double.IsNaN(native["MAX °C"]),"temperature delta excluded");
        SensorReader.Map("/intelcpu/0","Temperature","CPU Package",42,native);
        native.CpuSource="LibreHardwareMonitor";
        native.MergeMissing(shared);
        assert(native["CPU °C"]==42 && native.CpuSource=="LibreHardwareMonitor" && native["FAN"]==1000,"native priority");
        var temps=new HardwareSample();
        temps["GPU °C"]=47.4;
        var heat=new PerformanceFrame(s.Performance,MonitorHistory.Empty.Append(temps),Board.Now,new double[6]);
        int cpuIndex=Array.IndexOf(s.Performance.Items,"CPU"),gpuIndex=Array.IndexOf(s.Performance.Items,"GPU");
        assert(heat.ShowHeat(cpuIndex) && heat.Extra(cpuIndex)=="N/A" && heat.Extra(gpuIndex)=="47°C","temperature data and fallback");
        s.Performance.Details=false;
        heat=new PerformanceFrame(s.Performance,heat.History,Board.Now,new double[6]);
        assert(!heat.ShowHeat(cpuIndex) && heat.Extra(gpuIndex)=="","hide paired temperatures");
        s.Performance.Details=true;
        s.Performance.Items[5]="GPU °C";
        heat=new PerformanceFrame(s.Performance,heat.History,Board.Now,new double[6]);
        assert(!heat.ShowHeat(gpuIndex) && heat.Extra(gpuIndex)=="","no duplicate temperature");
        assert(Metric.All["FAN"].Format(new HardwareSample()["FAN"])=="N/A","missing telemetry");
        s.Performance=original;
        RefreshOptions();
        UpdateLayout();
    }
    void VerifyWidgets(Action<bool,string> assert) {
        Navigate(3);
        UpdateLayout();
        var clockButton=widgetSamples.First(sample=>sample.Sample==1);
        var card=(StackPanel)((Border)clockButton.Parent).Parent;
        var settings=((DockPanel)card.Children[1]).Children.OfType<Button>().Single();
        bool verified=false;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            var dialog=OwnedWindows.OfType<Window>().Single();
            try {
                var styles=(Panel)clockControls.Children[0];
                foreach(var button in styles.Children.OfType<Button>().ToArray()) {
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.UpdateLayout();
                    assert(s.Time.Style.ToString()==button.Content.ToString(),"clock style picker");
                    assert(clockPreview.ActualWidth==320 && clockPreview.ActualHeight==172,"fixed preview size");
                }
                verified=true;
            } finally {dialog.Close();}
        }));
        settings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        assert(verified && clockPreview==null,"clock dialog cleanup");
        s.Time.Style=ClockStyle.Mono;
        UpdateLayout();
        VerifyPerformance(assert);
        VerifyMusic(assert);
        var original=s.Widgets;
        Action<int,int,int> move=(type,source,cell)=>{
            drag=new WidgetDrag {Type=type,Source=source};
            var position=new Point((cell+.5)*slotGrid.ActualWidth/4,slotGrid.ActualHeight/2);
            UpdateWidgetDrag(new Point(50,50),position);
            assert(targetMark.Visibility==Visibility.Visible,"widget target");
            FinishWidgetDrag(position);
            UpdateLayout();
        };
        move(2,-1,1);
        assert(s.Widgets.SequenceEqual(new[]{1,2,4,3}),"split wide widget");
        move(4,-1,3);
        assert(s.Widgets.SequenceEqual(new[]{1,2,4,5}),"music at right edge");
        move(1,0,3);
        assert(s.Widgets.SequenceEqual(new[]{0,2,4,1}),"split right half of music");
        assert(preview.Buttons.Count==0,"compact player has no control targets");
        move(4,-1,0);
        move(1,3,0);
        assert(s.Widgets.SequenceEqual(new[]{1,4,4,0}),"split left half of music");
        ApplyWidgets(new[]{4,5,2,1});
        UpdateLayout();
        Action<int,int> click=(column,index)=>{
            var bar=slotGrid.Children.OfType<DockPanel>().Single(p=>Grid.GetColumn(p)==column);
            bar.Children.OfType<Button>().ElementAt(index).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        click(0,1);
        assert(s.Widgets.SequenceEqual(new[]{4,0,2,1}),"shrink");
        click(0,1);
        click(2,0);
        click(3,0);
        move(4,0,2);
        assert(s.Widgets.SequenceEqual(new[]{0,0,4,5}),"move to empty pair");
        drag=new WidgetDrag {Type=1,Source=-1};
        UpdateWidgetDrag(new Point(60,60),new Point(25,25));
        UpdateWidgetDrag(new Point(90,90),new Point(-5,25));
        FinishWidgetDrag(new Point());
        assert(s.Widgets.SequenceEqual(new[]{0,0,4,5}) && dragCanvas.Children.Count==0,"cancel drag");
        move(WidgetLayout.Analog,-1,0);
        move(2,-1,2);
        click(2,1);
        assert(s.Widgets.SequenceEqual(new[]{6,2,5,4}),"analog clock and wide calendar");
        move(WidgetLayout.Pet,-1,0);
        assert(s.Widgets[0]==WidgetLayout.Pet,"pet drop");
        assert(File.Exists(SevenPaws.Executable),"upstream portable package");
        assert(preview.PetAreas.Count==1 && !preview.OriginalPet,"static pet preview");
        if(output.View==null) {
            SyncPet();
            assert(hostedPetBoard==null && !preview.OriginalPet && !pet.Ready,"preview never hosts 7paws");
        }
        move(WidgetLayout.Pet,-1,3);
        assert(s.Widgets.Count(type=>type==WidgetLayout.Pet)==1,"single upstream instance");
        ApplyWidgets(original);
    }
    void VerifyEditors(Action<bool,string> assert,string file) {
        int count=0;
        Action[] sheets={null,EffectOptions,ProfileOptions,LayerOptions,SmartOptions,WidgetSettings,null,AlignmentSettings,Preferences,DisplaySettings};
        int[] pages={2,2,2,2,3,3,4,4,0,0};
        for(int i=0;i<pages.Length;i++) {
            Navigate(pages[i]);
            if(sheets[i]==AlignmentSettings) preview.Pick(0);
            else if(sheets[i]!=null) OpenSheet("设置",sheets[i]);
            else CloseSheet();
            UpdateLayout();
            if(sheet!=null) {sheet.UpdateLayout();CaptureUi(sheet,file+"sheet"+i);}
            var body=sheet==null?options:sheetBody;
            foreach(var row in body.Children.OfType<Border>().Select(item=>item.Child).OfType<DockPanel>()) {
                var slider=row.Children.OfType<Slider>().SingleOrDefault();
                if(slider==null) continue;
                count++;
                var number=row.Children.OfType<TextBox>().Single();
                var source=PresentationSource.FromVisual(number);
                Action<Key> send=key=>number.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,source,0,key){
                    RoutedEvent=Keyboard.PreviewKeyDownEvent});
                double previous=slider.Value;
                assert(slider.TickFrequency==1 && slider.IsSnapToTickEnabled && slider.Minimum%1==0 && slider.Maximum%1==0,"integer slider");
                double testValue=slider.Minimum+1;
                number.Text=testValue.ToString();
                send(Key.Enter);
                assert(slider.Value==testValue,"numeric input "+count);
                number.Text="1.5";
                send(Key.Enter);
                assert(slider.Value==testValue,"reject fraction "+count);
                number.Text="invalid";
                send(Key.Enter);
                assert(slider.Value==testValue,"invalid input "+count);
                number.Text=(slider.Maximum+1).ToString();
                send(Key.Enter);
                assert(slider.Value==testValue,"upper limit "+count);
                number.Text=previous.ToString();
                send(Key.Escape);
                assert(number.Text==testValue.ToString() && slider.Value==testValue,"cancel "+count);
                slider.Value=previous;
                assert(number.Text==previous.ToString("0.######"),"slider sync "+count);
            }
        }
        CloseSheet();
        assert(count>=19,"slider coverage "+count);
        var trayView=TrayContents();
        trayView.Measure(new Size(324,double.PositiveInfinity));
        trayView.Arrange(new Rect(0,0,324,trayView.DesiredSize.Height));
        trayView.UpdateLayout();
        CaptureUi(trayView,file+"tray");
        VerifyAppearance(assert,file);
    }
    void CaptureUi(FrameworkElement view,string file) {
        if(Environment.GetEnvironmentVariable("VITRA_RENDER_ALL")!="1") return;
        var bitmap=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(file+".png")) encoder.Save(stream);
    }
    void VerifyDates(Action<bool,string> assert,string file) {
        var original=s.Dates;
        s.Dates=new CalendarSettings();
        assert(CalendarTerms.Index(new DateTime(2026,12,22))==23,"winter solstice");
        assert(Board.DayNote(new DateTime(2024,2,10),s.Dates).Contains("春节"),"lunar new year");
        assert(Board.DayNote(new DateTime(2024,2,29),new CalendarSettings{Lunar=true}).Contains("二十"),"leap day");
        var sheet=new RenderTargetBitmap(820,700,96,96,PixelFormats.Pbgra32);
        var canvas=new Canvas{Background=Paint("#181A1C")};
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            var dialog=OwnedWindows.OfType<Window>().Single();
            try {
                for(int i=0;i<4;i++) {
                    for(int j=0;j<2;j++) {
                        var row=(DockPanel)((Border)dateControls.Children[j]).Child;
                        var choice=row.Children.OfType<Button>().ElementAt(j==0?i:1);
                        choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        dialog.UpdateLayout();
                        assert((int)s.Dates.Style==i,"calendar style");
                        var board=new Board{OnlyWidgets=true,Sample=2,WideDate=j==1,Width=j==0?290:500,Height=165};
                        board.Measure(new Size(board.Width,165));
                        board.Arrange(new Rect(0,0,board.Width,165));
                        var image=new RenderTargetBitmap((int)board.Width,165,96,96,PixelFormats.Pbgra32);
                        image.Render(board);
                        var tile=new Image{Source=image};
                        Canvas.SetLeft(tile,j*310);Canvas.SetTop(tile,i*175);canvas.Children.Add(tile);
                        board.BrowseDate(0,-120);
                        assert(board.MonthOffset(0)==1,"calendar next");
                        board.BrowseDate(0,0);
                        assert(board.MonthOffset(0)==0,"calendar today");
                    }
                    datePreview.WideDate=false;datePreview.Width=320;DateOptions();
                }
            } finally {dialog.Close();}
        }));
        OpenCalendarSettings();
        assert(datePreview==null && canvas.Children.Count==8,"calendar previews");
        canvas.Measure(new Size(820,700));canvas.Arrange(new Rect(0,0,820,700));
        sheet.Render(canvas);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(sheet));
        using(var stream=File.Create(file+".calendar.png")) encoder.Save(stream);
        s.Dates=original;
    }
    void VerifyClocks(Action<bool,string> assert) {
        var visual=new DrawingVisual();
        var clock=new ClockWidget();
        var time=new ClockSettings{TwelveHour=true,Opacity=0};
        var slot=new ClockSlot(0,1,new Rect(0,0,240,132),TextAlignment.Left);
        var now=new DateTime(2026,12,18,23,59,59);
        var hashes=new System.Collections.Generic.HashSet<string>();
        foreach(ClockStyle style in Enum.GetValues(typeof(ClockStyle))) {
            using(var dc=visual.RenderOpen()) clock.Draw(dc,slot,style,time,now,false);
            var pixels=new byte[240*132*4];
            var bitmap=new RenderTargetBitmap(240,132,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.CopyPixels(pixels,240*4,0);
            assert(pixels.Any(value=>value!=0),"clock visible "+style);
            using(var sha=System.Security.Cryptography.SHA256.Create())
                assert(hashes.Add(Convert.ToBase64String(sha.ComputeHash(pixels))),"distinct clock "+style);
        }
        var flip=new FlipClock();
        using(var dc=visual.RenderOpen()) {
            flip.Draw(new ClockFrame(dc,time,now,Brushes.White,TextAlignment.Center,false));
            assert(!flip.Animating,"flip initial frame");
            flip.Draw(new ClockFrame(dc,time,now.AddSeconds(1),Brushes.White,TextAlignment.Center,false));
            assert(flip.Animating,"flip midnight transition");
            flip.Reset();
            assert(!flip.Animating,"flip reset");
        }
        var serializer=new System.Xml.Serialization.XmlSerializer(typeof(Settings));
        using(var stream=new MemoryStream()) {
            time.Style=ClockStyle.Matrix;
            time.ShowSeconds=false;
            time.ShowDate=false;
            time.FollowTheme=false;
            time.PixelColor="#42CF75";
            time.PixelBrightness=.6;
            serializer.Serialize(stream,new Settings{Time=time});
            stream.Position=0;
            var saved=((Settings)serializer.Deserialize(stream)).Time;
            assert(saved.Style==time.Style && saved.TwelveHour && !saved.ShowSeconds && !saved.ShowDate &&
                !saved.FollowTheme && saved.PixelColor==time.PixelColor && saved.PixelBrightness==.6,
                "clock options round trip");
        }
    }
    public void Verify(string file) {
        Action<bool,string> assert=(result,name)=>{if(!result) throw new Exception(name);};
        if(Environment.GetEnvironmentVariable("VITRA_VERIFY_BLUR")=="1") {
            var area=new System.Drawing.Rectangle(-12000,-12000,320,180);
            for(int rep=0;rep<2;rep++) using(var glass=new WallpaperBlur()) {
                glass.Start(area,25);
                glass.SetAmount(0);
                foreach(var finish in new[]{0,1,2,0}) {
                    glass.SetAmount(100,finish);
                    RunTrayFrames(65);
                }
                RunTrayFrames(100);
                assert(Desktop.WindowBounds(glass.Handle)==area,"wallpaper bounds");
                assert((Desktop.GetWindowLong(glass.Handle,-20)&0x08000028)==0x08000020,"wallpaper pass through");
            }
        }
        assert(Keycap.All.Count==84,"key count");
        GlyphTypeface glyph;
        var face=new Typeface(Board.DefaultFont,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        assert(face.TryGetGlyphTypeface(out glyph) && glyph.FamilyNames.Values.Contains("Smiley Sans"),"Smiley Sans");
        var letter=Keycap.All.First(k=>k.Label=="A");
        assert(letter.Legend(true,true)=="a" && letter.Legend(true,false)=="A","caps");
        assert(!Desktop.Matches("primary","primary",1) && !Desktop.Matches("second","third",0)
            && Desktop.Matches("second","second",0),"monitor selection");
        assert(Keycap.All.First(k=>k.Label=="C").Icon(true,false,false)=="copy","copy");
        Left=-12000;Top=-12000;WindowStartupLocation=WindowStartupLocation.Manual;ShowInTaskbar=false;ShowActivated=false;Show();
        for(int i=sections.Length-1;i>=0;i--) {
            s.Theme=i%3;
            Board.Photoshop=i==4;
            Navigate(i);
            UpdateLayout();
            if(i==3) {barPreview.Refresh(true);UpdateLayout();}
            if(i==2) {
                LightingEngine.Shared.Render(Lighting,0,1/60.0);
                SwitchLight.Update(KeyboardLayout.All[Lighting.Layout],LightingEngine.Shared);
                lightingPreview.InvalidateVisual();
            }
            assert((stage.Child==preview)==(i==1 || i==3 || i==4),"page preview "+i);
            if(i==2) assert(stage.Child==lightingPreview,"lighting editor preview");
            var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(this);
            if(i==0 || i==4 || Environment.GetEnvironmentVariable("VITRA_RENDER_ALL")=="1") {
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using(var stream=File.Create(file+i+".png")) encoder.Save(stream);
            }
            if(i==2) assert(lightingPreview.ActualWidth>0 && lightingPreview.ActualHeight>0,"lighting preview");
            if(i==1 || i==3 || i==4) assert(preview.Buttons.Count==MusicWidget.Controls,"controls");
        }
        VerifyLighting(assert);
        VerifyPetLock(assert);
        VerifySmartBar(assert);
        VerifyWidgets(assert);
        VerifyClocks(assert);
        VerifyDates(assert,file);
        VerifyEditors(assert,file);
        Navigate(1);
        var choices=(Panel)options.Children[0];
        var themeButton=choices.Children.OfType<Button>().Last();
        themeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        assert(s.Theme==2 && status.Text.Contains("Pixel"),"theme switch");
        UpdateLayout();
        var handle=new WindowInteropHelper(this).Handle;
        assert(Desktop.Listen(handle),"raw input registration");
        Board.Music.Update();
        var target=Output.Screens().FirstOrDefault();
        if(target!=null && Environment.GetEnvironmentVariable("VITRA_CHECK_LAYER")=="1") {
            s.Target=target.DeviceName;
            s.HideBar=false;
            s.Output=true;
            s.Widgets[0]=WidgetLayout.Pet;
            output.Sync();
        }
        var frame=new DispatcherFrame();
        var end=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(700) };
        end.Tick+=(o,e)=>{end.Stop();frame.Continue=false;};
        end.Start();
        Dispatcher.PushFrame(frame);
        if(s.Output) {
            output.Sync();
            var layer=Window.GetWindow(output.View);
            var layerHandle=new WindowInteropHelper(layer).Handle;
            assert((Desktop.GetWindowLong(layerHandle,-20)&0x08000020)==0x08000020,"click through");
            assert(output.View.Buttons.Count==MusicWidget.Controls,"media buttons");
            assert(output.View.PetAreas.Count==1,"overlay pet settings region");
            assert(output.Bar!=null && output.View.PetAreas[0].Top>=output.Bar.ActualHeight-1,"smart overlay spacing");
            var origin=output.View.PointToScreen(new Point());
            var corner=output.View.PointToScreen(new Point(output.View.ActualWidth,output.View.ActualHeight));
            var retained=output.Bar;
            var glassField=typeof(Output).GetField("wallpaper",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            var activeGlass=glassField.GetValue(output);
            assert(activeGlass!=null,"glass starts with output");
            s.HideContent=true;
            output.Sync();
            assert(output.View==null && output.Bar==retained && retained.IsVisible && retained.InputSurface.IsVisible,"hidden content preserves smart bar");
            assert(Object.ReferenceEquals(activeGlass,glassField.GetValue(output)),"bar only retains wallpaper");
            retained.Refresh(true);
            s.HideContent=false;
            output.Sync();
            assert(output.View!=null && output.Bar==retained,"restore content");
            s.HideContent=true;
            output.Sync();
            output.Close();
            assert(output.Bar==null && !retained.IsVisible && glassField.GetValue(output)==null,"bar-only cleanup");
            output.Sync();
            assert(output.View==null && output.Bar!=null && glassField.GetValue(output)!=null,"bar-only reconnect");
            s.HideContent=false;
            output.Close();
            assert(Math.Abs(origin.X-target.Bounds.Left)<2 && Math.Abs(origin.Y-target.Bounds.Top)<2,"layer origin "+origin);
            assert(Math.Abs(corner.X-target.Bounds.Right)<2 && Math.Abs(corner.Y-target.Bounds.Bottom)<2,"layer size "+corner);
        }
        s.WallpaperStrength=63;s.WallpaperFinish=1;
        var clone=new System.Xml.Serialization.XmlSerializer(typeof(Settings));
        using(var memory=new MemoryStream()) {
            clone.Serialize(memory,s);
            memory.Position=0;
            var saved=(Settings)clone.Deserialize(memory);
            assert(saved.Widgets[2]==5 && saved.WallpaperStrength==63 && saved.WallpaperFinish==1,"settings");
        }
        foreach(var screen in System.Windows.Forms.Screen.AllScreens)
            File.AppendAllText(file,screen.DeviceName+" primary="+screen.Primary+" secondaryBar="+Desktop.SecondaryBar(screen.DeviceName)+Environment.NewLine);
        File.AppendAllText(file,"PASS");
        Close();
    }
}
static class Program {
    [STAThread]
    public static int Main(string[] args) {
        if(args.Length==3 && args[0]=="cpu-sensors") return CpuAccess.Run(args[1],args[2]);
        if(args.Length>=2 && args[0]=="agent") return AgentFeed.Publish(args);
        bool test=args.Length>1 && args[0]=="test";
        try {
            Desktop.SetProcessDpiAwarenessContext(new IntPtr(-4));
            if(args.Length==4 && args[0]=="guard") {
                Desktop.Guard(Int32.Parse(args[1]),args[2],args[3]);
                return 0;
            }
            bool created;
            using(var mutex=new Mutex(true,test?"Vitra.Test":"Vitra.Controller",out created)) {
                if(!created) return 0;
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                Board.Config=test?new Settings():Settings.Load();
                Board.Config.Performance.Normalize();
                Board.Config.Bar.Normalize();
                var settings=Board.Config;
                settings.LightingProfiles=(settings.LightingProfiles??new LightingProfile[0]).Where(p=>p!=null).ToArray();
                if(settings.LightingProfiles.Length==0) settings.LightingProfiles=new[]{new LightingProfile()};
                settings.LightingIndex=Math.Max(0,Math.Min(settings.LightingProfiles.Length-1,settings.LightingIndex));
                foreach(var profile in settings.LightingProfiles) profile.Normalize();
                var main=new ControlCenter(test);
                if(test) { main.Verify(args[1]);return 0; }
                app.MainWindow=main;
                app.Exit+=(o,e)=>{main.ReleasePet();Desktop.Watch(null);};
                main.Show();
                if(args.Contains("tray")) main.Hide();
                app.Run();
            }
            return 0;
        } catch(Exception ex) {
            if(test) File.WriteAllText(args[1],ex.ToString());
            else if(!args.Contains("guard")) MessageBox.Show(ex.Message,"VITRA");
            return 1;
        } finally {CpuAccess.Stop();SmartBar.Agent.Dispose();Board.Music.CancelDecode();AudioAnalyzer.Shared.Dispose();HardwareMonitor.Shared.Dispose();Desktop.Watch(null);}
    }
}
