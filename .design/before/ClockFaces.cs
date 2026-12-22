using System;
using System.Windows;
using System.Windows.Media;

sealed class MonoClock : ClockFace {
    public override void Draw(ClockFrame f) {
        double width=150+(f.Settings.ShowSeconds || f.Settings.TwelveHour?42:0);
        double x=f.Start(width),y=f.CenterY;
        f.Label(f.Hours,x+32,y,56,f.Ink);
        f.Label(f.Minutes,x+118,y,56,f.Ink);
        foreach(int offset in new[]{-8,10})
            f.Dc.DrawEllipse(f.Ink,null,new Point(x+75,y+offset),3.4,3.4);
        if(f.Settings.ShowSeconds) f.Label(f.Seconds,x+175,y+9,25,f.Dim);
        if(f.Settings.TwelveHour) f.Label(f.Period,x+175,y-13,13,f.Dim);
        if(f.Settings.ShowDate) {
            double left=f.Start(142);
            f.Label(f.Time.ToString("MM / dd",Chinese),left,105,19,f.Ink,TextAlignment.Left);
            Stroke(f,Alpha(f.Ink,.42),1,new Point(left+89,98),new Point(left+89,112));
            f.Label(f.Weekday,left+142,105,16,f.Dim,TextAlignment.Right);
        }
    }
}

sealed class FlipClock : ClockFace {
    const double Width=28,Half=25,Pitch=32,GroupGap=6;
    static double RowWidth(int count) {
        return (count-1)*Pitch+(count/2-1)*GroupGap+Width;
    }
    static readonly Brush DarkCard=Paint("#383838",Brushes.Black);
    string current,previous;
    double start;
    public override bool Animating {get {return previous!=null;}}
    public void Reset() {current=previous=null;}
    public override void Draw(ClockFrame f) {
        string digits=f.Hours+f.Minutes+(f.Settings.ShowSeconds?f.Seconds:"");
        double now=Board.Now;
        if(digits!=current) {
            previous=!f.Sample && current!=null && current.Length==digits.Length?current:null;
            current=digits;
            start=now;
        }
        double progress=(now-start)/370;
        if(progress>=1 || f.Sample) previous=null;

        double scale=RowWidth(6)/RowWidth(digits.Length);
        double width=RowWidth(6)+(f.Settings.TwelveHour?22:0);
        double x=f.Start(width),y=f.CenterY;
        f.Dc.PushTransform(new MatrixTransform(scale,0,0,scale,x,y));
        for(int i=0;i<digits.Length;i++) {
            double left=i*Pitch+i/2*GroupGap;
            f.Dc.PushTransform(new TranslateTransform(left,0));
            var next=Card(f,digits[i]);
            if(previous==null || previous[i]==digits[i]) {
                f.Dc.DrawDrawing(next);
            } else {
                var old=Card(f,previous[i]);
                HalfCard(f,next,-Half);
                HalfCard(f,old,0);
                if(progress<.5) {
                    Project(f,old,-Half,Math.Cos(progress*Math.PI));
                } else {
                    Project(f,next,0,-Math.Cos(progress*Math.PI));
                }
            }
            Stroke(f,Alpha(Brushes.Black,.36),1,new Point(0,0),new Point(Width,0));
            f.Dc.Pop();
        }
        f.Dc.Pop();
        if(f.Settings.TwelveHour) f.Label(f.Period,x+width-16,y+12,12,f.Dim,TextAlignment.Left);
        if(f.Settings.ShowDate) {
            double top=y+Half*scale+8;
            double group=Width+Pitch;
            var surface=Surface(f);
            for(int i=0;i<3;i++) {
                double left=x+i*(group+GroupGap+Pitch-Width);
                string label=i==0?f.Time.ToString("MM月",Chinese):i==1?f.Time.ToString("dd日",Chinese):f.Weekday;
                f.Dc.DrawRoundedRectangle(surface,null,new Rect(left,top,group,22),4,4);
                f.Label(label,left+group/2,top+11,13,f.Ink);
            }
        }
    }
    static Brush Surface(ClockFrame f) {
        var ink=(f.Ink as SolidColorBrush??Brushes.White).Color;
        return .2126*ink.R+.7152*ink.G+.0722*ink.B>144?DarkCard:Brushes.Gainsboro;
    }
    readonly DrawingGroup[] cards=new DrawingGroup[10];
    Brush cardInk;
    DrawingGroup Card(ClockFrame f,char digit) {
        if(cardInk!=f.Ink) {
            Array.Clear(cards,0,cards.Length);
            cardInk=f.Ink;
        }
        int slot=digit-'0';
        if(cards[slot]!=null) return cards[slot];
        var card=new DrawingGroup();
        using(var dc=card.Open()) {
            var face=new ClockFrame(dc,f.Settings,f.Time,f.Ink,f.Alignment,f.Sample);
            dc.DrawRoundedRectangle(Surface(f),null,new Rect(0,-Half,Width,Half*2),5,5);
            dc.DrawRoundedRectangle(Alpha(Brushes.White,.055),null,new Rect(0,-Half,Width,Half),4,4);
            face.Label(digit.ToString(),Width/2,-1,35,f.Ink);
        }
        card.Freeze();
        return cards[slot]=card;
    }
    static void HalfCard(ClockFrame f,DrawingGroup card,double y) {
        f.Dc.PushClip(new RectangleGeometry(new Rect(0,y,Width,Half)));
        f.Dc.DrawDrawing(card);
        f.Dc.Pop();
    }
    static double ProjectDepth(double y,double cosine) {
        return 112/(112-Math.Abs(y)*Math.Sqrt(Math.Max(0,1-cosine*cosine)));
    }
    // Project the rotating face about its center hinge. Short bands preserve the
    // perspective taper that one affine transform cannot represent.
    static void Project(ClockFrame f,DrawingGroup card,double top,double cosine) {
        if(cosine<.02) return;
        const int bands=12;
        for(int i=0;i<bands;i++) {
            double step=Half/bands,a=top+i*step,b=a+step;
            double depth=ProjectDepth((a+b)/2,cosine);
            double pa=a*cosine*ProjectDepth(a,cosine),pb=b*cosine*ProjectDepth(b,cosine);
            double sy=(pb-pa)/step;
            f.Dc.PushTransform(new MatrixTransform(depth,0,0,sy,Width*(1-depth)/2,pa-a*sy));
            f.Dc.PushClip(new RectangleGeometry(new Rect(0,a,Width,step)));
            f.Dc.DrawDrawing(card);
            f.Dc.Pop();
            f.Dc.Pop();
        }
    }
}

