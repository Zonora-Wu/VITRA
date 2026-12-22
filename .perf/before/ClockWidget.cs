using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

public enum ClockStyle { Mono, Flip, Analog, Orbit, Matrix, Linear }

public class ClockSettings {
    public ClockStyle Style=ClockStyle.Mono;
    public bool TwelveHour,FollowTheme,ShowSeconds=true,ShowDate=true,SmoothSeconds=true;
    public string Foreground="#FFFFFF",Background="#191919",PixelColor="#FFFFFF";
    public double Opacity,PixelBrightness=1;
}

struct ClockSlot {
    public readonly int Index,Type;
    public readonly Rect Bounds;
    public readonly TextAlignment Alignment;
    public ClockSlot(int index,int type,Rect bounds,TextAlignment alignment) {
        Index=index;Type=type;Bounds=bounds;Alignment=alignment;
    }
}

partial class Board {
    public bool LiveClockPreview;
    public static bool ClockNight=true;
    readonly ClockSlot[] clockSlots=new ClockSlot[4];
    readonly ClockWidget[] clocks={new ClockWidget(),new ClockWidget(),new ClockWidget(),new ClockWidget()};
    int clockCount;
    static bool IsClock(int type) {return type==1 || type==WidgetLayout.Analog;}
    public int RefreshClocks(DateTime now,bool force=true) {
        if(OnlyKeys || clockCount==0) {
            if(force) using(clockLayer.RenderOpen()) {}
            return 1000;
        }
        int interval=1000;
        bool sample=Sample>0 && !LiveClockPreview;
        bool redraw=force;
        for(int i=0;i<clockCount;i++) {
            var slot=clockSlots[i];
            var style=slot.Type==WidgetLayout.Analog?ClockStyle.Analog:Config.Time.Style;
            var widget=clocks[slot.Index];
            redraw|=widget.NeedsFrame(style,Config.Time,now,sample);
            interval=Math.Min(interval,widget.Interval(style,Config.Time,sample));
        }
        if(redraw) using(var drawing=clockLayer.RenderOpen()) {
            for(int i=0;i<clockCount;i++) {
                var slot=clockSlots[i];
                var style=slot.Type==WidgetLayout.Analog?ClockStyle.Analog:Config.Time.Style;
                clocks[slot.Index].Draw(drawing,slot,style,Config.Time,now,sample);
            }
        }
        return interval;
    }
}

sealed class ClockWidget {
    readonly ClockFace[] faces={new MonoClock(),new FlipClock(),new AnalogClock(),new OrbitClock(),new MatrixClock(),new LinearClock()};
    ClockStyle? lastStyle;
    long stamp;
    bool lastNight;
    static long Stamp(DateTime time,ClockSettings settings) {
        return time.Ticks/(settings.ShowSeconds?TimeSpan.TicksPerSecond:TimeSpan.TicksPerMinute);
    }
    static bool Continuous(ClockStyle style,ClockSettings settings) {
        return style==ClockStyle.Orbit || style==ClockStyle.Linear ||
            (style==ClockStyle.Analog && settings.ShowSeconds && settings.SmoothSeconds);
    }
    public bool NeedsFrame(ClockStyle style,ClockSettings settings,DateTime now,bool sample) {
        return lastStyle!=style || lastNight!=Board.ClockNight || stamp!=Stamp(now,settings) ||
            (!sample && (Continuous(style,settings) || faces[(int)style].Animating));
    }
    public int Interval(ClockStyle style,ClockSettings settings,bool sample) {
        return !sample && (Continuous(style,settings) || faces[(int)style].Animating)?32:125;
    }
    public void Draw(DrawingContext dc,ClockSlot slot,ClockStyle style,ClockSettings settings,DateTime now,bool sample) {
        if(lastStyle!=style) {
            faces[(int)style].Reset();
            lastStyle=style;
        }
        stamp=Stamp(now,settings);
        lastNight=Board.ClockNight;
        Brush ink=ClockFace.Paint(settings.FollowTheme?(lastNight?"#F5F5F7":"#1D1D1F"):settings.Foreground,Brushes.White);
        Brush background=ClockFace.Paint(settings.FollowTheme?(lastNight?"#111114":"#FAFAFC"):settings.Background,Brushes.Black);
        Rect slotBounds=slot.Bounds;
        dc.PushClip(new RectangleGeometry(slotBounds));
        dc.PushOpacity(Math.Max(0,Math.Min(1,settings.Opacity)));
        dc.DrawRectangle(background,null,slotBounds);
        dc.Pop();

        const double width=240,height=132;
        double padding=Math.Min(slotBounds.Width*.045,slotBounds.Height*.065);
        double scale=Math.Min((slotBounds.Width-2*padding)/width,(slotBounds.Height-2*padding)/height);
        if(scale>0) {
            double x=slot.Alignment==TextAlignment.Left?slotBounds.Left+padding:
                slot.Alignment==TextAlignment.Right?slotBounds.Right-padding-width*scale:
                slotBounds.Left+(slotBounds.Width-width*scale)/2;
            double y=slotBounds.Top+(slotBounds.Height-height*scale)/2;
            dc.PushTransform(new MatrixTransform(scale,0,0,scale,x,y));
            var frame=new ClockFrame(dc,settings,now,ink,slot.Alignment,sample);
            faces[(int)style].Draw(frame);
            dc.Pop();
        }
        dc.Pop();
    }
}

