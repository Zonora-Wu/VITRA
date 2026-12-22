using System;
using System.Windows;
using System.Windows.Media;

// A retained light field for each physical switch. Both views share the stops.
sealed class SwitchLight {
    static readonly SwitchLight[] lights=new SwitchLight[128];
    readonly LinearGradientBrush wash=new LinearGradientBrush();
    readonly LinearGradientBrush edge=new LinearGradientBrush();
    readonly GradientStop[] stops=new GradientStop[8];
    Color previous;
    int level=-1;
    SwitchLight() {
        wash.StartPoint=new Point(.5,0);
        wash.EndPoint=new Point(.5,1);
        edge.StartPoint=new Point(0,.5);
        edge.EndPoint=new Point(1,.5);
        double[] offsets={0,.54,.87,1,0,.27,.73,1};
        for(int i=0;i<stops.Length;i++) {
            stops[i]=new GradientStop(Colors.Transparent,offsets[i]);
            (i<4?wash:edge).GradientStops.Add(stops[i]);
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
        tint.A=(byte)(intensity*strength*.08);
        stops[0].Color=tint;
        tint.A=(byte)(intensity*(.025+.16*strength));
        stops[1].Color=tint;
        tint.A=(byte)(intensity*(.09+.32*strength));
        stops[2].Color=tint;
        tint.A=(byte)(intensity*(.22+.43*strength));
        stops[3].Color=tint;
        tint.A=0;
        Pair(4,7,tint);
        tint.A=(byte)(intensity*(.68+.32*strength));
        Pair(5,6,tint);
    }
    void Pair(int a,int b,Color tint) {
        // Gradient stops use boxed Color dependency properties.
        object value=tint;
        stops[a].SetValue(GradientStop.ColorProperty,value);
        stops[b].SetValue(GradientStop.ColorProperty,value);
    }
    public void Draw(DrawingContext dc,Rect bounds,double unit) {
        double radius=.09*unit;
        dc.DrawRoundedRectangle(wash,null,bounds,radius,radius);
        double thickness=unit*.033;
        var strip=new Rect(bounds.Left+radius,bounds.Bottom-thickness,bounds.Width-2*radius,thickness);
        dc.DrawRoundedRectangle(edge,null,strip,thickness/2,thickness/2);
    }
}
