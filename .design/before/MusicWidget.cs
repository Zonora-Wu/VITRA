using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Globalization;
using System.Collections.Generic;

public enum MusicStyle { Mono,Vinyl,Cassette,Spectrum,Waveform,Pulse,Matrix,VU }
public class MusicSettings {
    public MusicStyle Style=MusicStyle.Vinyl;
    public string Color="#FFFFFF",Background="#101014",Warning="#FF614D";
    public double Opacity,Spacing=2,Radius=49,Sensitivity=1;
    public int Columns=32;
    public bool FollowTheme,Round=true,Multicolor,Peak=true,Decay=true;
    public int BandCount {get {return Style==MusicStyle.Matrix?24:Style==MusicStyle.Pulse?48:Math.Max(12,Math.Min(48,Columns));}}
    public bool Analyzed {get {return Style==MusicStyle.Spectrum || Style==MusicStyle.Matrix || Style==MusicStyle.Pulse || Style==MusicStyle.VU;}}
}

partial class Board {
    readonly DrawingVisual musicLayer=new DrawingVisual();
    readonly List<Rect> musicAreas=new List<Rect>();
    readonly MusicLabels labels=new MusicLabels();
    public void RefreshMusic() {
        if(OnlyKeys || musicAreas.Count==0) return;
        using(var context=musicLayer.RenderOpen())
            foreach(var area in musicAreas) MusicWidget.Draw(context,area,labels,CompactMusic(area));
    }
    bool CompactMusic(Rect area) {return Sample==0 && area.Width<=ActualWidth/4+.01;}
    public void BindMusicInput(FrameworkElement surface) {
        int captured=-1;
        Func<MouseEventArgs,double> fraction=e=>{
            if(captured<0 || captured>=Buttons.Count) return 0;
            var rect=Buttons[captured];
            return Math.Max(0,Math.Min(1,(e.GetPosition(this).X-rect.Left)/rect.Width));
        };
        surface.MouseLeftButtonDown+=(sender,e)=>{
            Point point=e.GetPosition(this);
            int index=Buttons.FindIndex(rect=>rect.Contains(point));
            if(index<0) return;
            int action=index%MusicWidget.Controls;
            e.Handled=true;
            if(action==3 || action==5) {
                bool held=surface.CaptureMouse();
                captured=index;
                MusicWidget.Adjust(action,fraction(e),!held);
                if(!held) captured=-1;
            } else MusicWidget.Click(action);
        };
        surface.MouseMove+=(sender,e)=>{
            if(captured>=0) MusicWidget.Adjust(captured%MusicWidget.Controls,fraction(e),false);
        };
        surface.MouseLeftButtonUp+=(sender,e)=>{
            if(captured<0) return;
            MusicWidget.Adjust(captured%MusicWidget.Controls,fraction(e),true);
            surface.ReleaseMouseCapture();
            e.Handled=true;
        };
        surface.LostMouseCapture+=(sender,e)=>{
            if(captured>=0) MusicWidget.DragPosition=-1;
            captured=-1;
        };
    }
}

static class MusicWidget {
    public const int Controls=6;
    public static double DragPosition=-1;
    static readonly MusicFace[] faces={new MonoMusic(),new VinylMusic(),new CassetteMusic(),new SpectrumMusic(),
        new WaveformMusic(),new PulseMusic(),new MatrixMusic(),new VuMusic()};
    static readonly Rect[] targets={new Rect(199,126,44,46),new Rect(243,126,48,46),new Rect(291,126,44,46),
        new Rect(205,73,259,32),new Rect(340,126,42,46),new Rect(382,130,82,38)};
    static Matrix Transform(Rect area,bool compact) {
        // All eight faces share the same visual center at (99, 90).
        double width=compact?198:480;
        double scale=Math.Min(area.Width/width,area.Height/180);
        return new Matrix(scale,0,0,scale,area.X+(area.Width-scale*width)/2,area.Y+(area.Height-scale*180)/2);
    }
    public static void AddTargets(List<Rect> buttons,Rect area,bool compact) {
        if(compact) return;
        var matrix=Transform(area,false);
        foreach(var target in targets) buttons.Add(Rect.Transform(target,matrix));
    }
    public static void Click(int action) {
        if(action<3) Board.Music.Control(action-1);
        if(action==4 && !AudioAnalyzer.Shared.SetVolume(0,true)) Board.Music.Notify("默认音频设备不可用");
    }
    public static void Adjust(int action,double value,bool commit) {
        value=Math.Max(0,Math.Min(1,value));
        if(action==5 && !AudioAnalyzer.Shared.SetVolume(value,false)) Board.Music.Notify("默认音频设备不可用");
        if(action!=3) return;
        DragPosition=commit?-1:value;
        if(commit) Board.Music.Seek(value);
    }
    public static void Draw(DrawingContext dc,Rect area,MusicLabels labels,bool compact=false) {
        var f=new MusicFrame(dc,labels);
        dc.PushClip(new RectangleGeometry(area));
        dc.PushOpacity(Math.Min(1,Math.Max(0,f.Options.Opacity)));
        dc.DrawRectangle(f.Background,null,area);
        dc.Pop();
        dc.PushTransform(new MatrixTransform(Transform(area,compact)));
        var face=faces[(int)f.Options.Style];
        face.Draw(f);
        if(!compact) DrawControls(f,face);
        dc.Pop();dc.Pop();
    }
    static void DrawControls(MusicFrame f,MusicFace face) {
        var dc=f.Dc;
        bool cover=f.Options.Style==MusicStyle.Spectrum || f.Options.Style==MusicStyle.Matrix || f.Options.Style==MusicStyle.VU;
        if(cover) f.Cover(228,40,46,false);
        double left=cover?262:205;
        string notice=f.Player.Notice;
        if(notice=="" && f.Options.Analyzed && f.Player.Playing) notice=f.Audio.Status;
        f.Label(f.Player.Title,left,29,21,464-left,f.Ink);
        f.Label(notice!=""?notice:f.Player.Artist,left,55,15,464-left,f.Dim);
        face.Progress(f);
        f.Label(Time(f.Progress*f.Player.Duration),205,113,13,105,f.Dim,true);
        f.Label(f.Player.Duration>0?Time(f.Player.Duration):"--:--",464,113,13,105,f.Dim,true,true);
        MorphIcons.Draw(dc,"skip-back",221,149,21,f.Ink);
        MorphIcons.Draw(dc,"playback",267,149,28,f.Ink);
        MorphIcons.Draw(dc,"skip-forward",313,149,21,f.Ink);
        MorphIcons.Draw(dc,f.Audio.Muted?"volume-x":"volume-2",361,149,20,f.Audio.Available?f.Ink:f.Dim);
        if(f.Audio.Available) f.Bar(382,149,82,f.Audio.Muted?0:f.Audio.Volume);
        else f.Label("N/A",389,149,13,75,f.Dim);
    }
    static string Time(double seconds) {
        var span=TimeSpan.FromSeconds(Math.Max(0,seconds));
        return ((int)span.TotalMinutes).ToString("00")+":"+span.Seconds.ToString("00");
    }
}

