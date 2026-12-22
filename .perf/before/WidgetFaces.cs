using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

partial class Board {
    public bool WideDate;

    static readonly Brush track=new SolidColorBrush(Color.FromArgb(45,255,255,255));
    static readonly Brush matte=new SolidColorBrush(Color.FromArgb(239,24,27,31));
    static readonly Brush glass=new LinearGradientBrush(new GradientStopCollection {
        new GradientStop(Color.FromArgb(128,80,91,98),0),
        new GradientStop(Color.FromArgb(159,35,40,48),.36),
        new GradientStop(Color.FromArgb(148,13,18,25),1)
    },58);
    static readonly Pen seam=new Pen(track,1);
    static readonly Pen rim=new Pen(new SolidColorBrush(Color.FromArgb(104,255,255,255)),1);

    void Widgets() {
        double height=OnlyWidgets?ActualHeight:ActualHeight*Config.Header;
        var now=DateTime.Now;
        if(Sample==TypeSample) {
            Text("Aa",ActualWidth*.5,height*.5,height*.63,white,ActualWidth*.8);
            return;
        }
        if(Sample>0) {
            Face(Sample,0,ActualWidth,height,Sample==WidgetLayout.Music || WideDate,now);
            return;
        }
        double barHeight=height*Config.Bar.Fraction(Config.Header)/Config.Header;
        height-=barHeight;
        dc.PushTransform(new TranslateTransform(0,barHeight));
        int slots=Config.Widgets.Length;
        double cell=ActualWidth/slots;
        for(int slot=0;slot<slots;slot++) {
            int type=Config.Widgets[slot];
            if(type==0 || type==WidgetLayout.Tail) continue;
            int span=WidgetLayout.Width(Config.Widgets,slot);
            double x=slot*cell,w=cell*span;
            if(Config.WidgetFinish!=2 && !IsClock(type) && type!=2 && type!=3 && type!=WidgetLayout.Music) {
                dc.DrawRectangle(Config.WidgetFinish==1?matte:glass,null,new Rect(x,0,w,height));
                dc.DrawLine(rim,new Point(x,.5),new Point(x+w,.5));
                dc.DrawLine(seam,new Point(x,height-.5),new Point(x+w,height-.5));
                if(slot>0) dc.DrawLine(seam,new Point(x,0),new Point(x,height));
            }
            var alignment=slot==0?TextAlignment.Left:
                slot+span==slots?TextAlignment.Right:TextAlignment.Center;
            Face(type,x,w,height,span==2,now,alignment,slot,barHeight);
        }
        dc.Pop();
    }

    void Face(int type,double x,double w,double h,bool wide,DateTime now,
        TextAlignment alignment=TextAlignment.Center,int slot=0,double top=0) {
        dc.PushClip(new RectangleGeometry(new Rect(x,0,w,h)));
        double mid=x+w/2;
        switch(type) {
            case 1:
            case WidgetLayout.Analog:
                clockSlots[clockCount++]=new ClockSlot(slot,type,new Rect(x,top,w,h),alignment);
                break;
            case 2:
                DateAreas[slot]=new Rect(x,top,w,h);
                DrawDate(slot,x,w,h,wide,now.Date);
                break;
            case 3:
                performanceAreas[performanceCount++]=new Rect(x,top,w,h);
                break;
            case WidgetLayout.Music:
                var area=new Rect(x,top,w,h);
                musicAreas.Add(area);
                MusicWidget.AddTargets(Buttons,area,CompactMusic(area));
                break;
            case WidgetLayout.Pet:
                PetAreas.Add(new Rect(x,top,w,h));
                if(!OriginalPet) {
                    double scale=Math.Min(w/384,h/320);
                    dc.DrawImage(PetThumbnail,new Rect(mid-192*scale,(h-320*scale)/2,384*scale,320*scale));
                }
                break;
        }
        dc.Pop();
    }
}