sealed class AnalogClock : ClockFace {
    readonly LineGeometry hourHand=new LineGeometry(),minuteHand=new LineGeometry(),secondHand=new LineGeometry();
    Point origin;
    public void Advance(DateTime now) {
        SetHands(now,now.Second+now.Millisecond/1000.0);
    }
    void SetHands(DateTime now,double second) {
        double minute=now.Minute+second/60;
        hourHand.EndPoint=Polar(origin,23,(now.Hour+minute/60)/12);
        minuteHand.EndPoint=Polar(origin,34,minute/60);
        secondHand.StartPoint=Polar(origin,-10,second/60);
        secondHand.EndPoint=Polar(origin,41,second/60);
    }
    public override void Draw(ClockFrame f) {
        double left=f.Start(190);
        var center=new Point(f.Settings.ShowDate?left+49:120,66);
        if(f.Settings.ShowDate) {
            double x=left+151;
            f.Label(f.Time.ToString("M月",Chinese),x,31,15,f.Dim);
            f.Label(f.Time.ToString("dd",Chinese),x,62,39,f.Ink);
            f.Label(f.Weekday,x,97,16,f.Ink);
        }
        const double radius=46;
        f.Dc.DrawEllipse(Alpha(f.Ink,.065),null,center,radius+3,radius+3);
        var major=new Pen(f.Ink,1.8){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        var minor=new Pen(f.Dim,.7);
        for(int i=0;i<60;i++) {
            bool hour=i%5==0;
            double fraction=i/60.0;
            f.Dc.DrawLine(hour?major:minor,Polar(center,hour?37:41,fraction),Polar(center,44,fraction));
        }
        origin=center;
        hourHand.StartPoint=minuteHand.StartPoint=center;
        SetHands(f.Time,f.Settings.SmoothSeconds?f.Second:f.Time.Second);
        Hand(f,hourHand,4.1);
        Hand(f,minuteHand,2.6);
        if(f.Settings.ShowSeconds) f.Dc.DrawGeometry(null,new Pen(f.Dim,1),secondHand);
        if(f.Settings.TwelveHour) f.Label(f.Period,center.X,center.Y+60,11,f.Dim);
        f.Dc.DrawEllipse(f.Ink,null,center,2.5,2.5);
    }
    static void Hand(ClockFrame f,LineGeometry line,double width) {
        var pen=new Pen(f.Ink,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        f.Dc.DrawGeometry(null,pen,line);
    }
}

sealed class OrbitClock : ClockFace {
    public override void Draw(ClockFrame f) {
        var center=new Point(120,66);
        if(f.Settings.ShowDate) {
            f.Label(f.Time.ToString("MM.dd",Chinese),36,66,16,f.Ink);
            f.Label(f.Weekday,204,66,16,f.Ink);
            for(int i=0;i<7;i++) {
                double r=i==f.WeekIndex?3.2:1.7;
                f.Dc.DrawEllipse(i==f.WeekIndex?f.Ink:f.Faint,null,Polar(center,57,.5+(3-i)*.024),r,r);
            }
        }
        double minute=f.Time.Minute+f.Second/60;
        Track(f,center,30,(f.Time.Hour+minute/60)/(f.Settings.TwelveHour?12:24),3.2);
        Track(f,center,38,minute/60,2.7);
        if(f.Settings.ShowSeconds) Track(f,center,46,f.Second/60,2.1);
        f.Label(f.Hours+":"+f.Minutes,120,center.Y-3,16,f.Ink);
        if(f.Settings.ShowSeconds || f.Settings.TwelveHour) {
            string suffix=f.Settings.ShowSeconds?f.Seconds:"";
            if(f.Settings.TwelveHour) suffix+=(suffix.Length>0?" ":"")+f.Period;
            f.Label(suffix,120,center.Y+12,10,f.Dim);
        }
    }
    static void Track(ClockFrame f,Point center,double radius,double fraction,double size) {
        f.Dc.DrawEllipse(null,new Pen(f.Faint,2.4),center,radius,radius);
        if(fraction>0) {
            var path=new StreamGeometry();
            using(var arc=path.Open()) {
                arc.BeginFigure(Polar(center,radius,0),false,false);
                arc.ArcTo(Polar(center,radius,fraction),new Size(radius,radius),0,fraction>.5,SweepDirection.Clockwise,true,false);
            }
            f.Dc.DrawGeometry(null,new Pen(Alpha(f.Ink,size/5),2.4){StartLineCap=PenLineCap.Round},path);
        }
        f.Dc.DrawEllipse(f.Ink,null,Polar(center,radius,fraction),size,size);
    }
}

sealed class MatrixClock : ClockFace {
    // Nine-bit rows for 周 and the seven weekday glyphs, Monday first.
    static readonly int[][] WeekGlyphs={
        new[]{255,145,189,145,253,129,189,165,317},
        new[]{0,0,0,0,511,0,0,0,0},
        new[]{0,254,0,0,0,0,0,511,0},
        new[]{0,254,0,0,124,0,0,511,0},
        new[]{0,511,297,297,297,335,257,511,0},
        new[]{0,254,32,32,252,68,68,511,0},
        new[]{16,8,0,511,0,68,66,129,256},
        new[]{254,130,130,130,254,130,130,130,254}
    };
    static void DateRow(ClockFrame f,Brush lit) {
        const double pitch=2.65;
        double x=f.Start(50*pitch),y=94;
        foreach(char c in f.Time.ToString("MM.dd",Chinese)) {
            if(c=='.') {
                f.Dc.DrawEllipse(lit,null,new Point(x,y+7*pitch),1,1);
                x+=2*pitch;
                continue;
            }
            for(int row=0;row<7;row++)
                for(int col=0;col<5;col++)
                    if((Digits[c-'0',row]&(16>>col))!=0)
                        f.Dc.DrawEllipse(lit,null,new Point(x+col*pitch,y+(row+1)*pitch),1,1);
            x+=6*pitch;
        }
        x+=4*pitch;
        foreach(int glyph in new[]{0,f.WeekIndex+1}) {
            for(int row=0;row<9;row++)
                for(int col=0;col<9;col++)
                    if((WeekGlyphs[glyph][row]&(256>>col))!=0)
                        f.Dc.DrawEllipse(lit,null,new Point(x+col*pitch,y+row*pitch),1,1);
            x+=11*pitch;
        }
    }
    // One five-bit mask per row, most significant bit at the left.
    static readonly int[,] Digits={
        {14,17,19,21,25,17,14},{4,12,4,4,4,4,14},{14,17,1,2,4,8,31},
        {30,1,1,14,1,1,30},{2,6,10,18,31,2,2},{31,16,16,30,1,1,30},
        {14,16,16,30,17,17,14},{31,1,2,4,8,8,8},{14,17,17,14,17,17,14},
        {14,17,17,15,1,1,14}
    };
    public override void Draw(ClockFrame f) {
        double pitch=f.Settings.ShowSeconds?5.1:7.2;
        double size=pitch*.38;
        Brush pixel=f.Settings.FollowTheme && f.Settings.PixelColor=="#FFFFFF"?f.Ink:Paint(f.Settings.PixelColor,f.Ink);
        var lit=Alpha(pixel,Math.Max(.1,Math.Min(1,f.Settings.PixelBrightness)));
        var unlit=Alpha(lit,lit.Opacity*.10);
        string value=f.Hours+":"+f.Minutes+(f.Settings.ShowSeconds?":"+f.Seconds:"");
        double width=(f.Settings.ShowSeconds?39:25)*pitch+(f.Settings.TwelveHour?20:0);
        double x=f.Start(width),y=f.CenterY-3*pitch;
        foreach(char c in value) {
            if(c==':') {
                f.Dc.DrawEllipse(lit,null,new Point(x,y+2*pitch),size,size);
                f.Dc.DrawEllipse(lit,null,new Point(x,y+4*pitch),size,size);
                x+=2*pitch;
                continue;
            }
            for(int row=0;row<7;row++)
                for(int col=0;col<5;col++)
                    f.Dc.DrawEllipse((Digits[c-'0',row]&(16>>col))!=0?lit:unlit,null,
                        new Point(x+col*pitch,y+row*pitch),size,size);
            x+=6*pitch;
        }
        if(f.Settings.TwelveHour) f.Label(f.Period,x-1,f.CenterY,13,lit,TextAlignment.Left);
        if(f.Settings.ShowDate) DateRow(f,lit);
    }
}

sealed class LinearClock : ClockFace {
    // The ruler, labels and clipping stay on the visual tree between rollovers.
    readonly TranslateTransform hours=new TranslateTransform(),minutes=new TranslateTransform(),seconds=new TranslateTransform();
    long origin;
    public void Scroll(DateTime now) {
        double delta=-12.0*(now.Ticks/TimeSpan.TicksPerMillisecond-origin)/1000;
        hours.X=delta/3600;
        minutes.X=delta/60;
        seconds.X=delta;
    }
    public override void Draw(ClockFrame f) {
        long quantum=f.Settings.ShowSeconds?1000:60000;
        origin=f.Time.Ticks/TimeSpan.TicksPerMillisecond/quantum*quantum;
        Scroll(f.Time);
        double y=f.CenterY-(f.Settings.ShowSeconds?41:32);
        f.Dc.DrawRoundedRectangle(Alpha(f.Ink,.07),null,new Rect(121,y-1,16,f.Settings.ShowSeconds?82:68),7,7);
        double minute=f.Time.Minute+(f.Settings.ShowSeconds?f.Time.Second/60.0:0);
        Scale(f,f.Settings.TwelveHour?"H "+f.Period:"H",y,f.Time.Hour+minute/60,f.Settings.TwelveHour?12:24,3,f.Settings.TwelveHour);
        Scale(f,"M",y+(f.Settings.ShowSeconds?28:42),minute,60,5,false);
        if(f.Settings.ShowSeconds) Scale(f,"S",y+56,f.Time.Second,60,5,false);
        if(f.Settings.ShowDate) {
            f.Label(f.Time.ToString("MM-dd",Chinese),6,114,14,f.Ink,TextAlignment.Left);
            for(int i=0;i<7;i++) {
                double x=66+i*26;
                if(i==f.WeekIndex)
                    f.Dc.DrawRoundedRectangle(f.Faint,new Pen(f.Ink,1),new Rect(x-10,103,20,22),3,3);
                f.Label("一二三四五六日"[i].ToString(),x,114,12,i==f.WeekIndex?f.Ink:Alpha(f.Ink,.58));
            }
        }
    }
    void Scale(ClockFrame f,string label,double y,double value,int cycle,int majorStep,bool twelve) {
        const double center=129,pitch=12;
        f.Label(label,6,y+8,10,f.Dim,TextAlignment.Left);
        f.Dc.PushClip(new RectangleGeometry(new Rect(40,y,178,25)));
        f.Dc.PushTransform(label=="S"?seconds:label=="M"?minutes:hours);
        int active=(int)Math.Floor(value);
        for(int i=active-8;i<=active+8;i++) {
            int wrapped=(i%cycle+cycle)%cycle;
            double x=center+(i-value)*pitch;
            bool major=wrapped%majorStep==0;
            Stroke(f,major?f.Dim:f.Faint,major?1.6:1,new Point(x,y+12),new Point(x,y+(major?3:7)));
            if(major) f.Label((twelve && wrapped==0?12:wrapped).ToString("00"),x,y+20,10,f.Dim);
        }
        f.Dc.Pop();
        Stroke(f,f.Ink,1.6,new Point(center,y),new Point(center,y+15));
        f.Dc.Pop();
        int current=active%cycle;
        f.Label((twelve && current==0?12:current).ToString("00"),234,y+8,12,f.Ink,TextAlignment.Right);
    }
}
