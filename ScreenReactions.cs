using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

sealed partial class WaterField {
    // A drawing keeps its brushes until the next RenderOpen. Reuse one set per visible mark.
    sealed class Mark {
        public readonly RadialGradientBrush Field=new RadialGradientBrush {MappingMode=BrushMappingMode.Absolute};
        public readonly LinearGradientBrush Tail=new LinearGradientBrush {MappingMode=BrushMappingMode.Absolute};
        public readonly Pen Line,Haze,Ice;
        public readonly MatrixTransform Pose=new MatrixTransform();
        public Mark() {
            for(int i=0;i<4;i++) {Field.GradientStops.Add(new GradientStop());Tail.GradientStops.Add(new GradientStop());}
            Line=new Pen(Tail,1);
            Haze=new Pen(Tail,1);
            Ice=new Pen(Field,.021);
        }
        public static void Stop(GradientBrush brush,int i,double at,Color ink,double alpha) {
            var s=brush.GradientStops[i];
            ink.A=(byte)Math.Round(255*Math.Min(1,Math.Max(0,alpha)));
            if(s.Color!=ink) s.Color=ink;
            if(s.Offset!=at) s.Offset=at;
        }
        public void Radial(Point center,double radius) {
            Field.Center=Field.GradientOrigin=center;
            Field.RadiusX=Field.RadiusY=radius;
        }
    }
    readonly List<Mark> marks=new List<Mark>();
    Mark Take(ref int index) {
        if(index==marks.Count) marks.Add(new Mark());
        return marks[index++];
    }
    static class IcePaths {
        public static readonly Geometry Branches=Build();
        static Point Polar(double r,double a) {return new Point(Math.Cos(a)*r,Math.Sin(a)*r);}
        static Geometry Build() {
            var path=new StreamGeometry();
            using(var g=path.Open()) {
                for(int i=0;i<7;i++) {
                    double a=i*2*Math.PI/7+.19*Math.Sin(i*4);
                    double length=2.1+.65*Math.Cos(i*7.7);
                    g.BeginFigure(new Point(),false,false);
                    for(int j=1;j<=6;j++) {
                        double angle=a+.11*Math.Sin(i*3+j*2.3);
                        Point tip=Polar(length*j/6,angle);
                        g.LineTo(tip,true,false);
                        if(j!=2 && j!=4) continue;
                        double side=angle+((i+j/2)%2==0?.72:-.72);
                        g.BeginFigure(tip,false,false);
                        Point fork=tip+(Vector)Polar(.32,side);
                        g.LineTo(fork,true,false);
                        g.LineTo(fork+(Vector)Polar(.28,side-.32),true,false);
                        g.BeginFigure(tip,false,false);
                    }
                }
            }
            path.Freeze();
            return path;
        }
    }
    void Illuminate(int id,double amount,Color ink) {
        lights[id].weight+=amount;
        lights[id].r+=amount*ink.R;
        lights[id].g+=amount*ink.G;
        lights[id].b+=amount*ink.B;
    }
    void Ping(DrawingContext dc,Point center,Rect area,double radius,double u,Color ink,double gain,
        LightingLayer layer,KeyboardLayout layout,ref int used) {
        if(gain<.003) return;
        double x=Math.Max(0,Math.Max(area.Left-center.X,center.X-area.Right));
        double y=Math.Max(0,Math.Max(area.Top-center.Y,center.Y-area.Bottom));
        double farX=Math.Max(Math.Abs(area.Left-center.X),Math.Abs(area.Right-center.X));
        double farY=Math.Max(Math.Abs(area.Top-center.Y),Math.Abs(area.Bottom-center.Y));
        double hi=radius+.24*u,lo=Math.Max(0,radius-.24*u);
        if(x*x+y*y>hi*hi || farX*farX+farY*farY<lo*lo) return;
        if(pool.Count==used) pool.Add(new Crest());
        pool[used++].Draw(dc,center,radius,u,ink,gain);
        if(layer.Mode==0) return;
        foreach(var key in layout.Keys) {
            int id=key.Physical;
            if(!known[id]) continue;
            double d=(centers[id]-center).LengthSquared;
            if(d>=lo*lo && d<=hi*hi) Illuminate(id,gain*Amplitude((Math.Sqrt(d)-radius)/u),ink);
        }
    }
    void DrawReaction(DrawingContext dc,LightingLayer p,Rect area,double u,KeyboardLayout layout,LightingEngine engine,
        ref int used,ref int strokes) {
        var history=engine.Waves;
        double diagonal=Math.Sqrt(area.Width*area.Width+area.Height*area.Height);
        double last=-1,first=0;
        int origin=0;
        for(int i=history.Count-1;i>=0;i--) {
            var hit=history.At(i);
            double t=WaterHistory.Age(p,engine.FrameTime-hit.Time);
            if(t>=1) break;
            if(t<0 || !known[hit.Id] || !p.Includes(hit.Id) ||
                (!String.IsNullOrEmpty(p.Region) && layout.Keys[hit.Id].Zone!=p.Region)) continue;
            if(p.Effect==LightingEffect.Wake) {
                // Sustain a single field during a burst instead of stacking full-screen fills.
                if(last<0) {last=t;origin=i;}
                else if(t-first>.42) break;
                first=t;
                if(first>.34) break;
                origin=i;
                continue;
            }
            var c=centers[hit.Id];
            var ink=Ink(p,hit,(c.X-area.Left)/area.Width,t);
            double gain=p.Brightness*p.Opacity*Fade(t,p.WaterFade);
            if(gain<.002) continue;
            if(p.Effect>=LightingEffect.Ember) {
                DrawTouch(dc,p,area,u,layout,hit,c,t,ink,gain,ref used,ref strokes);
                continue;
            }
            if(p.Effect==LightingEffect.Sonar) {
                double r=diagonal*1.18*t;
                Ping(dc,c,area,r,u,ink,gain,p,layout,ref used);
                // Four virtual sources create first-order reflections at the display edges.
                double echo=gain*.38;
                Ping(dc,new Point(2*area.Left-c.X,c.Y),area,r,u,ink,echo,p,layout,ref used);
                Ping(dc,new Point(2*area.Right-c.X,c.Y),area,r,u,ink,echo,p,layout,ref used);
                Ping(dc,new Point(c.X,2*area.Top-c.Y),area,r,u,ink,echo,p,layout,ref used);
                Ping(dc,new Point(c.X,2*area.Bottom-c.Y),area,r,u,ink,echo,p,layout,ref used);
                continue;
            }
            if(p.Effect==LightingEffect.Frost) {
                var m=Take(ref strokes);
                double reach=2.85*Math.Min(1,Math.Min(Math.Sqrt(t/.23),(1-t)/.55))+.01;
                var matrix=new Matrix(u,0,0,u,0,0);
                matrix.Rotate((hit.Serial*137.51)%360);
                matrix.Translate(c.X,c.Y);
                m.Pose.Matrix=matrix;
                m.Radial(new Point(),reach);
                Mark.Stop(m.Field,0,0,Colors.White,gain);
                Mark.Stop(m.Field,1,.67,ink,gain*.84);
                Mark.Stop(m.Field,2,.91,ink,gain);
                Mark.Stop(m.Field,3,1,ink,0);
                dc.PushTransform(m.Pose);
                dc.DrawGeometry(null,m.Ice,IcePaths.Branches);
                dc.Pop();
                if(p.Mode!=0) foreach(var key in layout.Keys) {
                    int id=key.Physical;
                    if(!known[id]) continue;
                    double distance=(centers[id]-c).Length/u;
                    if(distance<reach) Illuminate(id,gain*(1-distance/reach),ink);
                }
                continue;
            }
            // Mirrored comets travel along the calibrated row, not across key rectangles.
            double travel=Math.Max(c.X-area.Left,area.Right-c.X)+3*u;
            double distanceX=travel*t*(1.45-.45*t);
            double trail=Math.Min(3*u,distanceX+.02*u);
            for(int sign=-1;sign<=1;sign+=2) {
                var tip=new Point(c.X+sign*distanceX,c.Y);
                if(tip.X<area.Left-trail || tip.X>area.Right+trail) continue;
                var m=Take(ref strokes);
                Point tail=new Point(tip.X-sign*trail,tip.Y);
                m.Tail.StartPoint=tail;m.Tail.EndPoint=tip;
                Mark.Stop(m.Tail,0,0,ink,0);
                Mark.Stop(m.Tail,1,.63,ink,gain*.32);
                Mark.Stop(m.Tail,2,.96,ink,gain);
                Mark.Stop(m.Tail,3,1,Colors.White,gain);
                m.Haze.Thickness=.115*u;m.Line.Thickness=.024*u;
                dc.PushOpacity(.18);dc.DrawLine(m.Haze,tail,tip);dc.Pop();
                dc.DrawLine(m.Line,tail,tip);
            }
            if(p.Mode!=0) foreach(var key in layout.Keys) {
                int id=key.Physical;
                if(!known[id] || Math.Abs(centers[id].Y-c.Y)>.38*u) continue;
                double d=distanceX-Math.Abs(centers[id].X-c.X);
                if(d>=-.2*u && d<trail) Illuminate(id,gain*(1-Math.Abs(d)/(d<0?.2*u:trail)),ink);
            }
        }
        if(last<0) return;
        var source=history.At(origin);
        var start=centers[source.Id];
        double radius=diagonal*1.65*Math.Min(1,first/.34)+.01*u;
        double power=p.Brightness*p.Opacity*Fade(Math.Max(0,(last-.26)/.74),p.WaterFade);
        var color=Ink(p,source,(start.X-area.Left)/area.Width,last);
        var fill=Take(ref strokes);
        fill.Radial(start,radius);
        Mark.Stop(fill.Field,0,0,color,power*.31);
        Mark.Stop(fill.Field,1,.61,color,power*.31);
        Mark.Stop(fill.Field,2,.78,color,power*.2);
        Mark.Stop(fill.Field,3,1,color,0);
        dc.DrawRectangle(fill.Field,null,area);
        if(p.Mode!=0) foreach(var key in layout.Keys) {
            int id=key.Physical;
            if(!known[id]) continue;
            double d=(centers[id]-start).Length/radius;
            if(d<1) Illuminate(id,power*.42*Math.Min(1,(1-d)*3),color);
        }
    }
}
