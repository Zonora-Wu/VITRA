using System;
using System.Windows;
using System.Windows.Media;


// Each physical down edge owns a separate pulse, including re-strikes.
sealed class WaterHistory {
    internal struct Hit { public int Id,Serial; public double Time; }
    internal readonly Hit[] Hits=new Hit[512];
    int head,serial;
    internal int Count {get;private set;}
    internal Hit At(int i){return Hits[(head+i)%Hits.Length];}
    public void Clear(){head=Count=0;}
    public void Add(int id,double now) {
        if(Count==Hits.Length){head=(head+1)%Hits.Length;Count--;}
        Hits[(head+Count++)%Hits.Length]=new Hit{Id=id,Time=now,Serial=serial++};
    }
    public const int MinSpeedPercent=25,MaxSpeedPercent=200;
    const double Duration=3.2;
    const double MaxLifetime=Duration*100/MinSpeedPercent;
    public void Trim(double now) {
        while(Count>0 && now-At(0).Time>=MaxLifetime){head=(head+1)%Hits.Length;Count--;}
    }
    public static double Age(LightingLayer layer,double seconds) {
        double duration=layer.Effect==LightingEffect.Comet?1.35:layer.Effect==LightingEffect.Frost?1.8:layer.Effect==LightingEffect.Wake?2.5:Duration;
        switch(layer.Effect) {
            case LightingEffect.Ember:duration=1.48;break;
            case LightingEffect.Curtain:duration=1.24;break;
            case LightingEffect.Impact:duration=1.65;break;
            case LightingEffect.Domino:duration=1.8;break;
            case LightingEffect.Fingertip:duration=1.12;break;
            case LightingEffect.Sparks:duration=.92;break;
            case LightingEffect.Pulse:duration=1.2;break;
        }
        return seconds*Math.Max(MinSpeedPercent/100.0,Math.Min(MaxSpeedPercent/100.0,layer.Speed))/duration;
    }
    public bool Active(LightingProfile profile,double now) {
        if(Count==0) return false;
        double elapsed=now-At(Count-1).Time;
        foreach(var layer in profile.Layers)
            if(layer.Visible && layer.Interactive && Age(layer,elapsed)<1) return true;
        return false;
    }
    public static bool Enabled(LightingProfile profile) {
        foreach(var p in profile.Layers) if(p.Visible) return true;
        return false;
    }
}

