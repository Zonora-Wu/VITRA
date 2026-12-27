using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Runtime.Serialization.Json;
using System.IO;

public enum LightingEffect { Static,Breathing,Rainbow,Flow,Ripple,Meteor,Starlight,Rain,Fire,Aurora,Reactive,Crossfire,Heatmap,Spectrum,Matrix,Custom,Water }
public enum LightingBlend { Normal,Add,Screen,Multiply }
public class KeyPaint {
    public int Key;
    public string Color="#FFFFFF";
    public double Brightness=1;
    string cached;
    Color parsed;
    internal Color Resolve() {
        if(cached==null || cached!=Color) {parsed=LightingEngine.Parse(Color);cached=Color;}
        return parsed;
    }
}
public class LightingLayer {
    public LightingEffect Effect=LightingEffect.Static;
    public LightingBlend Blend;
    public bool Enabled=true,Alternate;
    public double Opacity=1,Brightness=.8,Speed=1,Width=2,Trail=3,Fade=1,Frequency=1,Density=.35,
        Saturation=1,Minimum=.05,Maximum=1,Radius=14,Sensitivity=1,Smooth=.55,OriginX=.5,OriginY=.5;
    public int Direction,Mode,Palette,WaterColor,WaterFade=50;
    public void WaterDefaults() {
        Brightness=.65;Speed=1;Mode=1;WaterColor=0;WaterFade=50;
        Colors="#E5F7FF,#6ADAFF,#AC8DFF,#F7A4CE";
    }
    public string Region="",Colors="#87EB00,#54D6FF,#B870FF",Background="#000000";
    public int[] Mask=new int[0];
    public KeyPaint[] Keys=new KeyPaint[0];
    internal string CachedColors;
    internal Color[] CachedPalette;
    // Rebuild the scratch tables in linear time, including in-place editor changes.
    readonly bool[] selected=new bool[128];
    readonly KeyPaint[] paintByKey=new KeyPaint[128];
    internal void Prepare() {
        if(Mask.Length>0) {
            Array.Clear(selected,0,selected.Length);
            foreach(int key in Mask) if((uint)key<128) selected[key]=true;
        }
        if(Keys.Length>0 && (Effect==LightingEffect.Static || Effect==LightingEffect.Custom)) {
            Array.Clear(paintByKey,0,paintByKey.Length);
            for(int i=Keys.Length-1;i>=0;i--) if((uint)Keys[i].Key<128) paintByKey[Keys[i].Key]=Keys[i];
        }
    }
    internal bool Includes(int id) {return Mask.Length==0 || selected[id];}
    internal KeyPaint PaintAt(int id) {return Keys.Length==0?null:paintByKey[id];}
    internal Color[] GetPalette() {
        if(CachedPalette==null || CachedColors!=Colors) {
            CachedColors=Colors;
            CachedPalette=(Colors??"").Split(',').Take(12).Select(LightingEngine.Parse).ToArray();
        }
        return CachedPalette;
    }
}
public class LightingProfile {
    internal bool NeedsAudio {
        get {
            foreach(var layer in Layers) if(layer.Enabled && layer.Effect==LightingEffect.Spectrum) return true;
            return false;
        }
    }
    public int Interaction;
    public bool WaterFullScreen;
    public double Persistence=.62;
    public string Name="默认";
    public int Layout=2;
    public LightingLayer[] Layers={new LightingLayer()};
    public bool Background;
    public void Normalize() {
        Interaction=Math.Max(0,Math.Min(3,Interaction));
        Persistence=Limit(Persistence,.15,2);
        Layout=Math.Max(0,Math.Min(5,Layout));
        Layers=(Layers??new LightingLayer[0]).Where(l=>l!=null && Enum.IsDefined(typeof(LightingEffect),l.Effect)).Take(16).ToArray();
        if(Layers.Length==0) Layers=new[]{new LightingLayer()};
        foreach(var l in Layers) {
            l.WaterFade=Math.Max(0,Math.Min(100,l.WaterFade));
            l.WaterColor=Math.Max(0,Math.Min(5,l.WaterColor));
            l.Keys=(l.Keys??new KeyPaint[0]).Where(k=>k!=null && k.Key>=0 && k.Key<128).Take(128).ToArray();
            l.Mask=(l.Mask??new int[0]).Where(i=>i>=0 && i<128).Distinct().Take(128).ToArray();
            l.Colors=String.IsNullOrWhiteSpace(l.Colors)?"#87EB00":l.Colors;
            l.Background=String.IsNullOrWhiteSpace(l.Background)?"#000000":l.Background;
            l.Speed=Limit(l.Speed,.05,10);l.Width=Limit(l.Width,.1,10);l.Trail=Limit(l.Trail,.1,20);
            l.Fade=Limit(l.Fade,.08,20);l.Frequency=Limit(l.Frequency,.05,10);l.Radius=Limit(l.Radius,.5,40);
            l.Brightness=Limit(l.Brightness,0,1);l.Opacity=Limit(l.Opacity,0,1);l.Density=Limit(l.Density,.01,1);
            l.Minimum=Limit(l.Minimum,0,1);l.Maximum=Limit(l.Maximum,l.Minimum,1);
            l.Saturation=Limit(l.Saturation,0,1);l.Sensitivity=Limit(l.Sensitivity,.1,4);l.Smooth=Limit(l.Smooth,0,.98);
            l.OriginX=Limit(l.OriginX,0,1);l.OriginY=Limit(l.OriginY,0,1);
            l.Mode=Math.Max(0,Math.Min(3,l.Mode));l.Direction=Math.Max(0,Math.Min(3,l.Direction));l.Palette=Math.Max(0,Math.Min(3,l.Palette));
        }
    }
    static double Limit(double value,double min,double max) {
        return double.IsNaN(value)?min:Math.Max(min,Math.Min(max,value));
    }
    public static LightingProfile Read(string path) {
        using(var file=File.OpenRead(path)) {
            if(file.Length>1024*1024) throw new InvalidDataException("配置文件过大");
            var p=(LightingProfile)new DataContractJsonSerializer(typeof(LightingProfile)).ReadObject(file);
            p.Normalize();return p;
        }
    }
    public void Write(string path) {
        using(var file=File.Create(path)) new DataContractJsonSerializer(typeof(LightingProfile)).WriteObject(file,this);
    }
    public LightingProfile Copy() {
        var serializer=new System.Xml.Serialization.XmlSerializer(typeof(LightingProfile));
        using(var data=new MemoryStream()) {
            serializer.Serialize(data,this);data.Position=0;
            return (LightingProfile)serializer.Deserialize(data);
        }
    }
}

