using System;
using System.Windows;
using System.Windows.Media;
using System.Linq;

sealed class MonoPerformance : GridPerformance {
    protected override void Cell(PerformanceFrame f,int i) {
        var m=f.Items[i];
        f.HardwareLabel(i,-38);
        bool smallUnit=m.Unit=="%" || m.Temperature;
        f.Label(smallUnit?f.Text(i):m.Number(f.Value(i)),0,smallUnit?-2:-7,smallUnit?37:36,f.Color(i),94);
        if(!smallUnit && !double.IsNaN(f.Value(i))) f.Label(m.Unit,0,17,12,f.Dim,92);
        f.Label(f.Extra(i),0,39,15,f.ExtraInk(i),90);
    }
}
sealed class RingPerformance : GridPerformance {
    protected override void Cell(PerformanceFrame f,int i) {
        var c=new Point(0,-11);
        Arc(f,c,38,0,1,6,f.Track);
        Arc(f,c,38,0,f.Positions[i],6,f.Color(i));
        f.Label(f.Text(i),0,f.Extra(i).Length>0?-19:-11,20,f.Ink,60);
        f.Label(f.Extra(i),0,1,13,f.ExtraInk(i),52);
        f.HardwareLabel(i,45);
    }
}
sealed class GaugePerformance : GridPerformance {
    protected override void Cell(PerformanceFrame f,int i) {
        var m=f.Items[i];
        var c=new Point(0,4);
        double limit=f.Limit(m);
        Arc(f,c,44,-.29,.58,3,f.Track);
        for(int j=0;j<=40;j++) {
            double turn=-.29+j*.58/40;
            var shade=m.Load || m.Temperature?(j*2.5>=limit?PerformanceFrame.Hot:j*2.5>=limit*.85?PerformanceFrame.Warm:f.Dim):f.Dim;
            f.Dc.DrawLine(new Pen(shade,j%5==0?1.6:.7),Polar(c,j%5==0?34:39,turn),Polar(c,44,turn));
        }
        if(!double.IsNaN(f.Value(i))) {
            f.Dc.DrawLine(new Pen(f.Color(i),2),c,Polar(c,33,-.29+.58*f.Positions[i]));
            f.Dc.DrawEllipse(f.Color(i),null,c,3,3);
        }
        f.Label(m.Key,0,-50,14,f.Dim,90);
        f.Label(f.Text(i),0,24,20,f.Ink,92);
        string range=f.Settings.Details && (m.Load || m.Temperature)?"<"+m.Format(limit*.85):"";
        string extra=f.Extra(i);
        if(extra.Length>0 && range.Length>0) {
            f.Label(extra,-3,46,12,f.ExtraInk(i),44,TextAlignment.Right);
            f.Label(range,3,46,12,f.Dim,44,TextAlignment.Left);
        } else f.Label(extra+range,0,46,12,f.ExtraInk(i),92);
    }
}
sealed class LinearPerformance : PerformanceFace {
    public override void Draw(PerformanceFrame f) {
        double step=Math.Min(66,150.0/f.Count);
        for(int i=0;i<f.Count;i++) {
            double y=84+step*(i-(f.Count-1)/2.0);
            double size=Math.Min(18,step*.48);
            f.Label(f.Items[i].Key,14,y-6,size,f.Ink,83,TextAlignment.Left);
            f.Label(f.Extra(i),196,y-6,size*.86,f.ExtraInk(i),96,TextAlignment.Right);
            f.Label(f.Text(i),306,y-6,size,f.Color(i),96,TextAlignment.Right);
            double height=Math.Min(8,step*.18);
            int count=f.Settings.Segments?40:1;
            double pitch=292.0/count;
            for(int j=0;j<count;j++) {
                double w=pitch-(count>1?2:0);
                double filled=Math.Max(0,Math.Min(1,f.Positions[i]*count-j));
                var rect=new Rect(14+j*pitch,y+step*.2,w,height);
                f.Dc.DrawRoundedRectangle(f.Track,null,rect,1.5,1.5);
                rect.Width*=filled;
                if(filled>0) f.Dc.DrawRoundedRectangle(f.Color(i),null,rect,1.5,1.5);
            }
        }
    }
}
sealed class MatrixPerformance : PerformanceFace {
    public override void Draw(PerformanceFrame f) {
        double step=Math.Min(65,150.0/f.Count);
        double pitch=Math.Min(f.HasExtras?5.65:7.5,step/6.1);
        for(int i=0;i<f.Count;i++) {
            double y=84+step*(i-(f.Count-1)/2.0);
            f.Label(f.Items[i].Key,10,y,15,f.Accent,f.HasExtras?48:61,TextAlignment.Left);
            f.Label(f.Extra(i),249,y,13,f.ExtraInk(i),60,TextAlignment.Right);
            f.Label(f.Text(i),310,y,16,f.Accent,f.HasExtras?54:68,TextAlignment.Right);
            int active=(int)Math.Round(f.Positions[i]*100);
            for(int j=0;j<100;j++) {
                var p=new Point((f.HasExtras?124:157)+(j/5-9.5)*pitch,y+(2-j%5)*pitch);
                double r=pitch*.37;
                var ink=j<active?f.Accent:f.Track;
                if(f.Settings.RoundDots) f.Dc.DrawEllipse(ink,null,p,r,r);
                else f.Dc.DrawRectangle(ink,null,new Rect(p.X-r,p.Y-r,2*r,2*r));
            }
        }
    }
}
sealed class OrbitPerformance : PerformanceFace {
    static readonly string[] colors={"#479AEB","#28B895","#B38BE5","#E7A33D","#DF7199"};
    public override void Draw(PerformanceFrame f) {
        var center=new Point(83,84);
        double step=Math.Min(12,39.0/Math.Max(1,f.Count-1));
        for(int i=0;i<f.Count;i++) {
            double r=69-step*i;
            Brush ink=i==0?f.Accent:ClockFace.Paint(colors[i-1],f.Ink);
            Arc(f,center,r,0,1,step*.65,f.Track);
            Arc(f,center,r,0,f.Positions[i],step*.65,ink);
            double y=84+Math.Min(34,146.0/f.Count)*(i-(f.Count-1)/2.0);
            f.Dc.DrawEllipse(ink,null,new Point(174,y),3,3);
            f.Label(f.Items[i].Key,183,y,14,f.Dim,f.HasExtras?36:54,TextAlignment.Left);
            f.Label(f.Extra(i),265,y,12,f.ExtraInk(i),42,TextAlignment.Right);
            f.Label(f.Text(i),313,y,16,f.Ink,f.HasExtras?43:68,TextAlignment.Right);
        }
        int primary=f.Settings.Primary;
        f.Label(f.Items[primary].Key,83,74,12,f.Dim,48);
        f.Label(f.Text(primary),83,92,20,f.Color(primary),49);
    }
}
sealed class TerminalPerformance : PerformanceFace {
    public override void Draw(PerformanceFrame f) {
        double step=Math.Min(36,144.0/f.Count);
        for(int i=0;i<f.Count;i++) {
            double y=84+step*(i-(f.Count-1)/2.0);
            f.Label(f.Items[i].Key,9,y,15,f.Accent,66,TextAlignment.Left);
            if(f.Settings.Bars) {
                int n=(int)Math.Round(f.Positions[i]*9);
                string bar="["+new string('#',n)+new string('-',9-n)+"]";
                f.Label(bar,122,y,14,f.Accent,88);
            }
            f.Label(f.Text(i),f.HasExtras?232:311,y,15,f.Accent,f.Settings.Bars?62:110,TextAlignment.Right);
            f.Label(f.Extra(i),311,y,13,f.ExtraInk(i),72,TextAlignment.Right);
        }
    }
}
sealed class GraphPerformance : PerformanceFace {
    public override void Draw(PerformanceFrame f) {
        double duration=f.Settings.Seconds*1000.0;
        bool compact=f.Count>3;
        int columns=compact?2:1;
        double step=140.0/((f.Count+columns-1)/columns);
        double start=f.Now-duration;
        // Use the same local coordinates for a retained update and a full redraw.
        double origin=f.Scroll==null?start:f.History.Latest.Time-duration;
        for(int i=0;i<f.Count;i++) {
            var m=f.Items[i];
            double y=7+(i/columns)*step;
            double left=compact?29+(i%2)*157:110;
            double right=compact?left+121:306;
            double max=0,sum=0;
            int n=0;
            foreach(var sample in f.History.Samples) {
                double value=sample[m.Key];
                if(sample.Time<start || double.IsNaN(value)) continue;
                sum+=value;max=Math.Max(max,value);n++;
            }
            double ceiling=m.Load || m.Temperature || m.Unit=="%"?Math.Max(100,max):Math.Max(1,max);
            double bottom=y+step-(compact && f.Settings.Details?15:5);
            double top=y+(compact?15:f.Settings.Details?16:2);
            if(compact) {
                f.Label(m.Key,left-19,y+5,11,f.Dim,f.HasExtras?39:57,TextAlignment.Left);
                f.Label(f.Extra(i),right-51,y+5,11,f.ExtraInk(i),45,TextAlignment.Right);
                f.Label(f.Text(i),right,y+5,12,f.Color(i),f.HasExtras?46:76,TextAlignment.Right);
            } else {
                double mid=y+step*.5;
                f.Label(m.Key,9,mid-11,13,f.Dim,69,TextAlignment.Left);
                f.Label(f.Text(i),9,mid+8,19,f.Color(i),69,TextAlignment.Left);
                f.Label(f.Extra(i),left,y+6,12,f.ExtraInk(i),58,TextAlignment.Left);
            }
            if(f.Settings.Details) {
                double statsY=compact?bottom+7:y+6;
                double span=compact?70:f.HasExtras?67:98;
                f.Label("AVG "+(n==0?"N/A":m.Format(sum/n)),right-span,statsY,compact?9:10,f.Dim,span-4,TextAlignment.Right);
                f.Label("MAX "+(n==0?"N/A":m.Format(max)),right,statsY,compact?9:10,f.Dim,span-4,TextAlignment.Right);
            }
            if(n>0) f.Label(m.Number(ceiling),left-3,top+3,9,f.Dim,compact?19:29,TextAlignment.Right);
            f.Dc.DrawLine(new Pen(f.Track,1),new Point(left,bottom),new Point(right,bottom));
            f.Dc.DrawLine(new Pen(f.Track,1),new Point(left,top),new Point(left,bottom));
            var line=new StreamGeometry();
            Point? last=null;
            using(var path=line.Open()) {
                foreach(var sample in f.History.Samples) {
                    if(sample.Time<start) continue;
                    double value=sample[m.Key];
                    if(double.IsNaN(value)) {last=null;continue;}
                    var p=new Point(left+(right-left)*(sample.Time-origin)/duration,bottom-(bottom-top)*value/ceiling);
                    if(last.HasValue) path.LineTo(p,true,false);
                    else path.BeginFigure(p,false,false);
                    last=p;
                }
            }
            line.Freeze();
            if(f.Scroll!=null) f.Dc.PushTransform(f.Scroll);
            f.Dc.DrawGeometry(null,new Pen(f.Color(i),1.4),line);
            if(last.HasValue) f.Dc.DrawEllipse(f.Color(i),null,last.Value,2,2);
            if(f.Scroll!=null) f.Dc.Pop();
        }
        for(int col=0;col<columns;col++) {
            double x=compact?29+157*col:110;
            f.Label("-"+f.Settings.Seconds+"s",x,156,11,f.Dim,48);
            f.Label("0s",x+(compact?121:196),156,11,f.Dim,32,TextAlignment.Right);
        }
    }
}
