using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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
        return seconds*Math.Max(MinSpeedPercent/100.0,Math.Min(MaxSpeedPercent/100.0,layer.Speed))/Duration;
    }
    public static bool Enabled(LightingProfile profile) {
        foreach(var p in profile.Layers) if(p.Enabled && p.Effect==LightingEffect.Water) return true;
        return false;
    }
}

// Sum signed displacement before converting to light. The two sides of a
// crest have opposite slopes, so overlapping rings can cancel or reinforce.
sealed class WaterField {
    const int Scale=40;
    const double Spacing=.38;
    static readonly float[] wave=BuildWave();
    static float[] BuildWave() {
        var samples=new float[1537];
        for(int i=0;i<samples.Length;i++) {
            double x=i/1024.0-.32;
            for(int n=0;n<3;n++) {
                double d=x-n*Spacing;
                samples[i]+=(float)(Math.Pow(.62,n)*(.76*Math.Exp(-d*d/.00165)+.24*Math.Exp(-d*d/.012)
                    -.55*Math.Exp(-(d-.158)*(d-.158)/.005)));
            }
        }
        return samples;
    }
    internal static float Sample(double d) {
        int i=(int)((d+.32)*1024);
        return (uint)i<wave.Length?wave[i]:0;
    }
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
    struct Cell { public float displacement,r,g,b,weight; }
    Cell[] cells;
    int[] pixels;
    WriteableBitmap image;
    int width,height;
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
        if(area.IsEmpty || area.Width<=0 || area.Height<=0 || unit<=0 || history.Count==0 || !WaterHistory.Enabled(profile)) return;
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
        double scale=Math.Min(Scale/unit,Math.Min(1024/area.Width,480/area.Height));
        int w=Math.Max(1,(int)Math.Ceiling(area.Width*scale)),h=Math.Max(1,(int)Math.Ceiling(area.Height*scale));
        if(image==null || w!=width || h!=height) {
            width=w;height=h;image=new WriteableBitmap(w,h,96,96,PixelFormats.Pbgra32,null);
            cells=new Cell[w*h];pixels=new int[w*h];
        }
        Array.Clear(cells,0,cells.Length);
        int link=-1;
        double pitch=unit*scale;
        // Leave room for the trailing rings to cross the far corner before fading out.
        double travel=17;
        if(profile.WaterFullScreen) {
            double diagonal=Math.Sqrt(area.Width*area.Width+area.Height*area.Height)/unit;
            travel=Math.Max(travel,diagonal*1.15);
        }
        foreach(var p in profile.Layers) {
            if(!p.Enabled || p.Effect!=LightingEffect.Water || p.Brightness*p.Opacity<=0) continue;
            p.Prepare();
            for(int j=0;j<history.Count;j++) {
                var hit=history.At(j);
                if(!known[hit.Id] || !p.Includes(hit.Id) || (!String.IsNullOrEmpty(p.Region) && layout.Keys[hit.Id].Zone!=p.Region)) continue;
                double t=WaterHistory.Age(p,engine.FrameTime-hit.Time);
                if(t<0 || t>=1) continue;
                link=p.Mode;
                Vector offset=centers[hit.Id]-area.TopLeft;
                double radius=travel*t*(1.55-.55*t);
                var color=Ink(p,hit,offset.X/area.Width,t);
                Add(offset.X*scale-.5,offset.Y*scale-.5,pitch,radius,(float)(p.Opacity*p.Brightness*(1-t*t)),color);
            }
        }
        if(link<0) return;
        for(int i=0;i<cells.Length;i++) {
            var c=cells[i];
            if(c.weight<=0){pixels[i]=0;continue;}
            float v=Math.Abs(c.displacement);
            int a=(int)(255*v/(.9f+v*.78f));
            if(a>220)a=220;
            float f=a/(255f*c.weight);
            pixels[i]=(a<<24)|((int)(c.r*f)<<16)|((int)(c.g*f)<<8)|(int)(c.b*f);
        }
        image.WritePixels(new Int32Rect(0,0,w,h),pixels,w*4,0);
        dc.PushClip(new RectangleGeometry(area));
        dc.DrawImage(image,new Rect(area.X,area.Y,w/scale,h/scale));
        if(link!=0) foreach(var key in layout.Keys) {
            int id=key.Physical;
            if(!known[id]) continue;
            Vector d=centers[id]-area.TopLeft;
            int x=(int)(d.X*scale),y=(int)(d.Y*scale);
            if((uint)x>=w || (uint)y>=h) continue;
            var c=cells[y*w+x];
            double power=Math.Min(1,Math.Abs(c.displacement)*1.6);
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
    // Visit only the annulus intersecting each scanline.
    void Add(double cx,double cy,double pitch,double radius,float gain,Color ink) {
        double outer=(radius+.32)*pitch,inner=Math.Max(0,radius-1.18)*pitch;
        int last=Math.Min(height-1,(int)(cy+outer));
        for(int y=Math.Max(0,(int)(cy-outer));y<=last;y++) {
            double dy=y-cy,yy=dy*dy;
            if(yy>outer*outer) continue;
            double extent=Math.Sqrt(outer*outer-yy);
            double skip=Math.Sqrt(Math.Max(0,inner*inner-yy));
            int end=Math.Min(width-1,(int)(cx+extent));
            for(int x=Math.Max(0,(int)(cx-extent));x<=end;x++) {
                if(x>cx-skip && x<cx+skip){x=(int)Math.Ceiling(cx+skip)-1;continue;}
                double dx=x-cx,dist=Math.Sqrt(dx*dx+yy)/pitch;
                float value=Sample(radius-dist);
                if(radius<1 && dist<.48)value+=(float)((1-radius)*(1-dist/.48));
                value*=gain;
                if(Math.Abs(value)<.002) continue;
                int i=y*width+x;
                float a=Math.Abs(value);
                cells[i].displacement+=value;cells[i].weight+=a;
                cells[i].r+=a*ink.R;cells[i].g+=a*ink.G;cells[i].b+=a*ink.B;
            }
        }
    }
}

