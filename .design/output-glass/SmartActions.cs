using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Management;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using Forms=System.Windows.Forms;
using NAudio.CoreAudioApi;
using Windows.Devices.Enumeration;

sealed class BarCommand {
    public string Title,Icon,Keys;
    public BarCommand(string title,string icon,string keys) {Title=title;Icon=icon;Keys=keys;}
}
static class SmartActions {
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr handle,out int pid);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr window,int mode);
    [DllImport("user32")] static extern bool LockWorkStation();
    public static string Current="desktop";
    public static int AppRevision;
    public static volatile int Brightness=-1;
    public static bool MicMuted;
    static volatile string network="";
    static volatile string bluetooth="";
    static volatile bool checking;
    static double nextUpdate;
    static readonly Dictionary<string,BitmapSource> icons=new Dictionary<string,BitmapSource>();
    static HashSet<string> running=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly BarCommand[] editing={
        new BarCommand("撤销","undo-2","^z"),new BarCommand("重做","rotate-cw","^+z"),
        new BarCommand("保存","save","^s"),new BarCommand("新建","file-plus","^n")
    };
    static readonly BarCommand[] browser={
        new BarCommand("后退","arrow-left","%{LEFT}"),new BarCommand("前进","arrow-right","%{RIGHT}"),
        new BarCommand("刷新","rotate-cw","^r"),new BarCommand("新标签页","plus","^t")
    };
    static string Foreground() {
        int pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);
        try {using(var p=Process.GetProcessById(pid)) return p.ProcessName.ToLowerInvariant();}
        catch(Exception) {return "desktop";}
    }
    public static void Update(double now) {
        if(Board.Config.Bar.Has(BarModule.Shortcuts)) Current=Foreground();
        if(now<nextUpdate || checking) return;
        nextUpdate=now+8000;
        bool devices=Board.Config.Bar.Has(BarModule.Devices);
        bool system=Board.Config.Bar.Has(BarModule.System);
        bool launcher=Board.Config.Bar.Has(BarModule.Launcher);
        if(!devices && !system && !launcher) return;
        checking=true;
        ThreadPool.QueueUserWorkItem(_=>{
            try {
                if(launcher) UpdateApps();
                if(devices) UpdateDevices();
                if(system) {
                    if(Board.Config.Bar.Controls.Contains("亮度")) ReadBrightness();
                    if(Board.Config.Bar.Controls.Contains("麦克风")) Microphone(false);
                }
            } catch(Exception error) {Debug.WriteLine(error.Message);}
            finally {checking=false;}
        });
    }
    static void UpdateApps() {
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var process in Process.GetProcesses()) using(process) {
                    try {names.Add(process.ProcessName);} catch(InvalidOperationException) {}
                }
                if(!running.SetEquals(names)) {running=names;Interlocked.Increment(ref AppRevision);}
    }
    static void UpdateDevices() {
                var adapters=System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();
                network=adapters.Any(n=>n.OperationalStatus==System.Net.NetworkInformation.OperationalStatus.Up &&
                    n.NetworkInterfaceType==System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211)?"Wi-Fi":
                    adapters.Any(n=>n.OperationalStatus==System.Net.NetworkInformation.OperationalStatus.Up &&
                    n.NetworkInterfaceType==System.Net.NetworkInformation.NetworkInterfaceType.Ethernet)?"以太网":"离线";
        ReadBluetooth();
    }
    static bool readingBluetooth;
    static async void ReadBluetooth() {
        if(readingBluetooth) return;
        readingBluetooth=true;
        try {
            const string battery="{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
            var list=await Player.Resolve(DeviceInformation.FindAllAsync("System.Devices.Present:=System.StructuredQueryType.Boolean#True",new[]{battery,"System.Devices.Connected"},DeviceInformationKind.Device));
            var items=new List<string>();
            foreach(var item in list) {
                object value;
                if(item.Properties.TryGetValue("System.Devices.Connected",out value) && Equals(value,false)) continue;
                if(item.Properties.TryGetValue(battery,out value) && value!=null && Convert.ToDouble(value)<=100)
                    items.Add(item.Name+" "+value+"%");
            }
            bluetooth=String.Join("   ",items.Distinct());
        } catch(Exception) {bluetooth="";}
        finally {readingBluetooth=false;}
    }
    static void ReadBrightness() {
                try {
                    using(var q=new ManagementObjectSearcher(@"root\WMI","SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=true"))
                    using(var rows=q.Get()) foreach(ManagementObject item in rows) using(item) Brightness=Convert.ToInt32(item["CurrentBrightness"]);
                } catch(Exception) {Brightness=-1;}
    }
    static bool Microphone(bool toggle) {
        try {
            using(var enumerator=new MMDeviceEnumerator())
            using(var device=enumerator.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Multimedia)) {
                var endpoint=device.AudioEndpointVolume;
                if(toggle) endpoint.Mute=!endpoint.Mute;
                MicMuted=endpoint.Mute;
                return true;
            }
        } catch(Exception) {return false;}
    }
    static int requested=-1,writing;
    public static void SetBrightness(int value) {
        Interlocked.Exchange(ref requested,Math.Max(0,Math.Min(100,value)));
        if(Interlocked.Exchange(ref writing,1)!=0) return;
        ThreadPool.QueueUserWorkItem(_=>{
            try {
                int level;
                while((level=Interlocked.Exchange(ref requested,-1))>=0) {
                    using(var q=new ManagementObjectSearcher(@"root\WMI","SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=true"))
                    using(var rows=q.Get()) foreach(ManagementObject item in rows) using(item)
                        item.InvokeMethod("WmiSetBrightness",new object[]{0u,(byte)level});
                    Brightness=level;
                }
            } catch(Exception) {Brightness=-1;}
            finally {Interlocked.Exchange(ref writing,0);if(requested>=0) SetBrightness(requested);}
        });
    }
    public static string DeviceText() {
        var data=HardwareMonitor.Shared.History.Latest;
        var parts=new List<string>{network};
        if(!double.IsNaN(data["BAT"])) parts.Add(data["BAT"].ToString("0")+"%");
        if(!double.IsNaN(data["RX"])) parts.Add("↓"+data["RX"].ToString("0.0")+"  ↑"+data["TX"].ToString("0.0")+" MB/s");
        if(bluetooth!="") parts.Add(bluetooth);
        return String.Join("   ",parts);
    }
    public static bool Running(string path) {return running.Contains(Path.GetFileNameWithoutExtension(path));}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct ShellFileInfo {
        public IntPtr Icon;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string Type;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path,uint attributes,out ShellFileInfo info,uint size,uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

    static BitmapSource ShellIcon(string path) {
        string file=Environment.ExpandEnvironmentVariables(path);
        if(!Path.IsPathRooted(file)) {
            string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var dirs=new[]{Environment.SystemDirectory,windows,AppDomain.CurrentDomain.BaseDirectory}
                .Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator));
            file=dirs.Select(dir=>Path.Combine(dir.Trim('"'),file)).FirstOrDefault(File.Exists);
        }
        if(String.IsNullOrEmpty(file)) return null;
        ShellFileInfo info;
        const uint iconFlag=0x100;
        if(SHGetFileInfo(file,0,out info,(uint)Marshal.SizeOf(typeof(ShellFileInfo)),iconFlag)==IntPtr.Zero ||
            info.Icon==IntPtr.Zero) return null;
        try {
            var image=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(info.Icon,Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        } finally {DestroyIcon(info.Icon);}
    }
    public static FrameworkElement AppIcon(string path,double size) {
        BitmapSource source;
        if(!icons.TryGetValue(path,out source)) {
            try {source=ShellIcon(path);}
            catch(Exception) {source=null;}
            if(icons.Count>=80) icons.Clear();
            icons[path]=source;
        }
        if(source!=null) return new Image{Width=size,Height=size,Source=source,Stretch=Stretch.Uniform};
        string name=Path.GetFileName(path).ToLowerInvariant();
        string fallback=name=="calc.exe"?"calculator":name=="notepad.exe"?"pen-tool":"folder-open";
        return MorphIcons.View(fallback,Brushes.White,size);
    }
    public static bool Open(string path) {
        try {Process.Start(new ProcessStartInfo(path){UseShellExecute=true});return true;}
        catch(Exception) {return false;}
    }
    public static bool OpenAgent(AgentTurn turn) {
        if(turn==null || turn.ProcessId<=0) return false;
        try {
            using(var p=Process.GetProcessById(turn.ProcessId)) {
                if(p.ProcessName!=turn.Host) return false;
                var h=p.MainWindowHandle;
                if(h!=IntPtr.Zero) {ShowWindowAsync(h,9);SetForegroundWindow(h);return true;}
            }
        } catch(ArgumentException) {} catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
        return turn.Name=="Codex" && Open("codex://");
    }
    public static void OpenPlayer() {
        string app=Board.Music.Source;
        if(String.IsNullOrEmpty(app)) return;
        foreach(var p in Process.GetProcesses()) using(p) {
            try {
                if(p.MainWindowHandle!=IntPtr.Zero && app.IndexOf(p.ProcessName,StringComparison.OrdinalIgnoreCase)>=0) {
                    ShowWindowAsync(p.MainWindowHandle,9);SetForegroundWindow(p.MainWindowHandle);return;
                }
            } catch(InvalidOperationException) {}
        }
        if(app.Contains("!")) Open(@"shell:AppsFolder\"+app);
    }
    public static string ControlIcon(string name) {
        switch(name) {
            case "音量":return "volume-2";
            case "静音":return "volume-x";
            case "亮度":return "sun";
            case "麦克风":return MicMuted?"mic-off":"mic";
            case "截图":return "crop";
            case "锁屏":return "lock";
            case "副屏显示":return "layers";
            default:return "sliders-horizontal";
        }
    }
    public static bool Control(string name) {
        switch(name) {
            case "静音":return AudioAnalyzer.Shared.SetVolume(0,true);
            case "麦克风":return Microphone(true);
            case "截图":return Open("ms-screenclip:");
            case "锁屏":return LockWorkStation();
            case "快捷设置":return MediaKeys.WinShortcut(0x41);
        }
        return false;
    }
    public static IEnumerable<BarCommand> Commands() {
        var commands=new List<BarCommand>();
        switch(Current) {
            case "chrome":case "msedge":case "firefox":case "brave":commands.AddRange(browser);break;
            case "photoshop":
                commands.AddRange(editing);commands.Add(new BarCommand("导出","image","^%+w"));break;
            case "code":
                commands.Add(new BarCommand("终端","sliders-horizontal","^"+(char)96));
                commands.Add(new BarCommand("搜索","zoom-in","^+f"));
                commands.Add(new BarCommand("运行","play","{F5}"));
                commands.Add(new BarCommand("格式化","layers","%+f"));break;
            case "explorer":
                commands.Add(browser[0]);commands.Add(new BarCommand("上一级","arrow-up","%{UP}"));
                commands.Add(new BarCommand("新建文件夹","folder-open","^+n"));break;
            default:
                commands.Add(new BarCommand("桌面","square","desktop"));
                commands.Add(new BarCommand("任务视图","layers","tasks"));
                commands.Add(new BarCommand("截图","crop","capture"));break;
        }
        foreach(var custom in Board.Config.Bar.CustomActions) {
            string[] fields=custom.Split('|');
            if(fields.Length==3 && fields[0]==Current) commands.Insert(0,new BarCommand(fields[1],"plus",fields[2]));
        }
        return commands;
    }
    public static bool Invoke(BarCommand action) {
        if(Current!=Foreground()) return false;
        switch(action.Keys) {
            case "desktop":return MediaKeys.WinShortcut(0x44);
            case "tasks":return MediaKeys.WinShortcut(9);
            case "capture":return Open("ms-screenclip:");
        }
        try {Forms.SendKeys.SendWait(action.Keys);return true;}
        catch(Exception) {return false;}
    }
}
