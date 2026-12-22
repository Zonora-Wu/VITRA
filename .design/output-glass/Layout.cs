using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Linq;

public class Pose {
    public double Height=490,Distance=350,Gap=14,Tilt=0;
    public double Shift(double y,double panelHeight) {
        double angle=Tilt*Math.PI/180;
        double normal=Height*Math.Cos(angle)+Distance*Math.Sin(angle);
        double along=Distance*Math.Cos(angle)-Height*Math.Sin(angle);
        return Gap*(along/panelHeight+1-y)/(normal-Gap);
    }
}
public class Settings {
    public bool WallpaperGlass;
    public int WallpaperStrength=45;
    public int InterfaceColor,GlassTransparency=24;
    public bool UseGlass=true,TrayThemes=true,TrayLighting=true,TrayContent=true;
    public bool PetMouse=true,PetKeyboard=true;
    public int PetSleepMinutes=5;
    public string Target="",Accent="#87EB00";
    public bool Adapt=true,Output=false,HideContent=false,HideBar=true,Glow=true,Ripple=true,Fade=true,AutoStart=false;
    public int Theme=0,Mode=0,PoseIndex=0,WidgetFinish=2;
    public int WidgetStyleVersion;
    public int[] Widgets={1,4,5,3};
    public PerformanceSettings Performance=new PerformanceSettings();
    public CalendarSettings Dates=new CalendarSettings();
    public ClockSettings Time=new ClockSettings();
    public bool LightingEnabled=true;
    public bool KeyHighlight,PressAnimation;
    public int LightingIndex;
    public LightingProfile[] LightingProfiles={new LightingProfile()};
    public MusicSettings Music=new MusicSettings();
    public SmartSettings Bar=new SmartSettings();
    public double Brightness=.78,Duration=480,Scale=1,X,Y,Header=.26,PanelWidth=305;
    public double[] Dx=new double[84],Dy=new double[84];
    public Pose[] Poses={new Pose(),new Pose{Height=440,Distance=520},new Pose{Gap=0}};
    [XmlIgnore] public Pose Current { get { return Poses[PoseIndex]; } }
    static string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VITRA","settings.xml");
    public static Settings Load() {
        try {
            using(var stream=File.OpenRead(file)) {
                var settings=(Settings)new XmlSerializer(typeof(Settings)).Deserialize(stream);
                if(settings.WidgetStyleVersion==0) {
                    if(settings.WidgetFinish==0) settings.WidgetFinish=2;
                    if(settings.Time.FollowTheme && settings.Time.Opacity==.78) {
                        settings.Time.Opacity=0;
                        settings.Time.FollowTheme=false;
                        if(settings.Time.Foreground=="#F1F1F1") settings.Time.Foreground="#FFFFFF";
                        if(settings.Time.PixelColor=="#F1F1F1") settings.Time.PixelColor="#FFFFFF";
                    }
                    if(settings.Performance.FollowTheme && settings.Performance.Opacity==.78)
                        settings.Performance.Opacity=0;
                }
                return settings;
            }
        }
        catch(Exception) { return new Settings(); }
    }
    public void Save() {
        WidgetStyleVersion=1;
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        using(var stream=File.Create(file+".new")) new XmlSerializer(typeof(Settings)).Serialize(stream,this);
        if(File.Exists(file)) File.Replace(file+".new",file,null);
        else File.Move(file+".new",file);
    }
}

