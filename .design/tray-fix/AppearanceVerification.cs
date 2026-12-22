using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class ControlCenter {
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
        ShowTray();
        trayPanel.UpdateLayout();
        CaptureUi(trayPanel,file+"quick");
        click(Elements<Button>(trayPanel).First(b=>Equals(b.Content,"Pixel")));
        assert(s.Theme==2,"tray theme change");
        trayPanel.UpdateLayout();
        click(Elements<Button>(trayPanel).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="屏幕灯效"));
        assert(s.LightingEnabled!=lighting,"tray light toggle");
        DismissTray();
        assert(trayPanel==null,"tray cleanup");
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
                assert(picker.IsDropDownOpen && picker.Items.Count==16,"lighting dropdown "+picker.IsLoaded+" "+picker.IsDropDownOpen+" "+picker.Items.Count);
                picker.IsDropDownOpen=false;
                var before=Lighting.Copy();
                for(int index=0;index<16;index++) {
                    var effects=Elements<ComboBox>(options).Last();
                    effects.SelectedIndex=index;
                    UpdateLayout();
                    OpenSheet("灯效参数",EffectOptions);
                    sheet.UpdateLayout();
                    assert((int)Lighting.Layers[0].Effect==index,"effect selection "+index);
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
