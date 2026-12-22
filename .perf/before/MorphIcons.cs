using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

static class MorphIcons {
    static readonly Dictionary<string,Geometry> paths=new Dictionary<string,Geometry>();
    static readonly List<Geometry> playback=new List<Geometry>();
    static readonly Pen white=Stroke(Brushes.White);
    static readonly GeometryDrawing control=new GeometryDrawing();
    static bool playing;
    static int frame;
    static double changed;
    static MorphIcons() {
        using(var stream=typeof(MorphIcons).Assembly.GetManifestResourceStream("VITRA.Morphicons"))
        using(var reader=new StreamReader(stream)) {
            string line;
            while((line=reader.ReadLine())!=null) {
                int split=line.IndexOf(' ');
                var path=Geometry.Parse(line.Substring(split+1));
                path.Freeze();
                paths.Add(line.Substring(0,split),path);
            }
        }
        playback.Add(paths["play"]);
        for(int i=1;paths.ContainsKey("transition"+i);i++) playback.Add(paths["transition"+i]);
        playback.Add(paths["pause"]);
        control.Pen=white;
        control.Geometry=playback[0];
    }
    static Pen Stroke(Brush brush) {
        var pen=new Pen(brush,2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        if(pen.CanFreeze && brush.IsFrozen) pen.Freeze();
        return pen;
    }
    public static bool Update(bool active,double now) {
        if(active!=playing) {
            playing=active;
            changed=now;
        }
        int target=active?playback.Count-1:0;
        if(frame==target) return false;
        int steps=SystemParameters.ClientAreaAnimation?(int)((now-changed)*.03):playback.Count;
        if(steps>0) {
            frame+=Math.Sign(target-frame)*Math.Min(steps,Math.Abs(target-frame));
            control.Geometry=playback[frame];
            changed+=steps*1000.0/30;
        }
        return frame!=target;
    }
    public static void Draw(DrawingContext dc,string name,double x,double y,double size,Brush brush) {
        dc.PushTransform(new MatrixTransform(size/24,0,0,size/24,x-size/2,y-size/2));
        if(name=="playback" && brush==Brushes.White) dc.DrawDrawing(control);
        else if(name=="playback") dc.DrawGeometry(null,Stroke(brush),playback[frame]);
        else dc.DrawGeometry(null,brush==Brushes.White?white:Stroke(brush),paths[name]);
        dc.Pop();
    }
    public static FrameworkElement View(string name,Brush brush,double size) {
        return new System.Windows.Shapes.Path{Data=paths[name],Stroke=brush,StrokeThickness=1.5,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,
            Width=size,Height=size,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center};
    }
}
