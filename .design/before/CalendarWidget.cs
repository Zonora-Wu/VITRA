using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

public enum CalendarStyle { Mono, Orbit, Matrix, Linear }
public class CalendarSettings {
    public CalendarStyle Style;
    public bool English,Sunday,Monthly,Lunar,Festivals=true,Terms=true,Year=true,Month=true,Weekday=true,Motion=true;
}

partial class Board {
    public bool LiveDatePreview;
    public readonly Rect[] DateAreas=new Rect[4];
    readonly Rect[] oldDates=new Rect[4];
    readonly int[] offsets=new int[4],scroll=new int[4],movement=new int[4];
    static readonly Brush softDate=new SolidColorBrush(Color.FromArgb(165,255,255,255));
    static readonly Brush faintDate=new SolidColorBrush(Color.FromArgb(61,255,255,255));
    static readonly ChineseLunisolarCalendar lunar=new ChineseLunisolarCalendar();
    static readonly string[] terms="小寒 大寒 立春 雨水 惊蛰 春分 清明 谷雨 立夏 小满 芒种 夏至 小暑 大暑 立秋 处暑 白露 秋分 寒露 霜降 立冬 小雪 大雪 冬至".Split();
    static readonly string[] enTerms="Minor Cold|Major Cold|Spring Begins|Rain Water|Insects Awaken|Spring Equinox|Clear and Bright|Grain Rain|Summer Begins|Grain Buds|Grain in Ear|Summer Solstice|Minor Heat|Major Heat|Autumn Begins|End of Heat|White Dew|Autumn Equinox|Cold Dew|Frost Descent|Winter Begins|Minor Snow|Major Snow|Winter Solstice".Split('|');
    internal int MonthOffset(int slot) {return offsets[slot];}
    public void ResetDates() {
        Array.Clear(offsets,0,4);Array.Clear(scroll,0,4);Array.Clear(movement,0,4);
    }
    public void BrowseDate(int slot,int delta) {
        int old=offsets[slot];
        if(delta==0) {offsets[slot]=0;scroll[slot]=0;}
        else {
            scroll[slot]+=delta;
            int month=DateTime.Today.Year*12+DateTime.Today.Month-1;
            offsets[slot]=Math.Max(1902*12-month,Math.Min(2100*12-1-month,old-scroll[slot]/120));
            scroll[slot]%=120;
        }
        if(old!=offsets[slot]) {movement[slot]=Math.Sign(offsets[slot]-old);RefreshWidgets();}
    }
    internal static string DayNote(DateTime d,CalendarSettings s) {
        string note="";
        bool en=s.English;
        if(s.Festivals) {
            switch(d.Month*100+d.Day) {
                case 101:note=en?"New Year":"元旦";break;
                case 501:note=en?"Labour Day":"劳动节";break;
                case 1001:note=en?"National Day":"国庆节";break;
                case 1225:note=en?"Christmas":"圣诞节";break;
            }
        }
        if(s.Terms) {
            int term=CalendarTerms.Index(d);
            if(term>=0) note+=(note==""?"":" · ")+(en?enTerms:terms)[term];
        }
        if((s.Lunar || s.Festivals) && d>=lunar.MinSupportedDateTime && d<=lunar.MaxSupportedDateTime) {
            int m=lunar.GetMonth(d),day=lunar.GetDayOfMonth(d),leap=lunar.GetLeapMonth(lunar.GetYear(d));
            bool extra=m==leap;
            if(leap>0 && m>=leap) m--;
            string festival="";
            if(s.Festivals && !extra) switch(m*100+day) {
                case 101:festival=en?"Spring Festival":"春节";break;
                case 115:festival=en?"Lantern Festival":"元宵";break;
                case 505:festival=en?"Dragon Boat":"端午";break;
                case 815:festival=en?"Mid-Autumn":"中秋";break;
                case 909:festival=en?"Double Ninth":"重阳";break;
            }
            if(festival!="") note+=(note==""?"":" · ")+festival;
            if(s.Lunar) {
                string digits="一二三四五六七八九十";
                string date=day==20?"二十":day==30?"三十":"初十廿"[(day-1)/10].ToString()+digits[(day-1)%10];
                note+=(note==""?"":" · ")+(en?"Lunar "+(extra?"Leap ":"")+m+"/"+day:
                    (extra?"闰":"")+"正二三四五六七八九十冬腊"[m-1]+"月"+date);
            }
        }
        return note;
    }
    void DrawDate(int slot,double x,double width,double height,bool wide,DateTime today) {
        var s=Config.Dates;
        DateTime d=today.AddMonths(offsets[slot]);
        double w=wide?360:190;
        double scale=Math.Min(width/w,height/120);
        if(scale<=0) return;
        DateAreas[slot]=new Rect(x+(width-scale*w)/2,DateAreas[slot].Y+(height-scale*120)/2,scale*w,scale*120);
        dc.PushTransform(new MatrixTransform(scale,0,0,scale,x+(width-scale*w)/2,(height-scale*120)/2));
        var inv=CultureInfo.InvariantCulture;
        string month=s.Month?(s.English?d.ToString("MMM",inv).ToUpperInvariant():d.Month+"月"):"";
        string title=(month+(s.Year?"   "+d.Year:"")).Trim();
        string week=s.Weekday?(s.English?d.ToString("dddd",inv).ToUpperInvariant():"星期"+"日一二三四五六"[(int)d.DayOfWeek]):"";
        string note=DayNote(d,s);
        string caption=(week+(week!="" && note!=""?"   ·   ":"")+note).Trim();
        int days=DateTime.DaysInMonth(d.Year,d.Month);
        int shift=movement[slot];movement[slot]=0;
        switch(s.Style) {
            case CalendarStyle.Orbit:
                DateOrbit(d,days,w,wide,title,week,note);break;
            case CalendarStyle.Matrix:
                DateMatrix(d,today,w,wide,caption,s);break;
            case CalendarStyle.Linear:
                DateLinear(d,w,wide,title,caption,s.Motion?shift:0);break;
            default:
                double center=wide?72:w/2;
                Text(title,center,14,15,softDate,128);
                Text(d.ToString("dd"),center,58,82,white,128);
                Text(caption,center,105,14,white,wide?134:179);
                if(wide) DateGrid(d,days,s);
                break;
        }
        dc.Pop();
    }
    void DateGrid(DateTime d,int days,CalendarSettings s) {
        int start=s.Sunday?0:1;
        int pad=((int)new DateTime(d.Year,d.Month,1).DayOfWeek+7-start)%7;
        for(int i=0;i<7;i++) {
            int day=(start+i)%7;
            Text((s.English?"SMTWTFS":"日一二三四五六")[day].ToString(),161+i*29,10,11,softDate,19);
        }
        for(int i=0;i<days;i++) {
            int n=pad+i;
            double px=161+n%7*29,py=28+n/7*15.5;
            if(i+1==d.Day) dc.DrawEllipse(null,new Pen(white,1),new Point(px,py),7.6,7.6);
            Text((i+1).ToString(),px,py,11.5,((n+start)%7==0 || (n+start)%7==6) && i+1!=d.Day?softDate:white,15);
        }
    }
    void DateOrbit(DateTime d,int days,double w,bool wide,string title,string week,string note) {
        double cx=wide?83:w/2;
        for(int i=0;i<days;i++) {
            double a=i*Math.PI*2/days,dx=Math.Sin(a),dy=-Math.Cos(a);
            if(i==d.Day-1) dc.DrawEllipse(white,null,new Point(cx+50*dx,60+50*dy),3.6,3.6);
            else dc.DrawLine(new Pen(i<d.Day?white:faintDate,2),new Point(cx+47*dx,60+47*dy),new Point(cx+53*dx,60+53*dy));
        }
        Text(d.ToString("dd"),cx,wide?54:58,wide?54:43,white,63);
        if(wide) {
            Text(d.Day+" / "+days,cx,83,12,softDate,58);
            Text(title,248,29,18,softDate,174);
            Text(week,248,60,32,white,177);
            Text(note,248,91,15,softDate,181);
        } else {
            Text(title,cx,31,10.5,softDate,55);
            Text(week,cx,note==""?85:80,11,white,60);
            Text(note,cx,92,9,softDate,47);
        }
    }
    void DateMatrix(DateTime d,DateTime today,double w,bool wide,string caption,CalendarSettings s) {
        int total=s.Monthly?DateTime.DaysInMonth(d.Year,d.Month):(DateTime.IsLeapYear(d.Year)?366:365);
        int n=s.Monthly?d.Day:d.DayOfYear;
        int cols=s.Monthly?(wide?16:11):(wide?46:31);
        int rows=(total+cols-1)/cols;
        double pitch=Math.Min((w-14)/cols,67.0/rows);
        double left=(w-pitch*(cols-1))/2,top=59-pitch*(rows-1)/2;
        string stamp=(s.Year?d.Year+" / ":"")+(s.Month?d.ToString("MM")+" / ":"")+d.ToString("dd");
        Text(stamp,9,12,14,white,w*.57,TextAlignment.Left);
        Text((100.0*n/total).ToString("0.#")+"%",w-9,12,15,white,w*.32,TextAlignment.Right);
        Brush current=white;
        if(s.Motion && d==today && (Sample==0 || LiveDatePreview) && SystemParameters.ClientAreaAnimation) {
            var dot=new SolidColorBrush(Colors.White);
            dot.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(1,.45,TimeSpan.FromSeconds(1.1)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
            current=dot;
        }
        for(int i=0;i<total;i++) {
            double r=pitch*(i==n-1?.46:.305);
            dc.DrawEllipse(i==n-1?current:i<n?white:faintDate,null,new Point(left+i%cols*pitch,top+i/cols*pitch),r,r);
        }
        Text(caption,9,106,12,softDate,w*.59,TextAlignment.Left);
        Text(n+" / "+total,w-9,106,12,white,w*.31,TextAlignment.Right);
    }
    void DateLinear(DateTime d,double w,bool wide,string title,string caption,int shift) {
        double cx=w/2,pitch=wide?31:27;
        int side=wide?5:3;
        Text(title,cx,13,15,softDate,w-16);
        dc.PushClip(new RectangleGeometry(new Rect(0,26,w,62)));
        var move=new TranslateTransform();
        if(shift!=0 && SystemParameters.ClientAreaAnimation)
            move.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(shift*pitch,0,TimeSpan.FromMilliseconds(270)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        dc.PushTransform(move);
        for(int i=-side;i<=side;i++) {
            double px=cx+i*pitch;
            dc.PushOpacity(Math.Max(.14,1-Math.Abs(i)*.8/side));
            if(i!=0) dc.DrawLine(new Pen(white,1.2),new Point(px,34),new Point(px,49));
            for(int j=1;i<side && j<4;j++) {
                double tick=px+j*pitch/4;
                dc.DrawLine(new Pen(softDate,.8),new Point(tick,43),new Point(tick,49));
            }
            Text(d.AddDays(i).ToString("dd"),px,68,i==0?27:16,white,pitch*.91);
            dc.Pop();
        }
        dc.Pop();dc.Pop();
        dc.DrawRectangle(white,null,new Rect(cx-1,27,2,24));
        Text(caption,cx,103,14,white,w-14);
    }
}