// A bounded set of drawing slots per visual. Never cache an entire playback history.
sealed class MusicLabels {
    internal struct Entry {
        public string Text;
        public double X,Y,Size,Width;
        public bool Mono,Right;
        public Brush Ink;
        public CultureInfo Culture;
        public DrawingGroup Drawing;
    }
    internal readonly Entry[] Slots=new Entry[24];
}

sealed class MusicFrame {
    public readonly DrawingContext Dc;
    public readonly MusicSettings Options=Board.Config.Music;
    public readonly Player Player=Board.Music;
    public readonly AudioAnalyzer Audio=AudioAnalyzer.Shared;
    public readonly Brush Ink,Dim,Track,Background,Warning;
    public readonly double Progress;
    static readonly Typeface title=new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
    static readonly Typeface digits=new Typeface("Consolas");
    readonly MusicLabels labels;
    int cursor;
    public MusicFrame(DrawingContext dc,MusicLabels labels) {
        this.labels=labels;
        Dc=dc;
        Ink=Options.FollowTheme?(Board.ClockNight?Brushes.White:Brushes.Black):
            Options.Color=="#FFFFFF"?Brushes.White:ClockFace.Paint(Options.Color,Brushes.White);
        Background=Options.FollowTheme?(Board.ClockNight?Brushes.Black:Brushes.White):ClockFace.Paint(Options.Background,Brushes.Black);
        Warning=ClockFace.Paint(Options.Warning,Brushes.OrangeRed);
        Dim=Ink;
        Track=ClockFace.Alpha(Ink,.23);
        Progress=MusicWidget.DragPosition>=0?MusicWidget.DragPosition:Player.Progress;
    }
    public void Label(string text,double x,double y,double size,double width,Brush brush,bool mono=false,bool right=false) {
        if(String.IsNullOrEmpty(text)) return;
        var culture=CultureInfo.CurrentCulture;
        int slot=cursor++%labels.Slots.Length;
        var saved=labels.Slots[slot];
        if(saved.Text==text && saved.X==x && saved.Y==y && saved.Size==size && saved.Width==width &&
           saved.Mono==mono && saved.Right==right && saved.Ink==brush && saved.Culture==culture) {
            Dc.DrawDrawing(saved.Drawing);
            return;
        }
        var label=new FormattedText(text,culture,FlowDirection.LeftToRight,mono?digits:title,size,brush,1) {
            MaxTextWidth=width,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis,
            TextAlignment=right?TextAlignment.Right:TextAlignment.Left
        };
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()) dc.DrawText(label,new Point(right?x-width:x,y-label.Height/2));
        drawing.Freeze();
        labels.Slots[slot]=new MusicLabels.Entry{Text=text,X=x,Y=y,Size=size,Width=width,Mono=mono,Right=right,Ink=brush,Culture=culture,Drawing=drawing};
        Dc.DrawDrawing(drawing);
    }
    public void Bar(double x,double y,double width,double fraction) {
        Dc.DrawRoundedRectangle(Track,null,new Rect(x,y-2,width,4),2,2);
        if(fraction>0) Dc.DrawRoundedRectangle(Ink,null,new Rect(x,y-2,width*fraction,4),2,2);
        Dc.DrawEllipse(Ink,null,new Point(x+width*fraction,y),4,4);
    }
    public void Cover(double x,double y,double size,bool circle) {
        Brush cover=Player.Art==null?Track:new ImageBrush(Player.Art){Stretch=Stretch.UniformToFill};
        if(circle) Dc.DrawEllipse(cover,null,new Point(x,y),size/2,size/2);
        else Dc.DrawRoundedRectangle(cover,null,new Rect(x-size/2,y-size/2,size,size),6,6);
        if(Player.Art==null) MorphIcons.Draw(Dc,"music",x,y,size*.42,Ink);
    }
}
abstract class MusicFace {
    public abstract void Draw(MusicFrame f);
    public virtual void Progress(MusicFrame f) {f.Bar(205,89,259,f.Progress);}
    protected static Point Radial(Point center,double radius,double angle) {
        return new Point(center.X+radius*Math.Sin(angle),center.Y-radius*Math.Cos(angle));
    }
}