sealed class ClockFrame {
    public readonly DrawingContext Dc;
    public readonly ClockSettings Settings;
    public readonly DateTime Time;
    public readonly Brush Ink,Dim,Faint;
    public readonly TextAlignment Alignment;
    public readonly bool Sample;
    static readonly Typeface Font=new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"),
        FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
    public ClockFrame(DrawingContext dc,ClockSettings settings,DateTime time,Brush ink,TextAlignment alignment,bool sample) {
        Dc=dc;Settings=settings;Time=time;Ink=ink;Alignment=alignment;Sample=sample;
        Dim=settings.Opacity==0?ink:ClockFace.Alpha(ink,.68);Faint=ClockFace.Alpha(ink,.15);
    }
    public string Weekday {get {return Time.ToString("ddd",ClockFace.Chinese);}}
    public int WeekIndex {get {return ((int)Time.DayOfWeek+6)%7;}}
    public double Start(double width) {return Alignment==TextAlignment.Left?8:Alignment==TextAlignment.Right?232-width:120-width/2;}
    public double CenterY {get {return Settings.ShowDate?54:66;}}
    public int Hour {get {return Settings.TwelveHour?(Time.Hour+11)%12+1:Time.Hour;}}
    public string Hours {get {return Hour.ToString("00",CultureInfo.InvariantCulture);}}
    public string Minutes {get {return Time.Minute.ToString("00",CultureInfo.InvariantCulture);}}
    public string Seconds {get {return Time.Second.ToString("00",CultureInfo.InvariantCulture);}}
    public string Period {get {return Time.Hour<12?"AM":"PM";}}
    public double Second {get {return Time.Second+Time.Millisecond/1000.0;}}
    public void Label(string value,double x,double y,double size,Brush brush,TextAlignment align=TextAlignment.Center) {
        var text=new FormattedText(value,ClockFace.Chinese,FlowDirection.LeftToRight,Font,size,brush,1);
        double width=text.WidthIncludingTrailingWhitespace;
        Dc.DrawText(text,new Point(x-(align==TextAlignment.Left?0:align==TextAlignment.Right?width:width/2),y-text.Height/2));
    }
}

abstract class ClockFace {
    internal static readonly CultureInfo Chinese=CultureInfo.GetCultureInfo("zh-CN");
    public virtual bool Animating {get {return false;}}
    public virtual void Reset() {}
    public abstract void Draw(ClockFrame f);
    internal static Brush Paint(string value,Brush fallback) {
        try {return Freeze(new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)));}
        catch(FormatException) {return fallback;}
        catch(NotSupportedException) {return fallback;}
    }
    internal static Brush Alpha(Brush brush,double opacity) {
        var faded=brush.Clone();
        faded.Opacity=opacity;
        return Freeze(faded);
    }
    static Brush Freeze(Brush brush) {brush.Freeze();return brush;}
    protected static Point Polar(Point center,double radius,double fraction) {
        double a=fraction*2*Math.PI;
        return new Point(center.X+radius*Math.Sin(a),center.Y-radius*Math.Cos(a));
    }
    protected static void Stroke(ClockFrame f,Brush brush,double thickness,Point a,Point b) {
        f.Dc.DrawLine(new Pen(brush,thickness),a,b);
    }
}
