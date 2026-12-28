using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Pixels=System.Drawing;

partial class ControlCenter {
    static void RunTrayFrames(int ms) {
        var frame=new DispatcherFrame();
        var end=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
        end.Tick+=(o,e)=>{end.Stop();frame.Continue=false;};
        end.Start();
        Dispatcher.PushFrame(frame);
    }
    static System.Collections.Generic.IEnumerable<T> Elements<T>(DependencyObject parent) where T:DependencyObject {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++) {
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is T) yield return (T)child;
            foreach(var nested in Elements<T>(child)) yield return nested;
        }
    }
    void VerifyAppearance(Action<bool,string> assert,string file) {
        int originalMode=s.Mode,originalColor=s.InterfaceColor,originalTheme=s.Theme;
        double width=Width,height=Height;
        bool lighting=s.LightingEnabled;
        string target=s.Target;
        Action<Button> click=button=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Navigate(0);
        OpenSheet("显示与应用",DisplaySettings);
        sheet.UpdateLayout();
        var legacyControls=new SmartSettings{Controls=new[]{"麦克风","静音","音量","静音"}};
        legacyControls.Normalize();
        assert(legacyControls.Controls.SequenceEqual(new[]{"麦克风","音量"}),"legacy mute removal");
        foreach(var finish in new[]{"烟晶","均匀磨砂","清透"}) {
            click(Elements<Button>(sheetBody).First(b=>Equals(b.Content,finish)));
            sheet.UpdateLayout();
            assert(s.WallpaperFinish==Array.IndexOf(new[]{"清透","烟晶","均匀磨砂"},finish),"wallpaper finish");
        }
        var strength=Elements<Slider>(sheetBody).Single();
        strength.Value=100;
        assert(s.WallpaperStrength==100 && strength.IsSnapToTickEnabled,"wallpaper glass slider");
        strength.Value=0;
        assert(s.WallpaperStrength==0,"wallpaper clear");
        s.WallpaperStrength=45;
        CloseSheet();
        OpenSheet("偏好设置",Preferences);
        sheet.UpdateLayout();
        click(Elements<Button>(sheetBody).First(b=>Equals(b.Content,"白天")));
        assert(s.Mode==1 && !night && sheet!=null,"appearance switch");
        sheet.UpdateLayout();
        click(Elements<Button>(sheetBody).First(b=>Equals(b.Content,"紫色")));
        sheet.UpdateLayout();
        assert(s.InterfaceColor==1,"accent switch");
        CaptureUi(sheet,file+"preferences");
        CloseSheet();
        var screen=Output.Screens().FirstOrDefault();
        if(screen!=null) s.Target=screen.DeviceName;
        s.Output=true;
        Navigate(0);UpdateLayout();
        CaptureUi(this,file+"light");
        // Exercise the actual HWND on a synthetic offscreen desktop, including first show and growth.
        var work=new Pixels.Rectangle(-12000,-12000,1920,1040);
        var anchor=new Pixels.Point(work.Right-4,work.Bottom+24);
        foreach(int dpi in new[]{96,120,144,192}) {
            int w=324*dpi/96,h=350*dpi/96;
            foreach(int x in new[]{work.Left,work.Right-4})
                foreach(int y in new[]{work.Top-20,work.Bottom+24}) {
                    var at=TrayOrigin(new Pixels.Point(x,y),work,w,h);
                    assert(work.Contains(new Pixels.Rectangle(at.X,at.Y,w,h)),"tray edges "+dpi);
                    assert(y<work.Top?at.Y>y:at.Y+h<y,"tray direction "+dpi);
                }
        }
        ShowTrayAt(anchor,work);
        var handle=new System.Windows.Interop.WindowInteropHelper(trayPanel).Handle;
        var first=Desktop.WindowBounds(handle);
        var surface=(Border)trayPanel.Content;
        if(SystemParameters.ClientAreaAnimation)
            assert(surface.RenderTransformOrigin.Y==1 && surface.HasAnimatedProperties,"tray opens from bottom");
        Action checkTray=()=>{
            Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            var rect=Desktop.WindowBounds(handle);
            assert(rect.Width>0 && rect.Height>0 && work.Contains(rect) && rect.Bottom==work.Bottom-TrayInset,
                "tray outside work area "+rect);
        };
        checkTray();
        RunTrayFrames(280);
        assert(first==Desktop.WindowBounds(handle),"tray stationary throughout reveal");
        assert(surface.Opacity==1 && surface.RenderTransform.Value.IsIdentity,"tray reveal settled");
        CaptureUi(trayPanel,file+"quick");
        click(Elements<Button>(trayPanel).First(b=>Equals(b.Content,"Pixel")));
        assert(s.Theme==2,"tray theme change");
        trayPanel.UpdateLayout();
        click(Elements<Button>(trayPanel).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="屏幕灯效"));
        assert(s.LightingEnabled!=lighting,"tray light toggle");
        checkTray();
        int fullHeight=Desktop.WindowBounds(handle).Height;
        s.TrayThemes=false;UpdateTray();checkTray();
        assert(Desktop.WindowBounds(handle).Height<fullHeight,"tray shrink");
        s.TrayThemes=true;UpdateTray();checkTray();
        assert(Desktop.WindowBounds(handle).Height==fullHeight,"tray grow");
        trayPanel.Closing+=(sender,args)=>assert(trayPanel==null,"detach before deactivation");
        HideTray(trayPanel);
        RunTrayFrames(180);
        assert(trayPanel==null,"tray cleanup");
        ShowTrayAt(new Pixels.Point(work.Left+10,work.Top-12),work);
        if(SystemParameters.ClientAreaAnimation)
            assert(((Border)trayPanel.Content).RenderTransformOrigin.Y==0,"top tray opens downward");
        var previous=trayPanel;
        HideTray(previous);
        ShowTrayAt(anchor,work);
        handle=new System.Windows.Interop.WindowInteropHelper(trayPanel).Handle;
        RunTrayFrames(240);
        assert(trayPanel!=null && trayPanel.IsVisible && !previous.IsVisible,"rapid tray reopen");
        checkTray();
        DismissTray();
        work.Height=236;
        ShowTrayAt(new Pixels.Point(work.Right-4,work.Bottom+20),work);
        handle=new System.Windows.Interop.WindowInteropHelper(trayPanel).Handle;
        checkTray();
        var scroll=Elements<ScrollViewer>(trayPanel).First();
        scroll.ScrollToEnd();
        checkTray();
        assert(scroll.ScrollableHeight>0 && scroll.VerticalOffset==scroll.ScrollableHeight,"tray scroll to exit");
        DismissTray();
        s.TrayThemes=false;
        var simple=TrayContents();
        simple.Measure(new Size(324,double.PositiveInfinity));
        simple.Arrange(new Rect(0,0,324,simple.DesiredSize.Height));
        assert(!Elements<Button>(simple).Any(b=>Equals(b.Content,"Pixel")),"tray customization");
        var serializer=new System.Xml.Serialization.XmlSerializer(typeof(Settings));
        using(var data=new System.IO.MemoryStream()) {
            serializer.Serialize(data,s);
            data.Position=0;
            var read=(Settings)serializer.Deserialize(data);
            assert(!read.TrayThemes && read.InterfaceColor==1 && read.Mode==1 && read.GlassTransparency==s.GlassTransparency,"appearance persistence");
        }
        using(var legacy=new System.IO.StringReader("<Settings><Mode>2</Mode><Theme>1</Theme></Settings>")) {
            var read=(Settings)serializer.Deserialize(legacy);
            assert(read.Mode==2 && read.Theme==1 && read.TrayLighting && read.TrayThemes && read.UseGlass,"legacy settings");
        }
        s.TrayThemes=true;s.Output=false;s.Target=target;s.LightingEnabled=lighting;s.Theme=originalTheme;
        Width=MinWidth;Height=MinHeight;
        for(int i=0;i<sections.Length;i++) {
            Navigate(i);UpdateLayout();
            CaptureUi(this,file+"compact"+i);
            if(i==2) {
                var picker=Elements<ComboBox>(options).Last();
                Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                picker.IsDropDownOpen=true;
                picker.UpdateLayout();
                Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                assert(picker.IsDropDownOpen && picker.Items.Count==LightingEngine.Titles.Length,"lighting dropdown "+picker.IsLoaded+" "+picker.IsDropDownOpen+" "+picker.Items.Count);
                picker.IsDropDownOpen=false;
                var before=Lighting.Copy();
                for(int index=0;index<LightingEngine.Titles.Length;index++) {
                    var effects=Elements<ComboBox>(options).Last();
                    effects.SelectedIndex=index;
                    UpdateLayout();
                    OpenSheet("灯效参数",EffectOptions);
                    sheet.UpdateLayout();
                    assert((int)Lighting.Layers[0].Effect==index+LightingEngine.Offset,"effect selection "+index);
                      if(index+LightingEngine.Offset==(int)LightingEffect.Water) {
                          var fadeControl=Elements<Slider>(sheetBody).Single(b=>
                              System.Windows.Automation.AutomationProperties.GetName(b)=="淡出强度");
                          assert(fadeControl.Value==50,"default wave fade");
                          fadeControl.Value=73;
                          assert(Lighting.Layers[0].WaterFade==73,"wave fade slider");
                          bool originalCoverage=Lighting.WaterFullScreen;
                          for(int pass=0;pass<2;pass++) {
                              var coverage=Elements<Button>(sheetBody).Single(b=>
                                  System.Windows.Automation.AutomationProperties.GetName(b)=="覆盖整个副屏");
                              click(coverage);
                              sheet.UpdateLayout();
                              assert(Lighting.WaterFullScreen==(pass==0?!originalCoverage:originalCoverage),"wave coverage toggle");
                          }
                      }
                    foreach(var slider in Elements<Slider>(sheetBody)) {
                        assert(slider.Value%1==0 && slider.Minimum%1==0 && slider.Maximum%1==0,"integer effect limits "+index);
                        slider.Value=slider.Maximum;
                        slider.Value=slider.Minimum;
                    }
                    CloseSheet();
                }
                s.LightingProfiles[s.LightingIndex]=before;
                lightingUndo.Clear();lightingRedo.Clear();LightingEdited();
            }
        }
        Width=width;Height=height;
        s.Mode=originalMode;s.InterfaceColor=originalColor;
        DrawUI();UpdateLayout();
    }
}
