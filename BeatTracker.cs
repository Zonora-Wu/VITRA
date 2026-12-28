using System;

// Only transient rises in the shared loopback spectrum create a beat.
// The fixed ring stores onset time, intensity and spectral position, never samples.
sealed class BeatTracker {
    internal struct Beat {public double Time,Strength,Position; public int Serial;}
    readonly Beat[] beats=new Beat[32];
    readonly double[] previous=new double[12];
    AudioBlock seen;
    double baseline,last=-100;
    int serial;
    internal int Count {get;private set;}
    internal Beat At(int back){return beats[(serial-1-back)&31];}
    internal bool HasNewBlock {get {var b=AudioAnalyzer.Shared.RecentBlock;return b!=null && b!=seen;}}
    internal bool Active(LightingLayer layer,double now){return Count>0 && WaterHistory.Age(layer,now-last)<1;}
    internal void Clear() {
        if(seen==null && Count==0) return;
        seen=null;Count=serial=0;baseline=0;last=-100;
        Array.Clear(previous,0,previous.Length);
    }
    internal void Update(AudioBlock block,double now) {
        if(block==null || block==seen) return;
        if(seen!=null && block.Time-seen.Time>450) Clear();
        seen=block;
        double flux=0,total=0,moment=0;
        for(int i=0;i<previous.Length;i++) {
            double level=block.Level(i,previous.Length,1);
            double rise=Math.Max(0,level-previous[i]);
            previous[i]=level;
            flux+=rise*(i<4?1.6:.72);
            moment+=rise*(i+.5);
            total+=rise;
        }
        double threshold=Math.Max(.25,baseline*1.65);
        baseline+=(flux-baseline)*.14;
        if(flux<threshold || now-last<.145 || Math.Max(block.Rms[0],block.Rms[1])<.002) return;
        last=now;
        beats[serial&31]=new Beat{Time=now,Strength=Math.Min(1,.26+flux*.38),Position=moment/(12*total),Serial=serial};
        serial++;Count=Math.Min(beats.Length,Count+1);
    }
}
