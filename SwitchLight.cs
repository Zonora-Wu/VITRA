using System;
using System.Windows;
using System.Windows.Media;

// A retained light field for each physical switch. Both views share the stops.
sealed class SwitchLight {
    static readonly SwitchLight[] lights=new SwitchLight[128];
    readonly RadialGradientBrush wash=new RadialGradientBrush();

    readonly GradientStop[] stops=new GradientStop[4];
    Color previous;
    int level=-1;
    SwitchLight() {
        double[] offsets={0,.21,.55,1};
        for(int i=0;i<stops.Length;i++) {
            stops[i]=new GradientStop(Colors.Transparent,offsets[i]);
            wash.GradientStops.Add(stops[i]);
        }
    }
    public static SwitchLight For(int index) {
        return lights[index]??(lights[index]=new SwitchLight());
    }
    public static void Update(KeyboardLayout layout,LightingEngine engine) {
        foreach(var key in layout.Keys) {
            int i=key.Physical;
            For(i).Set(engine.Colors[i],engine.Intensity[i]);
        }
    }
    void Set(Color color,double strength) {
        int next=(int)Math.Round(strength*100);
        if(previous==color && level==next) return;
        level=next;previous=color;
        int intensity=Math.Max(color.R,Math.Max(color.G,color.B));
        if(intensity==0) {
            for(int i=0;i<stops.Length;i++) stops[i].Color=Colors.Transparent;
            return;
        }
        var tint=Color.FromRgb((byte)(color.R*255/intensity),(byte)(color.G*255/intensity),(byte)(color.B*255/intensity));
        double alpha=intensity*(.43+.45*strength);
        tint.A=(byte)alpha;stops[0].Color=tint;
        tint.A=(byte)(alpha*.72);stops[1].Color=tint;
        tint.A=(byte)(alpha*.22);stops[2].Color=tint;
        tint.A=0;stops[3].Color=tint;
    }
    public void Draw(DrawingContext dc,Rect bounds,double unit) {
        dc.DrawEllipse(wash,null,new Point(bounds.X+bounds.Width*.5,bounds.Y+bounds.Height*.5),unit*.74,unit*.58);
    }
}