class Keycap {
    public double Width;
    public string Label;
    public double X,Y;
    public int Code;
    public bool Down;
    public static readonly List<Keycap> All=new List<Keycap>();
    static void Row(int row,string labels,string codes) {
        var names=labels.Split(' ');
        var values=codes.Split(' ');
        double x=0;
        for(int i=0;i<names.Length;i++) {
            var pair=names[i].Split(':');
            double width=pair.Length==2?Double.Parse(pair[1],System.Globalization.CultureInfo.InvariantCulture):1;
            All.Add(new Keycap { Label=pair[0],Width=width,X=x+width/2,Y=row+.5,Code=int.Parse(values[i]) });
            x+=width;
        }
        if(x!=16) throw new Exception("Invalid key row "+row);
    }
    static Keycap() {
        Row(0,"Esc F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 Prt Del Home","27 112 113 114 115 116 117 118 119 120 121 122 123 44 46 36");
        Row(1,"~ 1 2 3 4 5 6 7 8 9 0 - = Back:2 PgUp","192 49 50 51 52 53 54 55 56 57 48 189 187 8 33");
        Row(2,@"Tab:1.5 Q W E R T Y U I O P [ ] \:1.5 PgDn","9 81 87 69 82 84 89 85 73 79 80 219 221 220 34");
        Row(3,"Caps:1.75 A S D F G H J K L ; ' Enter:2.25 End","20 65 83 68 70 71 72 74 75 76 186 222 13 35");
        Row(4,"Shift:2.25 Z X C V B N M , . / Shift:1.75 ↑ Ins","160 90 88 67 86 66 78 77 188 190 191 161 38 45");
        Row(5,"Ctrl:1.25 Win:1.25 Alt:1.25 Space:6.25 Alt Fn Ctrl ← ↓ →","162 91 164 32 165 255 163 37 40 39");
    }
    public string Legend(bool shift,bool caps) {
        if(Code>=65 && Code<=90) return shift^caps?Label:Label.ToLowerInvariant();
        if(Code==192) return shift?"~":"\u0060";
        const string normal="1234567890-=[]\\;',./";
        const string upper="!@#$%^&*()_+{}|:\"<>?";
        int index=normal.IndexOf(Label,StringComparison.Ordinal);
        return shift && index>=0?upper[index].ToString():Label;
    }
    static readonly Dictionary<string,string> tools=new Dictionary<string,string> {
        {"V","move"},{"M","square-dashed"},{"C","crop"},{"B","paintbrush"},{"E","eraser"},
        {"T","type"},{"Z","zoom-in"},{"H","hand"},{"I","pipette"},{"U","square"},
        {"P","pen-tool"},{"G","paint-bucket"},{"R","rotate-cw"},{"L","lasso"},{"D","contrast"},
        {"X","arrow-left-right"},
    };
    static readonly Dictionary<string,string> ctrl=new Dictionary<string,string> {
        {"C","copy"},{"V","clipboard"},{"X","scissors"},{"Z","undo-2"},{"S","save"},
        {"N","file-plus"},{"O","folder-open"},{"P","printer"},{"A","square-dashed"},{"T","maximize"},
        {"D","x"},{"J","layers"},{"=","zoom-in"},{"-","zoom-out"},{"0","maximize"},
        {"W","x"},
    };
    static readonly Dictionary<string,string> ctrlShift=new Dictionary<string,string> {
        {"S","save-all"},{"Z","rotate-cw"},{"N","file-plus"},{"I","contrast"},{"C","copy"},
        {"V","clipboard"},
    };
    static readonly Dictionary<string,string> ctrlAlt=new Dictionary<string,string> {
        {"I","image"},{"C","crop"},{"Z","undo-2"},{"G","layers"},
    };
    static readonly Dictionary<string,string> shiftTools=new Dictionary<string,string> {
        {"B","paint-bucket"},{"E","eraser"},{"M","square-dashed"},{"L","lasso"},{"G","paint-bucket"},
        {"T","type"},
    };
    public string Icon(bool control,bool shift,bool alt) {
        if(control && shift && alt) return Label=="S"?"save-all":"";
        if(alt && !control) return !shift && Label=="Back"?"paint-bucket":"";
        var commands=control?(alt?ctrlAlt:(shift?ctrlShift:ctrl)):(shift?shiftTools:tools);
        string icon;
        return commands.TryGetValue(Label,out icon)?icon:"";
    }
}

