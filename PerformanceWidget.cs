using System;
using System.Windows;
using System.Windows.Media;
using System.Globalization;
using System.Linq;

partial class Board {
    readonly DrawingVisual performanceLayer=new DrawingVisual();
    readonly Rect[] performanceAreas=new Rect[4];
    int performanceCount;
    readonly PerformanceWidget performance=new PerformanceWidget();
    public bool PerformancePreview;
    public int RefreshPerformance(bool force=false) {
        if(OnlyKeys || performanceCount==0) {
            if(force) using(performanceLayer.RenderOpen()) {}
            return 1000;
        }
        return performance.Render(performanceLayer,performanceAreas,performanceCount,
            Sample==3 && !PerformancePreview,force);
    }
}

sealed class PerformanceWidget {
    static readonly PerformanceFace[] faces={new MonoPerformance(),new RingPerformance(),new LinearPerformance(),
        new GaugePerformance(),new GraphPerformance(),new MatrixPerformance(),new OrbitPerformance(),new TerminalPerformance()};
    readonly double[] positions=new double[6],speed=new double[6];
    readonly string[] keys=new string[6];
    MonitorHistory previous;
    bool night,moving;
    double last;
    readonly TranslateTransform scroll=new TranslateTransform();
    double expires;
    public int Render(DrawingVisual layer,Rect[] areas,int count,bool sample,bool force) {
        var settings=Board.Config.Performance;
        var history=HardwareMonitor.Shared.History;
        double now=Board.Now;
        bool graph=settings.Style==PerformanceStyle.Graph && !sample;
        // Translation is exact until a sample arrives or crosses the left edge.
        if(graph && !force && history==previous && night==Board.ClockNight && now<=expires) {
            scroll.X=(history.Latest.Time-now)*(settings.Items.Length>3?121:196)/(settings.Seconds*1000.0);
            return 33;
        }
        expires=0;
        if(!force && previous==history && night==Board.ClockNight && !moving && !graph) return 250;
        var frame=new PerformanceFrame(settings,history,now,positions);
        if(graph) {
            scroll.X=(history.Latest.Time-now)*(settings.Items.Length>3?121:196)/(settings.Seconds*1000.0);
            frame.Scroll=scroll;
            expires=double.PositiveInfinity;
            foreach(var samplePoint in history.Samples) {
                double exit=samplePoint.Time+settings.Seconds*1000.0;
                if(exit>=now) {expires=exit;break;}
            }
        }
        double dt=Math.Min(.05,(now-last)/1000);
        bool gauge=settings.Style==PerformanceStyle.Gauge;
        moving=false;
        for(int i=0;i<frame.Count;i++) {
            var m=frame.Items[i];
            double target=m.Fraction(frame.Value(i),history.Latest);
            if(sample || (!gauge && settings.Style!=PerformanceStyle.Ring) || keys[i]!=m.Key ||
                now-last>1000 || double.IsNaN(frame.Value(i))) {
                positions[i]=target;speed[i]=0;
            } else {
                double delta=target-positions[i];
                if(gauge) {
                    speed[i]+=(delta*180-speed[i]*19)*dt;
                    positions[i]+=speed[i]*dt;
                } else positions[i]+=delta*(1-Math.Exp(-dt*12));
                if(Math.Abs(target-positions[i])>.001 || Math.Abs(speed[i])>.01) moving=true;
                else {positions[i]=target;speed[i]=0;}
            }
            keys[i]=m.Key;
        }
        last=now;previous=history;night=Board.ClockNight;
        using(var dc=layer.RenderOpen()) {
            frame.Dc=dc;
            for(int i=0;i<count;i++) {
                var rect=areas[i];
                if(rect.Width<=0 || rect.Height<=0) continue;
                dc.PushClip(new RectangleGeometry(rect));
                dc.PushOpacity(Math.Max(0,Math.Min(1,settings.Opacity)));
                dc.DrawRectangle(frame.Background,null,rect);
                dc.Pop();
                double scale=Math.Min(rect.Width/320,rect.Height/168);
                dc.PushTransform(new MatrixTransform(scale,0,0,scale,rect.X+(rect.Width-320*scale)/2,rect.Y+(rect.Height-168*scale)/2));
                faces[(int)settings.Style].Draw(frame);
                if(settings.Alerts && frame.Items.Any(m=>frame.Warning(m)>=2 ||
                    (settings.Details && m.Extra!=null && frame.Warning(Metric.All[m.Extra])>=2)))
                    dc.DrawEllipse(PerformanceFrame.Hot,null,new Point(312,8),3,3);
                dc.Pop();dc.Pop();
            }
        }
        return moving || graph?33:250;
    }
}

