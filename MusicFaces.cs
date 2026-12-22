using System;
using System.Windows;
using System.Windows.Media;

sealed class MonoMusic : MusicFace {
    public override void Draw(MusicFrame f) {f.Cover(99,90,146,false);}
}
sealed class VinylMusic : MusicFace {
    static readonly Brush disc=ClockFace.Paint("#151517",Brushes.Black);
    static readonly Pen groove=new Pen(ClockFace.Alpha(Brushes.White,.13),.75);
    public override void Draw(MusicFrame f) {
        var center=new Point(99,90);
        f.Dc.PushTransform(new RotateTransform(f.Player.Angle,99,90));
        f.Dc.DrawEllipse(disc,new Pen(f.Track,1),center,78,78);
        for(int r=43;r<=75;r+=3) f.Dc.DrawEllipse(null,groove,center,r,r);
        f.Cover(99,90,78,true);
        if(f.Player.Art!=null) f.Dc.DrawEllipse(Brushes.Black,null,center,3,3);
        f.Dc.Pop();
        double offset=12*Math.Min(1,f.Player.Speed/38);
        var pen=new Pen(f.Ink,2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        f.Dc.DrawLine(pen,new Point(174,26),new Point(166-offset,78));
        f.Dc.DrawLine(new Pen(f.Ink,5),new Point(166-offset,78),new Point(159-offset,87));
        f.Dc.DrawEllipse(f.Ink,null,new Point(174,26),5,5);
    }
}
sealed class CassetteMusic : MusicFace {
    public override void Draw(MusicFrame f) {
        f.Dc.DrawRoundedRectangle(null,new Pen(f.Ink,2),new Rect(10,27,178,126),7,7);
        f.Cover(36,52,32,false);
        f.Label(f.Player.Title,60,44,13,118,f.Ink);
        f.Label(f.Player.Artist,60,61,11,118,f.Dim);
        f.Dc.DrawRoundedRectangle(f.Track,null,new Rect(20,76,158,58),5,5);
        Reel(f,58,1-f.Progress);
        Reel(f,140,f.Progress);
        f.Dc.DrawLine(new Pen(f.Ink,1),new Point(56,143),new Point(142,143));
    }
    static void Reel(MusicFrame f,double x,double amount) {
        var center=new Point(x,105);
        double radius=Math.Sqrt(144+532*amount);
        f.Dc.DrawEllipse(Brushes.Black,new Pen(f.Track,1),center,radius,radius);
        var pen=new Pen(f.Ink,2);
        f.Dc.DrawEllipse(null,pen,center,9,9);
        for(int i=0;i<6;i++) {
            double angle=(i*60+f.Player.Angle*2)*Math.PI/180;
            f.Dc.DrawLine(pen,Radial(center,5,angle),Radial(center,9,angle));
        }
    }
}
sealed class SpectrumMusic : MusicFace {
    public override void Draw(MusicFrame f) {
        int count=f.Options.BandCount;
        double pitch=164.0/count;
        double width=Math.Max(1,pitch-Math.Min(pitch-1,f.Options.Spacing));
        for(int i=0;i<count;i++) {
            double height=2+116*f.Audio.Bars[i];
            double x=17+i*pitch+(pitch-width)/2;
            f.Dc.DrawRoundedRectangle(f.Ink,null,new Rect(x,142-height,width,height),1,1);
            if(f.Options.Peak && f.Audio.Peaks[i]>.025)
                f.Dc.DrawRectangle(f.Ink,null,new Rect(x,136-116*f.Audio.Peaks[i],width,1.5));
        }
        f.Label("40",17,155,10,32,f.Dim,true);
        f.Label("250",62,155,10,32,f.Dim,true);
        f.Label("2k",117,155,10,32,f.Dim,true);
        f.Label("18k",181,155,10,32,f.Dim,true,true);
    }
}
sealed class WaveformMusic : MusicFace {
    public override void Draw(MusicFrame f) {f.Cover(99,90,146,true);}
    public override void Progress(MusicFrame f) {
        var wave=f.Player.Waveform;
        if(wave==null) {base.Progress(f);return;}
        double step=259.0/wave.Length;
        for(int i=0;i<wave.Length;i++) {
            double height=Math.Max(1,wave[i]*28);
            f.Dc.DrawRectangle(i< wave.Length*f.Progress?f.Ink:f.Track,null,new Rect(205+i*step,89-height/2,step*.73,height));
        }
        f.Dc.DrawRectangle(f.Ink,null,new Rect(204+259*f.Progress,73,2,32));
    }
}
sealed class PulseMusic : MusicFace {
    public override void Draw(MusicFrame f) {
        var center=new Point(99,90);
        double radius=f.Options.Radius;
        int count=f.Options.BandCount;
        f.Cover(99,90,2*(radius-6+2*f.Audio.Bars[0]),true);
        var pen=new Pen(f.Ink,3){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        for(int i=0;i<count;i++) {
            double angle=i*Math.PI*2/count;
            double length=2+(78-radius)*f.Audio.Bars[i];
            f.Dc.DrawLine(pen,Radial(center,radius,angle),Radial(center,radius+length,angle));
        }
    }
}
sealed class MatrixMusic : MusicFace {
    static readonly Brush green=ClockFace.Paint("#77E6AA",Brushes.Green);
    static readonly Brush amber=ClockFace.Paint("#FFCA72",Brushes.Orange);
    public override void Draw(MusicFrame f) {
        for(int i=0;i<24;i++) {
            int active=(int)Math.Round(f.Audio.Bars[i]*12);
            int peak=(int)Math.Round(f.Audio.Peaks[i]*12)-1;
            for(int j=0;j<12;j++) {
                var point=new Point(99+(i-11.5)*7,90+(5.5-j)*7);
                Brush color=f.Options.Multicolor?(j<7?green:j<10?amber:f.Warning):f.Ink;
                if(j>=active && !(f.Options.Peak && peak==j)) color=f.Track;
                if(f.Options.Round) f.Dc.DrawEllipse(color,null,point,2.55,2.55);
                else f.Dc.DrawRectangle(color,null,new Rect(point.X-2.55,point.Y-2.55,5.1,5.1));
            }
        }
    }
}
sealed class VuMusic : MusicFace {
    public override void Draw(MusicFrame f) {
        Dial(f,53,0);Dial(f,145,1);
    }
    static void Dial(MusicFrame f,double x,int channel) {
        var center=new Point(x,111);
        for(int i=0;i<=24;i++) {
            double angle=(i/24.0-.5)*1.84;
            var brush=i>=21?f.Warning:f.Ink;
            f.Dc.DrawLine(new Pen(brush,i%4==0?1.6:.7),Radial(center,i%4==0?38:42,angle),Radial(center,46,angle));
            if(i%12==0) {
                var p=Radial(center,55,angle);
                double labelX=i==0?x-46:i==24?x+36:p.X-8;
                f.Label((i*2-48).ToString(),labelX,p.Y-5,9,18,brush,true);
            }
        }
        double value=f.Audio.Needles[channel];
        f.Dc.DrawLine(new Pen(value>.875?f.Warning:f.Ink,1.75),center,Radial(center,36,(value-.5)*1.84));
        f.Dc.DrawEllipse(f.Ink,null,center,3,3);
        f.Label(channel==0?"L  dB":"R  dB",x-17,132,12,45,f.Ink,true);
    }
}
