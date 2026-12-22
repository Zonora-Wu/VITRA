using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// 7paws revision 6aae51665d099b1f9db40452e40f15f68e34a4fb.
// tools/render-7paws.html uses the upstream renderer to produce this transparent atlas.
static class PetAnimation {
    public const int Width=384,Height=320;
    static readonly BitmapSource[] frames=new BitmapSource[42];
    static ImageDrawing drawing;
    static int current=-1;
    static double lastStrike=-1000;
    static bool leftPaw;
    static double lastMove=double.NegativeInfinity;
    static int gaze;
    public static void MouseMoved(double now,double x,double y) {
        lastMove=now;
        int col=x<-.25?0:x>.25?2:1;
        int row=y<-.25?0:y>.25?2:1;
        gaze=row*6+col*2;
    }

    public static ImageDrawing Drawing {
        get {
            if(drawing==null) {
                string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","7paws","pet.png");
                var atlas=new BitmapImage();
                atlas.BeginInit();
                atlas.CacheOption=BitmapCacheOption.OnLoad;
                atlas.UriSource=new Uri(path);
                atlas.EndInit();
                atlas.Freeze();
                for(int i=0;i<frames.Length;i++) {
                    var crop=new CroppedBitmap(atlas,new Int32Rect(i%6*Width,i/6*Height,Width,Height));
                    crop.Freeze();
                    frames[i]=crop;
                }
                drawing=new ImageDrawing(frames[0],new Rect(0,0,Width,Height));
            }
            return drawing;
        }
    }
    public static void Strike(double now,bool left) {
        if(!Board.Config.PetKeyboard) return;
        lastStrike=now;
        leftPaw=left;
    }
    public static int Interval(double now) { return now-lastStrike<270?40:Board.Config.PetMouse?65:250; }
    public static void Update(double now) {
        if(drawing==null) return;
        double age=now-lastStrike;
        int frame;
        if(Board.Config.PetKeyboard && age<240) frame=(leftPaw?6:12)+Math.Min(5,(int)(age/40));
        else if(Board.Config.PetMouse && now-lastMove<1600) frame=24+gaze+(int)(now/160%2);
        else {
            int phase=(int)(now/250%10);
            double idle=now-Math.Max(lastMove,lastStrike);
            frame=(Board.Config.PetSleepMinutes>0 && idle>=Board.Config.PetSleepMinutes*60000.0?18:0)+Math.Min(phase,10-phase);
        }
        if(current==frame) return;
        drawing.ImageSource=frames[frame];
        current=frame;
    }
}
