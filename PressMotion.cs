using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

// Record transitions at raw-input time, including taps shorter than one render frame.
sealed class PressMotion {
    const double Travel=62,Return=176;
    static readonly Dictionary<int,PressMotion> switches=new Dictionary<int,PressMotion>();
    static double animateUntil;
    static bool pending;
    bool down;
    double began=double.NegativeInfinity,from,released=double.NegativeInfinity;
    public static PressMotion For(int code) {
        PressMotion motion;
        if(!switches.TryGetValue(code,out motion)) {
            motion=new PressMotion();
            motion.Change(code!=255 && Desktop.HeldPhysical(code),Board.Now);
            switches.Add(code,motion);
        }
        return motion;
    }
    public static void Capture(double now) {
        foreach(var pair in switches) {
            bool held=pair.Key!=255 && Desktop.HeldPhysical(pair.Key);
            pair.Value.Change(held,now);
        }
    }
    public void Change(bool held,double now) {
        if(held==down) return;
        down=held;
        if(held) {
            from=Depth(now);
            began=now;
            released=double.PositiveInfinity;
            animateUntil=Math.Max(animateUntil,now+Travel);
        } else {
            released=Math.Max(now,began+Travel);
            animateUntil=Math.Max(animateUntil,released+Return);
        }
        pending=true;
    }
    public static bool Active(double now) {
        if(!pending) return false;
        // Render one last frame at exactly the resting or held position.
        pending=now<animateUntil;
        return true;
    }
    public double Depth(double now) {
        if(now<began+Travel) {
            double t=1-(now-began)/Travel;
            return 1-(1-from)*t*t*t;
        }
        if(now<released) return 1;
        if(now>=released+Return) return 0;
        double remaining=1-(now-released)/Return;
        return remaining*remaining*(3.55*remaining-2.55);
    }
}

sealed class PressTransforms {
    sealed class Binding {
        public PressMotion Motion;
        public Point Center;
        public double Unit,Shrink;
        public readonly MatrixTransform Transform=new MatrixTransform();
        public void Update(double now) {
            double depth=Motion.Depth(now);
            double inset=depth*Shrink;
            var matrix=new Matrix(1-inset,0,0,1-inset,Center.X*inset,Center.Y*inset+Unit*.078*depth);
            if(Transform.Matrix!=matrix) Transform.Matrix=matrix;
        }
    }
    readonly List<Binding> keys=new List<Binding>();
    int count;
    public void Clear() {count=0;}
    public MatrixTransform Bind(int code,Point center,double unit,double shrink) {
        if(count==keys.Count) keys.Add(new Binding());
        var key=keys[count++];
        key.Motion=PressMotion.For(code);
        key.Center=center;key.Unit=unit;key.Shrink=shrink;
        key.Update(Board.Now);
        return key.Transform;
    }
    public void Update(double now) {
        for(int i=0;i<count;i++) keys[i].Update(now);
    }
}
