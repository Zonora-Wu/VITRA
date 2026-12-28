using System;
using System.Windows;
using System.Windows.Media;

sealed partial class WaterField {
    // Elliptical falloff in screen space. No keycap outlines or bitmap blur passes.
    void Veil(DrawingContext dc,ref int index,Point center,double rx,double ry,Color color,double alpha,double tilt=0) {
        if(alpha<.003 || rx<=0 || ry<=0) return;
        var m=Take(ref index);
        m.Radial(new Point(),1);
        Mark.Stop(m.Field,0,0,color,alpha);
        Mark.Stop(m.Field,1,.24,color,alpha*.68);
        Mark.Stop(m.Field,2,.62,color,alpha*.16);
        Mark.Stop(m.Field,3,1,color,0);
        double x=Math.Cos(tilt),y=Math.Sin(tilt);
        m.Pose.Matrix=new Matrix(rx*x,rx*y,-ry*y,ry*x,center.X,center.Y);
        dc.PushTransform(m.Pose);
        dc.DrawEllipse(m.Field,null,new Point(),1,1);
        dc.Pop();
    }
    void Filament(DrawingContext dc,ref int index,Point a,Point b,double thickness,Color color,double alpha) {
        if(alpha<.004 || (a-b).LengthSquared<.000001) return;
        var m=Take(ref index);
        m.Tail.StartPoint=a;m.Tail.EndPoint=b;
        Mark.Stop(m.Tail,0,0,color,0);
        Mark.Stop(m.Tail,1,.42,color,alpha);
        Mark.Stop(m.Tail,2,.58,Lerp(color,Colors.White,.34),alpha);
        Mark.Stop(m.Tail,3,1,color,0);
        m.Line.Thickness=thickness;
        dc.DrawLine(m.Line,a,b);
    }
    void DrawAurora(DrawingContext dc,LightingLayer p,Rect area,double time,ref int index) {
        var palette=p.GetPalette();
        double phase=time*p.Speed*.29;
        for(int i=0;i<4;i++) {
            double t=phase*(1+i*.12)+i*1.86;
            var origin=new Point(area.Left+area.Width*(.14+i*.24+.15*Math.Sin(t)),
                area.Top+area.Height*(.49+.26*Math.Cos(t*.73+i)));
            double tilt=.28*Math.Cos(t*.66)-.15;
            var ink=palette[i%palette.Length];
            double v=p.Opacity*p.Brightness*(.59+.14*Math.Sin(t*.83));
            Veil(dc,ref index,origin,area.Width*.58,area.Height*.49,ink,v,tilt);
            Veil(dc,ref index,origin,area.Width*.43,area.Height*.102,ink,v*.49,tilt);
        }
    }
    void DrawTouch(DrawingContext dc,LightingLayer p,Rect area,double u,KeyboardLayout layout,
        WaterHistory.Hit hit,Point c,double t,Color ink,double gain,ref int used,ref int index) {
        double far=Math.Max(c.X-area.Left,area.Right-c.X);
        double high=Math.Max(c.Y-area.Top,area.Bottom-c.Y);
        double radius=0,width=0;
        switch(p.Effect) {
            case LightingEffect.Ember:
                var hot=Lerp(ink,Colors.White,.89*Math.Exp(-t*12));
                Veil(dc,ref index,c,u*(.63+t),u*(.3+.33*t),ink,gain*.56);
                Filament(dc,ref index,c-new Vector(.32*u,0),c+new Vector(.32*u,0),u*.038,hot,gain);
                for(int i=0;i<4;i++) {
                    double a=hit.Serial*2.4+i*1.73;
                    var tip=c+new Vector(u*(.25+.52*t)*Math.Sin(a+t*2),-u*(.08+t*(1.05+i*.31)));
                    Filament(dc,ref index,tip,tip+new Vector(.034*u*Math.Sin(a),-.22*u),u*.028,hot,gain*.87);
                }
                break;
            case LightingEffect.Curtain:
                double size=1-Math.Pow(Math.Max(0,(t-.45)/.55),2);
                width=u*(.055+1.42*Math.Exp(-t*7));
                Veil(dc,ref index,c,far*1.8*size,width,ink,gain*.49);
                Veil(dc,ref index,c,width,high*1.8*size,ink,gain*.49);
                var across=new Vector(far*size,0);
                var up=new Vector(0,high*size);
                Filament(dc,ref index,c-across,c+across,u*.019,ink,gain);
                Filament(dc,ref index,c-up,c+up,u*.019,ink,gain);
                break;
            case LightingEffect.Impact:
                radius=(far+u)*t*(1.45-.45*t);
                width=u*(.42+.48*t);
                double span=Math.Min(high*1.8,(.68+24*t)*u);
                for(int sign=-1;sign<=1;sign+=2) {
                    var front=c+new Vector(sign*radius,0);
                    Veil(dc,ref index,front-new Vector(sign*width*.41,0),width,span,ink,gain*.47);
                    Filament(dc,ref index,front-new Vector(0,span),front+new Vector(0,span),.028*u,ink,gain);
                }
                break;
            case LightingEffect.Fingertip:
                radius=u*(.09+2.46*t*(1.72-.72*t));
                Veil(dc,ref index,c,radius,radius,ink,gain*.29);
                Ping(dc,c,area,radius,u,ink,gain*.85,p,layout,ref used);
                return;
        }
        if(p.Mode==0 && p.Effect!=LightingEffect.Domino) return;
        foreach(var k in layout.Keys) {
            int id=k.Physical;
            if(!known[id]) continue;
            Vector d=centers[id]-c;
            double power=0;
            switch(p.Effect) {
                case LightingEffect.Domino:
                    if(Math.Abs(d.Y)>.4*u) continue;
                    double age=(t-.71*Math.Pow(Math.Abs(d.X)/far,.79))/.29;
                    if(age<0 || age>=1) continue;
                    power=Math.Sin(Math.PI*Math.Sqrt(age));
                    double angle=(d.X<0?-1:1)*age*1.49;
                    var arm=new Vector(Math.Sin(angle)*.29*u,-Math.Cos(angle)*.29*u);
                    var middle=centers[id]+new Vector(arm.X,.14*u+arm.Y);
                    Filament(dc,ref index,middle-arm,middle+arm,u*.064,ink,power*gain);
                    Veil(dc,ref index,middle,.19*u,.49*u,ink,power*gain*.47,angle);
                    break;
                case LightingEffect.Ember:power=id==hit.Id?1:0;break;
                case LightingEffect.Curtain:power=1-Math.Min(Math.Abs(d.X),Math.Abs(d.Y))/Math.Max(.25*u,width);break;
                case LightingEffect.Impact:power=1-Math.Abs(Math.Abs(d.X)-radius)/width;break;
            }
            if(power>0 && p.Mode!=0) Illuminate(id,power*gain,ink);
        }
    }
    void DrawMusic(DrawingContext dc,LightingLayer p,Rect area,double u,KeyboardLayout layout,
        LightingEngine engine,ref int used,ref int index) {
        var beats=engine.Beats;
        for(int n=0;n<beats.Count;n++) {
            var beat=beats.At(n);
            double t=WaterHistory.Age(p,engine.FrameTime-beat.Time);
            if(t>=1) break;
            if(t<0) continue;
            double gain=p.Opacity*p.Brightness*beat.Strength*Fade(t,p.WaterFade);
            var hit=new WaterHistory.Hit{Serial=beat.Serial};
            var ink=Ink(p,hit,beat.Position,t);
            if(p.Effect==LightingEffect.Pulse) {
                var center=new Point(area.Left+area.Width*.5,area.Top+area.Height*.5);
                double r=Math.Sqrt(area.Width*area.Width+area.Height*area.Height)*.53*t*(1.64-.64*t);
                Veil(dc,ref index,center,u*(1+t*3),u*(1+t*2),ink,gain*.26);
                Ping(dc,center,area,r,u,ink,gain,p,layout,ref used);
            } else {
                // The onset's spectral centroid places the sparks, energy controls their height and count.
                int count=2+(int)(beat.Strength*5);
                for(int i=0;i<count;i++) {
                    int k=(int)((beat.Position+beat.Serial*.381966+i*.236068)%1*layout.Keys.Count);
                    int id=layout.Keys[k].Physical;
                    if(!known[id] || !p.Includes(id) || (p.Region!="" && layout.Keys[k].Zone!=p.Region)) continue;
                    Point origin=centers[id];
                    Vector rise=new Vector(Math.Sin(k*1.6)*.43,-.6-beat.Strength*1.4);
                    var tip=origin+rise*(u*t*(1.74-.74*t));
                    Veil(dc,ref index,tip,.29*u,.39*u,ink,gain*.56);
                    var glint=new Vector(.15*u*(1-t),0);
                    Filament(dc,ref index,tip-glint,tip+glint,u*.018,Colors.White,gain*.91);
                    Filament(dc,ref index,tip-rise*(u*.145),tip+rise*(u*.1),u*.037,Lerp(ink,Colors.White,.67),gain);
                    if(p.Mode!=0) Illuminate(id,gain,ink);
                }
            }
        }
    }
}