sealed class PerformanceFrame {
    public readonly PerformanceSettings Settings;
    public readonly MonitorHistory History;
    public readonly Metric[] Items;
    public readonly bool HasExtras;
    readonly string[] extras;
    public readonly Brush Ink,Dim,Track,Background,Accent;
    public readonly double Now;
    public readonly double[] Positions;
    public DrawingContext Dc;
    public TranslateTransform Scroll;
    public static readonly Brush Hot=ClockFace.Paint("#FF534D",Brushes.Red);
    public static readonly Brush Warm=ClockFace.Paint("#F5A524",Brushes.Orange);
    static readonly Typeface Font=new Typeface("Consolas");
    public PerformanceFrame(PerformanceSettings settings,MonitorHistory history,double now,double[] positions) {
        Settings=settings;History=history;Now=now;Positions=positions;
        Items=settings.Items.Select(key=>Metric.All[key]).ToArray();
        extras=new string[Items.Length];
        for(int i=0;i<Items.Length;i++) {
            string key=Items[i].Extra;
            extras[i]=!settings.Details || key==null || settings.Items.Contains(key)?"":Metric.All[key].Format(history.Latest[key]);
            HasExtras|=extras[i].Length>0;
        }
        bool dark=settings.Opacity==0 || !settings.FollowTheme || Board.ClockNight;
        Background=dark?ClockFace.Paint("#111114",Brushes.Black):Brushes.WhiteSmoke;
        Ink=dark?Brushes.White:ClockFace.Paint("#1D1D1F",Brushes.Black);
        bool palette=settings.Style==PerformanceStyle.Matrix || settings.Style==PerformanceStyle.Terminal;
        var custom=ClockFace.Paint(settings.Color,Ink);
        Accent=palette && settings.Palette==1?ClockFace.Paint(dark?"#60ED91":"#007336",Ink):
            (palette?settings.Palette==2:!settings.FollowTheme)?custom:Ink;
        Dim=settings.Opacity==0?Ink:ClockFace.Alpha(Ink,.69);Track=ClockFace.Alpha(Ink,.14);
    }
    public int Count {get {return Items.Length;}}
    public double Value(int i) {return History.Latest[Items[i].Key];}
    public void HardwareLabel(int index,double y) {
        var metric=Items[index];
        string icon;
        switch(metric.Key.Split(' ')[0]) {
            case "GPU": case "VRAM": icon="layers";break;
            case "RAM": case "USED": case "FREE": case "TOTAL": icon="memory-stick";break;
            case "DISK": case "READ": case "WRITE": case "CAP": case "SPACE": icon="hard-drive";break;
            case "TX": case "RX": icon="wifi";break;
            case "FAN": icon="fan";break;
            case "BAT": case "CHARGE": icon="battery";break;
            case "FPS": case "AVG": case "FRAME": icon="activity";break;
            case "UPTIME": icon="clock";break;
            default: icon="cpu";break;
        }
        double width=Math.Min(67,metric.Key.Length*8.8);
        MorphIcons.Draw(Dc,metric.Temperature?"thermometer":icon,-width/2-3,y,15,Dim);
        Label(metric.Key,10,y,16,Dim,width);
    }
    public string Text(int i) {return Items[i].Format(Value(i));}
    public string Extra(int i) {return extras[i];}
    public bool ShowHeat(int i) {
        return Items[i].HasThermalReading && extras[i].Length>0;
    }
    public Brush ExtraInk(int i) {
        if(Extra(i).Length==0 || !Metric.All[Items[i].Extra].Temperature) return Dim;
        int status=Warning(Metric.All[Items[i].Extra]);
        return status==2?Hot:status==1?Warm:Dim;
    }
    public double Limit(Metric m) {return m.Temperature?Settings.TempLimit:Settings.LoadLimit;}
    public int Warning(Metric m) {
        if(!m.Temperature && !m.Load) return 0;
        double value=History.Latest[m.Key];
        return value>=Limit(m)?2:value>=Limit(m)*.85?1:0;
    }
    public Brush Color(int i) {
        int status=Warning(Items[i]);
        return status==2?Hot:status==1?Warm:Accent;
    }
    public void Label(string text,double x,double y,double size,Brush brush,double width,TextAlignment align=TextAlignment.Center) {
        if(String.IsNullOrEmpty(text)) return;
        var label=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,Font,size,brush,1);
        double scale=Math.Min(1,width/label.WidthIncludingTrailingWhitespace);
        double offset=align==TextAlignment.Left?0:align==TextAlignment.Right?label.WidthIncludingTrailingWhitespace:label.WidthIncludingTrailingWhitespace/2;
        Dc.PushTransform(new MatrixTransform(scale,0,0,scale,x,y));
        Dc.DrawText(label,new Point(-offset,-label.Height/2));
        Dc.Pop();
    }
}
abstract class PerformanceFace {
    public abstract void Draw(PerformanceFrame f);
    protected static Point Polar(Point c,double radius,double turn) {
        double angle=turn*Math.PI*2;
        return new Point(c.X+Math.Sin(angle)*radius,c.Y-Math.Cos(angle)*radius);
    }
    protected static void Arc(PerformanceFrame f,Point center,double radius,double start,double length,double thickness,Brush brush) {
        if(length<=0) return;
        var pen=new Pen(brush,thickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        if(length>=1) {f.Dc.DrawEllipse(null,pen,center,radius,radius);return;}
        var path=new StreamGeometry();
        using(var ctx=path.Open()) {
            ctx.BeginFigure(Polar(center,radius,start),false,false);
            ctx.ArcTo(Polar(center,radius,start+length),new Size(radius,radius),0,length>.5,SweepDirection.Clockwise,true,false);
        }
        f.Dc.DrawGeometry(null,pen,path);
    }
}
abstract class GridPerformance : PerformanceFace {
    public override void Draw(PerformanceFrame f) {
        int columns=f.Count==4?2:Math.Min(3,f.Count);
        int rows=(f.Count+columns-1)/columns;
        double w=304.0/columns,h=152.0/rows;
        double scale=Math.Min(w/100,h/116);
        for(int i=0;i<f.Count;i++) {
            f.Dc.PushTransform(new MatrixTransform(scale,0,0,scale,8+(i%columns+.5)*w,8+(i/columns+.5)*h));
            Cell(f,i);
            f.Dc.Pop();
        }
    }
    protected abstract void Cell(PerformanceFrame f,int i);
}
