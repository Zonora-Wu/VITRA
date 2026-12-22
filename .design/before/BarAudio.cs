using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using NAudio.CoreAudioApi;

static class BarAudio {
    public sealed class Choice {
        public string Id,Name;
        public bool Current;
    }
    static DataFlow Flow(bool mic) {return mic?DataFlow.Capture:DataFlow.Render;}
    public static List<Choice> Devices(bool mic) {
        var choices=new List<Choice>();
        using(var devices=new MMDeviceEnumerator()) {
            var flow=Flow(mic);
            string current=null;
            if(devices.HasDefaultAudioEndpoint(flow,Role.Multimedia))
                using(var device=devices.GetDefaultAudioEndpoint(flow,Role.Multimedia)) current=device.ID;
            foreach(var device in devices.EnumerateAudioEndPoints(flow,DeviceState.Active))
                using(device) {
                    string id=device.ID;
                    choices.Add(new Choice{Id=id,Name=device.FriendlyName,Current=id==current});
                }
        }
        return choices;
    }
    public static int Change(bool mic,int steps,bool toggle,out bool muted) {
        using(var devices=new MMDeviceEnumerator())
        using(var device=devices.GetDefaultAudioEndpoint(Flow(mic),Role.Multimedia)) {
            var volume=device.AudioEndpointVolume;
            if(toggle) volume.Mute=!volume.Mute;
            else if(steps!=0) {
                double level=Math.Max(0,Math.Min(1,volume.MasterVolumeLevelScalar+.02*steps));
                volume.MasterVolumeLevelScalar=(float)level;
                if(!mic && steps>0 && volume.Mute) volume.Mute=false;
            }
            muted=volume.Mute;
            if(mic) SmartActions.MicMuted=muted;
            else {
                AudioAnalyzer.Shared.Muted=muted;
                AudioAnalyzer.Shared.Volume=volume.MasterVolumeLevelScalar;
            }
            return (int)Math.Round(volume.MasterVolumeLevelScalar*100);
        }
    }
    // Windows PolicyConfig is optional. Keep the native method order through slot 10.
    [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig {
        void GetMixFormat();void GetDeviceFormat();void ResetDeviceFormat();void SetDeviceFormat();
        void GetProcessingPeriod();void SetProcessingPeriod();void GetShareMode();void SetShareMode();
        void GetPropertyValue();void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id,Role role);
    }
    public static bool Select(bool mic,string id) {
        using(var devices=new MMDeviceEnumerator())
        using(var device=devices.GetDevice(id)) {
            if(device.DataFlow!=Flow(mic) || device.State!=DeviceState.Active) return false;
            object service=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")));
            try {
                var policy=(IPolicyConfig)service;
                foreach(var role in new[]{Role.Console,Role.Multimedia})
                    Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id,role));
            } finally {Marshal.ReleaseComObject(service);}
            using(var check=devices.GetDefaultAudioEndpoint(Flow(mic),Role.Multimedia)) return check.ID==id;
        }
    }
}

sealed partial class SmartBar {
    readonly Popup audioMenu=new Popup{AllowsTransparency=true,StaysOpen=false};
    readonly Popup levelPopup=new Popup{AllowsTransparency=true,IsHitTestVisible=false};
    double levelUntil;
    int outputDelta,inputDelta;
    static Border AudioPanel(UIElement content,double width) {
        return new Border{Width=width,Background=new SolidColorBrush(Color.FromArgb(245,24,24,27)),
            CornerRadius=new CornerRadius(7),Padding=new Thickness(10),Child=content};
    }
    void PlaceAudio(Popup popup,FrameworkElement icon,Border panel) {
        popup.PlacementTarget=this;
        popup.Placement=PlacementMode.Bottom;
        double x=icon.TranslatePoint(new Point(icon.ActualWidth/2,0),this).X;
        popup.HorizontalOffset=Math.Max(0,Math.Min(ActualWidth-panel.Width,x-panel.Width/2));
        popup.VerticalOffset=3;
        popup.Child=panel;
        popup.IsOpen=true;
    }
    void AudioWheel(FrameworkElement icon,bool mic,MouseWheelEventArgs e) {
        e.Handled=true;
        int delta=(mic?inputDelta:outputDelta)+e.Delta;
        if(mic) inputDelta=delta%120;else outputDelta=delta%120;
        if(delta/120==0) return;
        string caption;
        try {
            bool muted;
            int level=BarAudio.Change(mic,delta/120,false,out muted);
            caption=(mic?"麦克风  ":"音量  ")+level+"%"+(muted?"  ·  静音":"");
        } catch(Exception) {caption=mic?"输入设备不可用":"输出设备不可用";}
        levelUntil=Board.Now+1100;
        var text=Text(caption,200);
        text.HorizontalAlignment=HorizontalAlignment.Center;
        PlaceAudio(levelPopup,icon,AudioPanel(text,Math.Max(165,SizeUnit*8)));
    }
    void ShowDevices(FrameworkElement icon,bool mic) {
        CloseDetails();
        var body=new StackPanel();
        string heading=mic?"输入设备":"输出设备";
        var title=Text(heading,285);
        title.Margin=new Thickness(8,4,8,10);
        body.Children.Add(title);
        Action<string,Action> add=(label,action)=>{
            var item=Hit(Text(label,266),label,()=>{audioMenu.IsOpen=false;action();});
            item.Padding=new Thickness(6,8,6,8);
            item.MouseEnter+=(o,e)=>item.Background=new SolidColorBrush(Color.FromArgb(27,255,255,255));
            item.MouseLeave+=(o,e)=>item.Background=Brushes.Transparent;
            body.Children.Add(item);
        };
        try {
            var choices=BarAudio.Devices(mic);
            if(choices.Count==0) body.Children.Add(Text("未找到可用设备",265));
            foreach(var choice in choices) {
                var target=choice;
                add((target.Current?"●  ":"○  ")+target.Name,()=>{
                    if(target.Current) return;
                    try {
                        if(BarAudio.Select(mic,target.Id)) {Refresh(true);return;}
                    } catch(Exception) {}
                    Say("切换失败，请在声音设置中选择");
                    SmartActions.Open("ms-settings:sound");
                });
            }
            if(choices.Exists(c=>c.Current)) {
                bool muted;
                int level=BarAudio.Change(mic,0,false,out muted);
                add((muted?"取消静音":"静音")+"    "+level+"%",()=>{
                    try {bool state;BarAudio.Change(mic,0,true,out state);Refresh(true);}
                    catch(Exception) {Say("设备不可用");}
                });
            }
        } catch(Exception) {body.Children.Add(Text("无法读取设备",265));}
        add("Windows 声音设置  ↗",()=>SmartActions.Open("ms-settings:sound"));
        PlaceAudio(audioMenu,icon,AudioPanel(new ScrollViewer{Content=body,MaxHeight=340,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto},332));
    }
}