sealed class LightingEngine {
    public static readonly LightingEngine Shared=new LightingEngine();
    public static readonly string[] Titles={"常亮","呼吸","彩虹波浪","流光","涟漪","流星","繁星","雨滴","火焰","极光","单键响应","激光十字","按键热力图","音乐频谱","矩阵代码雨","单键自定义","水波纹"};
    public readonly Color[] Colors=new Color[128];
    readonly bool[] down=new bool[128],illuminated=new bool[128];
    readonly double[] press=new double[128],release=new double[128],heat=new double[128],count=new double[128];
    readonly double[] bands=new double[32],peaks=new double[32];
    readonly Queue<LightEvent> triggers=new Queue<LightEvent>();
    KeyboardLayout layout;
    double time,dt;
    internal double FrameTime {get{return time;}}
    internal readonly WaterHistory Waves=new WaterHistory();
    LightingProfile waterProfile;
    public void ResetWater(){Waves.Clear();waterProfile=null;}
    struct LightEvent {
        public Point Point;
        public double Time;
        public LightEvent(Point point,double time) {Point=point;Time=time;}
    }
    public void ClearHeat() {Array.Clear(heat,0,heat.Length);Array.Clear(count,0,count.Length);}
    public static Color Parse(string text) {
        if(text==null || text.Length>16) return System.Windows.Media.Colors.Black;
        try {return (Color)ColorConverter.ConvertFromString(text);}
        catch(FormatException) {return System.Windows.Media.Colors.Black;}
        catch(NotSupportedException) {return System.Windows.Media.Colors.Black;}
    }
    double lastInput=-10000;
    public bool Animate(LightingProfile profile,double now) {
        if(profile.Interaction>0 && now-lastInput<profile.Persistence+.1) return true;
        foreach(var layer in profile.Layers) {
            if(!layer.Enabled) continue;
            switch(layer.Effect) {
                case LightingEffect.Static:
                    if(layer.Palette==1 || layer.Palette==3) return true;
                    break;
                case LightingEffect.Custom:break;
                case LightingEffect.Water:
                    if(Waves.Count>0 && WaterHistory.Age(layer,now-Waves.At(Waves.Count-1).Time)<1) return true;
                    break;
                case LightingEffect.Reactive:
                    if(now-lastInput<layer.Fade+.1) return true;
                    break;
                case LightingEffect.Crossfire:
                    if(now-lastInput<layer.Fade+layer.Radius/(layer.Speed*9)+.1) return true;
                    break;
                case LightingEffect.Ripple:
                    if(layer.Mode!=1 || now-lastInput<layer.Radius/(layer.Speed*6)+.1) return true;
                    break;
                case LightingEffect.Heatmap:
                    if(layer.Mode!=1 && now-lastInput<layer.Fade*10) return true;
                    break;
                default:return true;
            }
        }
        return false;
    }
    public void CaptureInput(LightingProfile profile,double now) {
        var next=KeyboardLayout.All[profile.Layout];
        bool water=WaterHistory.Enabled(profile);
        if(!water || next!=layout || profile!=waterProfile) Waves.Clear();
        waterProfile=profile;
        Waves.Trim(now);
        if(next!=layout) {
            layout=next;triggers.Clear();ClearHeat();
            for(int i=0;i<128;i++) {press[i]=release[i]=-10000;down[i]=false;}
        }
        foreach(var key in layout.Keys) {
            int id=key.Physical;
            bool held=key.Virtual!=0 && Desktop.HeldPhysical(key.Virtual);
            if(held==down[id]) continue;
            lastInput=now;
            if(held) {
                if(water) Waves.Add(id,now);
                press[id]=now;count[id]++;heat[id]++;
                if(triggers.Count==64) triggers.Dequeue();
                triggers.Enqueue(new LightEvent(key.Center,now));
            }
            else release[id]=now;
            down[id]=held;
        }
    }
    public void Render(LightingProfile profile,double now,double elapsed) {
        CaptureInput(profile,now);
        time=now;dt=Math.Min(.2,Math.Max(0,elapsed));
        var block=profile.NeedsAudio?AudioAnalyzer.Shared.RecentBlock:null;
        for(int i=0;i<bands.Length;i++) bands[i]=block==null?0:block.Level(i,bands.Length,1);
        while(triggers.Count>0 && time-triggers.Peek().Time>30) triggers.Dequeue();
        double decay=Math.Exp(-dt/12);
        foreach(var key in layout.Keys) {
            int id=key.Physical;
            heat[id]*=decay;
            Intensity[id]=0;
            illuminated[id]=false;
            Colors[id]=System.Windows.Media.Colors.Black;
        }
        foreach(var p in profile.Layers) {
            if(!p.Enabled || p.Effect==LightingEffect.Water) continue;
            p.Prepare();
            if(p.Effect==LightingEffect.Spectrum) UpdateSpectrum(p.Smooth);
            var palette=p.GetPalette();
            Color background=Parse(p.Background);
            foreach(var key in layout.Keys) {
                int id=key.Physical;
                if((!String.IsNullOrEmpty(p.Region) && key.Zone!=p.Region) || !p.Includes(id)) continue;
                illuminated[id]|=p.Opacity>0 && p.Brightness>0;
                Color color=Evaluate(p,key,palette,background);
                var scaled=Mix(System.Windows.Media.Colors.Black,color,p.Brightness);
                Colors[id]=p.Blend==LightingBlend.Normal && p.Opacity==1?scaled:Blend(Colors[id],scaled,p.Blend,p.Opacity);
            }
        }
        if(profile.Interaction>0) Respond(profile);
    }
    void Respond(LightingProfile profile) {
        foreach(var key in layout.Keys) {
            int id=key.Physical;
            if(!illuminated[id]) continue;
            double strength=down[id]?1:Ease(1-(time-release[id])/profile.Persistence);
            if(profile.Interaction>=2 && strength<1) {
                foreach(var hit in triggers) {
                    double age=(time-hit.Time)/profile.Persistence;
                    if(age>=1) continue;
                    var delta=key.Center-hit.Point;
                    double distance=profile.Interaction==2?delta.Length:Math.Abs(delta.X)+Math.Abs(delta.Y)*3;
                    double front=age*(profile.Interaction==2?4.2:8);
                    double halo=Ease(1-Math.Abs(distance-front)/1.6)*Ease(1-age);
                    strength=Math.Max(strength,halo*.72);
                }
            }
            if(strength>0) {
                Color baseColor=Colors[id];
                if(baseColor.R+baseColor.G+baseColor.B==0) baseColor=Color.FromRgb(135,235,0);
                Colors[id]=Mix(Colors[id],Mix(baseColor,System.Windows.Media.Colors.White,.44),strength);
            }
            Intensity[id]=strength;
        }
    }
    public readonly double[] Intensity=new double[128];
    static double Unit(double x) {return Math.Max(0,Math.Min(1,x));}
    static double Loop(double x) {return x-Math.Floor(x);}
    static double Ease(double x) {x=Unit(x);return x*x*(3-2*x);}
    static double Hash(double i) {return Loop(Math.Sin(i*127.1+311.7)*43758.5453);}
    static double Noise(double x) {double i=Math.Floor(x);return Hash(i)+(Hash(i+1)-Hash(i))*Ease(x-i);}
    static Color Hue(double hue,double saturation) {
        double h=Loop(hue)*6,x=1-Math.Abs(h%2-1),m=1-saturation;
        byte high=255,mid=Byte(m+x*saturation),low=Byte(m);
        switch((int)h) {
            case 0:return Color.FromRgb(high,mid,low);
            case 1:return Color.FromRgb(mid,high,low);
            case 2:return Color.FromRgb(low,high,mid);
            case 3:return Color.FromRgb(low,mid,high);
            case 4:return Color.FromRgb(mid,low,high);
            default:return Color.FromRgb(high,low,mid);
        }
    }
    static byte Byte(double value) {return (byte)Math.Round(255*Unit(value));}
    static Color Mix(Color a,Color b,double t) {
        t=Unit(t);
        return Color.FromRgb((byte)(a.R+(b.R-a.R)*t),(byte)(a.G+(b.G-a.G)*t),(byte)(a.B+(b.B-a.B)*t));
    }
    static byte BlendChannel(byte a,byte b,LightingBlend blend,double alpha) {
        double x=a/255.0,y=b/255.0,z=y;
        if(blend==LightingBlend.Add) z=Math.Min(1,x+y);
        if(blend==LightingBlend.Screen) z=1-(1-x)*(1-y);
        if(blend==LightingBlend.Multiply) z=x*y;
        return Byte(x+(z-x)*Unit(alpha));
    }
    static Color Blend(Color a,Color b,LightingBlend blend,double alpha) {
        return Color.FromRgb(BlendChannel(a.R,b.R,blend,alpha),BlendChannel(a.G,b.G,blend,alpha),BlendChannel(a.B,b.B,blend,alpha));
    }
    static Color Palette(Color[] colors,double t) {
        double x=Unit(t)*(colors.Length-1);
        int i=(int)x;
        return Mix(colors[i],colors[Math.Min(i+1,colors.Length-1)],x-i);
    }
    Color Evaluate(LightingLayer p,LightingKey key,Color[] palette,Color background) {
        Point pos=key.Center;
        int id=key.Physical;
        double x=pos.X/layout.Width,y=pos.Y/layout.Height,t=time*p.Speed;
        double radial=p.Direction==3 || p.Effect==LightingEffect.Ripple?
            (pos-new Point(layout.Width*p.OriginX,layout.Height*p.OriginY)).Length:0;
        double axis=p.Direction==0?pos.X:p.Direction==1?pos.Y:p.Direction==2?(pos.X+pos.Y)*.707:radial;
        Color ink=p.Palette==3?Hue(x+t*.18,p.Saturation):p.Palette==2?Palette(palette,x):
            p.Palette==1?palette[(int)(Loop(x+t*.1)*palette.Length)]:palette[0];
        double level=1;
        switch(p.Effect) {
            case LightingEffect.Static:
            case LightingEffect.Custom:
                var paint=p.PaintAt(id);
                if(paint!=null) return Mix(background,paint.Resolve(),paint.Brightness);
                return p.Effect==LightingEffect.Custom?background:ink;
            case LightingEffect.Breathing:
                double phase=t*p.Frequency;
                if(p.Palette==1) ink=palette[(int)(Math.Floor(phase)%palette.Length)];
                level=p.Minimum+(p.Maximum-p.Minimum)*(.5-.5*Math.Cos(phase*Math.PI*2));
                break;
            case LightingEffect.Rainbow:
                return Hue(axis/p.Width-t*.2,p.Saturation);
            case LightingEffect.Flow:
                double travel=p.Alternate?1-Math.Abs(2*Loop(t*.18)-1):Loop(t*.18);
                double spacing=layout.Width/Math.Max(1,Math.Round(p.Density*8));
                level=Ease(1-Math.Abs(Loop(axis/spacing-travel+.5)-.5)*spacing/p.Width);
                break;
            case LightingEffect.Ripple:
                level=0;
                if(p.Mode!=1) {
                    double period=1/p.Frequency+p.Radius/(p.Speed*6);
                    level=Ring(radial,Loop(time/period)*period,p);
                }
                if(p.Mode!=0) foreach(var hit in triggers)
                    level=1-(1-level)*(1-Ring((pos-hit.Point).Length,time-hit.Time,p));
                break;
            case LightingEffect.Meteor:
                level=0;
                for(int i=0;i<Math.Max(1,Math.Round(p.Density*14));i++) {
                    double extent=layout.Width+layout.Height+p.Trail+4;
                    double head=Loop(t*(.12+.09*Hash(i))+Hash(i+37))*extent-2;
                    double cross=p.Direction==1?x:p.Direction==2?Loop(x-y*.38+1):y;
                    double tail=head-axis;
                    level=Math.Max(level,Ease(1-Math.Abs(cross-Hash(i+89))*7)*Ease(1-Math.Abs(tail)/(tail<0?1:p.Trail)));
                }
                break;
            case LightingEffect.Starlight:
                double cycle=time*p.Frequency+Hash(id)*9;
                double u=Loop(cycle)/Math.Min(1,p.Fade*p.Frequency);
                level=Hash(Math.Floor(cycle)+id*61)<p.Density?Ease(u*4)*Ease((1-u)*3):0;
                break;
            case LightingEffect.Rain:
            case LightingEffect.Matrix:
                bool matrix=p.Effect==LightingEffect.Matrix;
                int column=(int)Math.Floor(pos.X+.15);
                double interval=layout.Height+p.Trail+3;
                double front=Loop(t*(.45+Hash(column)*.65)+Hash(column+11))*interval;
                double behind=front-pos.Y;
                level=behind>=0?Ease(1-behind/p.Trail):Ease(1+behind*2);
                if(!matrix && Hash(column+Math.Floor(t*.5)*100)>p.Density) level=0;
                if(p.Mode==1) ink=Hue(Hash(column),p.Saturation);
                else if(matrix || p.Mode==2) ink=p.Palette==0?System.Windows.Media.Colors.Lime:ink;
                if(matrix) level*=.65+.35*Ease(1-Math.Abs(behind));
                break;
            case LightingEffect.Fire:
                double fire=Unit((1-y)*.26+(y+.18)*(.5+Noise(x*9+t*.8)*.46)-(1-y)*Noise(x*14-t*.52)*.63);
                Color[] firePalette=p.Mode==1?BlueFire:p.Mode==2?VioletFire:p.Mode==3?palette:RedFire;
                return Palette(firePalette,fire);
            case LightingEffect.Aurora:
                double wave=Math.Sin(axis/p.Width+t*.48+Noise(t*.45+x*3)*p.Trail);
                return Mix(background,Palette(p.Palette==0?AuroraColors:palette,(wave+1)/2),.4+.6*Ease(y+wave*.4));
            case LightingEffect.Reactive:
                level=p.Mode==1?Ease(1-(time-release[id])/p.Fade):
                    p.Mode==2 && down[id]?1:Ease(1-(time-(p.Mode==2?Math.Max(press[id],release[id]):press[id]))/p.Fade);
                break;
            case LightingEffect.Crossfire:
                level=0;
                foreach(var hit in triggers) {
                    double dx=Math.Abs(pos.X-hit.Point.X),dy=Math.Abs(pos.Y-hit.Point.Y);
                    double distance=Math.Max(dx,dy);
                    double age=time-hit.Time-(p.Mode==1?distance/(p.Speed*9):0);
                    if(distance<=p.Radius && age>=0)
                        level=Math.Max(level,Ease(1-Math.Min(dx,dy)/p.Width)*Ease(1-age/p.Fade));
                }
                break;
            case LightingEffect.Heatmap:
                double value=p.Mode==1?count[id]:p.Mode==2?heat[id]*Math.Exp(-Math.Max(0,time-press[id])/p.Fade):Ease(1-(time-press[id])/p.Fade);
                return Mix(background,Palette(p.Palette==0?Heat:palette,Unit(value/ (p.Mode==0?1:8))),Unit(value));
            case LightingEffect.Spectrum:
                int band=Math.Min(31,(int)((p.Mode==1?Math.Abs(x-.5)*2:x)*32));
                double energy=Unit(spectrum[band]*p.Sensitivity);
                double elevation=p.Mode==2?Math.Abs(y-.5)*2:1-y;
                level=Ease((energy-elevation)*layout.Height+0.35)*Unit(energy*5);
                if(p.Alternate && peaks[band]>0 && Math.Abs(elevation-peaks[band])<.5/layout.Height) level=Math.Max(level,.6);
                return Mix(background,p.Palette==0?Hue(.58-x*.53,p.Saturation):ink,level);
        }
        return Mix(background,ink,level);
    }
    readonly double[] spectrum=new double[32];
    public void UpdateSpectrum(double smoothing) {
        for(int i=0;i<bands.Length;i++) {
            spectrum[i]+=(bands[i]-spectrum[i])*(1-Math.Pow(smoothing,dt*60));
            peaks[i]=Math.Max(spectrum[i],peaks[i]-dt*.65);
        }
    }
    static double Ring(double distance,double age,LightingLayer p) {
        double radius=age*p.Speed*6;
        return radius>p.Radius?0:Ease(1-Math.Abs(distance-radius)/p.Width)*Ease(1-radius/p.Radius);
    }
    static readonly Color[] RedFire={System.Windows.Media.Colors.Black,System.Windows.Media.Colors.DarkRed,System.Windows.Media.Colors.OrangeRed,System.Windows.Media.Colors.Gold};
    static readonly Color[] BlueFire={System.Windows.Media.Colors.Black,System.Windows.Media.Colors.MidnightBlue,System.Windows.Media.Colors.DodgerBlue,System.Windows.Media.Colors.Cyan};
    static readonly Color[] VioletFire={System.Windows.Media.Colors.Black,System.Windows.Media.Colors.Indigo,System.Windows.Media.Colors.Magenta,System.Windows.Media.Colors.White};
    static readonly Color[] AuroraColors={System.Windows.Media.Colors.RoyalBlue,System.Windows.Media.Colors.Cyan,System.Windows.Media.Colors.SpringGreen,System.Windows.Media.Colors.MediumPurple};
    static readonly Color[] Heat={System.Windows.Media.Colors.Navy,System.Windows.Media.Colors.Cyan,System.Windows.Media.Colors.Gold,System.Windows.Media.Colors.Red};
}