// One vector stroke per hit. Only the key centres need a light sample.
sealed partial class WaterField {
    internal static double Fade(double t,int strength=50) {
        double remaining=Math.Max(0,1-t);
        if(strength==0) return 1;
        if(strength==50) return remaining*Math.Sqrt(remaining);
        return Math.Pow(remaining,strength*.03);
    }
    // Sample the original narrow crest and its diffuse skirt once in key units.
    // A radial pen shades only the annulus, including in the scaled editor.
    static readonly double[] offsets={-.24,-.17,-.115,-.08,-.055,-.035,-.018,0,.018,.035,.055,.08,.115,.17,.24};
    static readonly double[] amplitudes=BuildCrest();
    static double Amplitude(double d) {
        return .76*Math.Exp(-d*d/.00165)+.24*Math.Exp(-d*d/.012);
    }
    static double[] BuildCrest() {
        var a=new double[offsets.Length];
        for(int i=1;i<a.Length-1;i++) {
            double d=offsets[i];
            a[i]=Amplitude(d);
        }
        return a;
    }
    sealed class Crest {
        readonly RadialGradientBrush brush=new RadialGradientBrush{MappingMode=BrushMappingMode.Absolute};
        readonly Pen pen;
        RadialGradientBrush splash;
        public Crest() {
            for(int i=0;i<offsets.Length;i++) brush.GradientStops.Add(new GradientStop());
            pen=new Pen(brush,1);
        }
        public void Draw(DrawingContext dc,Point center,double radius,double unit,Color ink,double gain) {
            // The initial displacement fills the centre briefly, without a second rim.
            if(radius<unit) {
                if(splash==null) splash=new RadialGradientBrush(Colors.White,Colors.Transparent);
                double v=gain*(1-radius/unit);
                ink.A=(byte)Math.Round(255*v/(.9+.78*v));
                splash.GradientStops[0].Color=ink;
                ink.A=0;
                splash.GradientStops[1].Color=ink;
                dc.DrawEllipse(splash,null,center,.48*unit,.48*unit);
            }
            double reach=.24*unit,outer=radius+reach;
            if(brush.Center!=center) brush.Center=brush.GradientOrigin=center;
            brush.RadiusX=brush.RadiusY=outer;
            if(pen.Thickness!=2*reach) pen.Thickness=2*reach;
            for(int i=0;i<offsets.Length;i++) {
                var stop=brush.GradientStops[i];
                stop.Offset=(radius+offsets[i]*unit)/outer;
                double v=gain*amplitudes[i];
                ink.A=(byte)Math.Round(255*v/(.9+.78*v));
                if(stop.Color!=ink) stop.Color=ink;
            }
            if(radius<=reach) dc.DrawEllipse(brush,null,center,outer,outer);
            else dc.DrawEllipse(null,pen,center,radius,radius);
        }
    }
    readonly System.Collections.Generic.List<Crest> pool=new System.Collections.Generic.List<Crest>();
    static Color Lerp(Color a,Color b,double f) {
        return Color.FromRgb((byte)(a.R+(b.R-a.R)*f),(byte)(a.G+(b.G-a.G)*f),(byte)(a.B+(b.B-a.B)*f));
    }
    static readonly Color[] spectrum={Colors.Cyan,Colors.DodgerBlue,Colors.Orchid,Colors.Coral,Colors.Gold,Colors.SpringGreen,Colors.Cyan};
    static Color Ink(LightingLayer layer,WaterHistory.Hit hit,double x,double t) {
        var colors=layer.GetPalette();
        int n=colors.Length;
        switch(layer.WaterColor) {
            case 1:return colors[hit.Serial%n];
            case 2:return colors[(int)((uint)(hit.Serial*1103515245+12345)>>12)%n];
            case 3:x=t;break;
            case 4:break;
            case 5:colors=spectrum;n=colors.Length;x=(t+hit.Serial*.16)%1;break;
            default:return colors[0];
        }
        double pos=Math.Max(0,Math.Min(1,x))*(n-1);
        int i=(int)pos;
        return Lerp(colors[i],colors[Math.Min(i+1,n-1)],pos-i);
    }
    struct Light { public double weight,r,g,b; }
    readonly Light[] lights=new Light[128];
    RectangleGeometry clip;
    readonly Point[] centers=new Point[128];
    readonly bool[] known=new bool[128];
    readonly SolidColorBrush[] tints=new SolidColorBrush[128];
    readonly RadialGradientBrush[] glows=new RadialGradientBrush[128];
    public Brush Label(int id,Brush normal) {
        return tints[id]!=null && tints[id].Color.A>0?tints[id]:normal;
    }
    public void Draw(DrawingContext dc,LightingProfile profile,Rect area,double unit,Point[] calibrated,LightingEngine engine,Rect? display=null) {
        if(profile.WaterFullScreen && display.HasValue) area=display.Value;
        foreach(var tint in tints) if(tint!=null && tint.Color.A!=0) tint.Color=Colors.Transparent;
        var history=engine.Waves;
        if(area.IsEmpty || area.Width<=0 || area.Height<=0 || unit<=0 || !WaterHistory.Enabled(profile)) return;
        var layout=KeyboardLayout.All[profile.Layout];
        Array.Clear(known,0,known.Length);
        if(calibrated==null) {
            foreach(var k in layout.Keys){centers[k.Physical]=k.Center;known[k.Physical]=true;}
        } else {
            for(int i=0;i<calibrated.Length;i++){
                var k=layout.Find(Keycap.All[i].Code);
                if(k==null) continue;
                centers[k.Physical]=calibrated[i];known[k.Physical]=true;
            }
        }
        if(clip==null || clip.Rect!=area) {
            clip=new RectangleGeometry(area);
            clip.Freeze();
        }
        Array.Clear(lights,0,lights.Length);
        int link=-1;
        int used=0,strokes=0;
        double travel=17;
        if(profile.WaterFullScreen) {
            double diagonal=Math.Sqrt(area.Width*area.Width+area.Height*area.Height)/unit;
            travel=Math.Max(travel,diagonal*1.15);
        }
        foreach(var p in profile.Layers) {
            if(!p.Visible) continue;
            p.Prepare();
            if(p.Effect!=LightingEffect.Water) {
                if(link<0) dc.PushClip(clip);
                link=Math.Max(link,p.Mode);
                if(p.Effect==LightingEffect.Aurora) DrawAurora(dc,p,area,engine.FrameTime,ref strokes);
                else if(p.Audio) DrawMusic(dc,p,area,unit,layout,engine,ref used,ref strokes);
                else DrawReaction(dc,p,area,unit,layout,engine,ref used,ref strokes);
                continue;
            }
            for(int j=0;j<history.Count;j++) {
                var hit=history.At(j);
                if(!known[hit.Id] || !p.Includes(hit.Id) || (!String.IsNullOrEmpty(p.Region) && layout.Keys[hit.Id].Zone!=p.Region)) continue;
                double t=WaterHistory.Age(p,engine.FrameTime-hit.Time);
                if(t<0 || t>=1) continue;
                var center=centers[hit.Id];
                double radius=unit*travel*t*(1.55-.55*t);
                double dx=Math.Max(Math.Abs(center.X-area.Left),Math.Abs(center.X-area.Right));
                double dy=Math.Max(Math.Abs(center.Y-area.Top),Math.Abs(center.Y-area.Bottom));
                double inner=radius-unit*.24;
                if(inner>0 && inner*inner>dx*dx+dy*dy) continue;
                var ink=Ink(p,hit,(center.X-area.Left)/area.Width,t);
                // Expansion is front-loaded. A time-only fade leaves a bright
                // ring at the edge, especially for keys near the centre.
                // Leave a short tail past the last corner for full coverage.
                double range=Math.Min(unit*travel,Math.Sqrt(dx*dx+dy*dy)+unit*.65);
                double gain=p.Opacity*p.Brightness*Fade(radius/range,p.WaterFade);
                if(gain<.0018) continue;
                if(link<0) dc.PushClip(clip);
                link=Math.Max(link,p.Mode);
                if(used==pool.Count) pool.Add(new Crest());
                pool[used++].Draw(dc,center,radius,unit,ink,gain);
                if(link==0) continue;
                double reach=unit*.24,lo=Math.Max(0,radius-reach),hi=radius+reach;
                foreach(var key in layout.Keys) {
                    int id=key.Physical;
                    if(!known[id]) continue;
                    double d2=(centers[id]-center).LengthSquared;
                    if(d2<lo*lo || d2>hi*hi) continue;
                    double d=(Math.Sqrt(d2)-radius)/unit;
                    double a=gain*Amplitude(d);
                    lights[id].weight+=a;
                    lights[id].r+=a*ink.R;
                    lights[id].g+=a*ink.G;
                    lights[id].b+=a*ink.B;
                }
            }
        }
        if(link<0) return;
        if(link!=0) foreach(var key in layout.Keys) {
            int id=key.Physical;
            var c=lights[id];
            double power=Math.Min(1,c.weight*1.6);
            if(power<.035) continue;
            if(glows[id]==null) {
                tints[id]=new SolidColorBrush();
                glows[id]=new RadialGradientBrush(Colors.White,Colors.Transparent);
            }
            var ink=link==2?Color.FromRgb((byte)(c.r/c.weight),(byte)(c.g/c.weight),(byte)(c.b/c.weight)):Colors.White;
            if(link==2)tints[id].Color=Lerp(Colors.White,ink,power);
            glows[id].GradientStops[0].Color=ink;
            glows[id].Opacity=.52*power;
            dc.DrawEllipse(glows[id],null,centers[id],unit*.48,unit*.35);
        }
        dc.Pop();
    }
}
