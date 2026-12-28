using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class ControlCenter {
    void VerifyWater(Action<bool,string> assert,IntPtr device,KeyboardLayout layout) {
        var engine=new LightingEngine();
        var profile=new LightingProfile();
        var layer=profile.Layers[0];
        layer.Effect=LightingEffect.Water;layer.WaterDefaults();
        var keys=Desktop.Devices[device];
        keys.Add(65);engine.CaptureInput(profile,1);
        engine.CaptureInput(profile,1.02);
        assert(engine.Waves.Count==1,"hold does not repeat");
        assert(engine.Waves.Active(profile,1.02) && !engine.Waves.Active(profile,4.21),"wave clock lifetime");
        layer.Enabled=false;
        assert(!engine.Waves.Active(profile,1.02),"disabled wave clock");
        layer.Enabled=true;
        keys.Clear();engine.CaptureInput(profile,1.03);
        keys.Add(65);keys.Add(72);engine.CaptureInput(profile,1.08);
        assert(engine.Waves.Count==3 && engine.Waves.At(0).Time==1 && engine.Waves.At(1).Time==1.08,"independent waves");
        keys.Clear();engine.Render(profile,1.22,.016);
        assert(engine.Waves.Count==3 && engine.Animate(profile,1.22),"release preserves waves");
        assert(WaterField.Fade(0)==1 && WaterField.Fade(1)==0,"fade endpoints");
        for(int i=1;i<=100;i++) assert(WaterField.Fade(i*.01)<WaterField.Fade((i-1)*.01),"gradual fade");
        var water=new WaterField();
        var visual=new DrawingVisual();
        var points=new Point[84];
        for(int i=0;i<84;i++)points[i]=new Point(40+40*Keycap.All[i].X,40+40*Keycap.All[i].Y);
        var viewport=new Rect(40,40,640,240);
        for(int mode=0;mode<6;mode++){
            layer.WaterColor=mode;
            using(var dc=visual.RenderOpen()) water.Draw(dc,profile,viewport,40,points,engine);
            var bitmap=new RenderTargetBitmap(720,320,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var data=new int[720*320];
            bitmap.CopyPixels(data,720*4,0);
            int lit=0;
            for(int i=0;i<data.Length;i++) if(data[i]!=0) {
                lit++;
                if(i/720<40 || i/720>=280) throw new Exception("wave crossed keyboard boundary");
            }
            assert(lit>1000,"continuous field");
            string imagePath=Environment.GetEnvironmentVariable("VITRA_WATER_PREVIEW");
            if(mode==0 && !String.IsNullOrEmpty(imagePath)) {
                var scene=new DrawingVisual();
                using(var dc=scene.RenderOpen()) {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,24,33)),null,new Rect(0,0,720,320));
                    dc.DrawImage(bitmap,new Rect(0,0,720,320));
                    for(int i=0;i<Keycap.All.Count;i++) {
                        var key=Keycap.All[i];
                        var label=new FormattedText(key.Label,System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),12,Brushes.White,2);
                        Point center=points[i];
                        dc.DrawText(label,new Point(center.X-label.Width/2,center.Y-label.Height/2));
                    }
                }
                var result=new RenderTargetBitmap(1440,640,192,192,PixelFormats.Pbgra32);
                result.Render(scene);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(result));
                using(var stream=System.IO.File.Create(imagePath)) encoder.Save(stream);
            }
        }
        foreach(var effect in new[]{LightingEffect.Sonar,LightingEffect.Frost,LightingEffect.Comet,LightingEffect.Wake,
            LightingEffect.Aurora,LightingEffect.Ember,LightingEffect.Curtain,LightingEffect.Impact,
            LightingEffect.Domino,LightingEffect.Fingertip,LightingEffect.Sparks,LightingEffect.Pulse}) {
            layer.Enabled=true;layer.Effect=effect;
            layer.WaterDefaults();
            var reaction=new LightingEngine();
            reaction.CaptureInput(profile,1);
            reaction.Waves.Add(layout.Find(65).Physical,1);
            reaction.Waves.Add(layout.Find(65).Physical,1.08);
            reaction.Waves.Add(layout.Find(72).Physical,1.08);
            int previous=-1;
            foreach(double time in new[]{1.22,1.47,15.0}) {
                reaction.Render(profile,time,.016);
                if(layer.Audio && time<2) {
                    // An isolated calibration impulse exercises the FFT without playing audio.
                    var samples=new NAudio.Dsp.Complex[AudioBlock.Size];
                    samples[1024].X=1;
                    var block=new AudioBlock(samples,new NAudio.Dsp.Complex[AudioBlock.Size],48000,1,0);
                    reaction.Beats.Clear();
                    reaction.Beats.Update(block,1.08);
                    reaction.Beats.Update(block,1.09);
                    assert(reaction.Beats.Count==1,"one onset per audio block");
                }
                if(time==15 && effect==LightingEffect.Aurora) layer.Enabled=false;
                using(var dc=visual.RenderOpen()) water.Draw(dc,profile,viewport,40,points,reaction);
                var bitmap=new RenderTargetBitmap(720,320,96,96,PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var data=new int[720*320];
                bitmap.CopyPixels(data,720*4,0);
                int lit=0;
                for(int i=0;i<data.Length;i++) if(data[i]!=0) {
                    lit++;
                    if(i/720<40 || i/720>=280) throw new Exception("screen effect clip "+effect);
                }
                if(time==15) assert(lit==0 && (layer.Audio || !reaction.Animate(profile,time)),"clear "+effect);
                else assert(lit>20 && (lit!=previous || effect==LightingEffect.Aurora),"animated pixels "+effect+" "+lit);
                previous=lit;
                string folder=Environment.GetEnvironmentVariable("VITRA_REACTION_PREVIEW");
                if(time==1.22 && !String.IsNullOrEmpty(folder)) {
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using(var stream=System.IO.File.Create(System.IO.Path.Combine(folder,effect+".png"))) encoder.Save(stream);
                }
            }
        }
        layer.Effect=LightingEffect.Water;
        layer.WaterDefaults();
        VerifyWaterCoverage(assert,device,layout);
        assert(engine.Animate(profile,2.7) && !engine.Animate(profile,4.3),"default slower wave");
        layer.Speed=.5;
        assert(engine.Animate(profile,7.43) && !engine.Animate(profile,7.5),"saved 50 percent speed");
        layer.Speed=.25;
        engine.Render(profile,13.75,.016);
        assert(engine.Waves.Count==3 && engine.Animate(profile,13.75),"slow overlapping waves retained");
        engine.Render(profile,13.84,.016);
        assert(engine.Waves.Count==2 && engine.Animate(profile,13.84),"slow re-strikes expire separately");
        engine.Render(profile,13.9,.016);
        assert(!engine.Animate(profile,13.9),"slow wave idle");
        assert(engine.Waves.Count==0,"expired waves cleared");
    }
    void VerifyWaterCoverage(Action<bool,string> assert,IntPtr device,KeyboardLayout layout) {
        var profile=new LightingProfile();
        var layer=profile.Layers[0];
        layer.Effect=LightingEffect.Water;
        layer.WaterDefaults();
        var engine=new LightingEngine();
        var keys=Desktop.Devices[device];
        keys.Add(65);
        engine.CaptureInput(profile,1);
        keys.Clear();
        var points=new Point[Keycap.All.Count];
        for(int i=0;i<points.Length;i++) points[i]=new Point(40*Keycap.All[i].X,240+40*Keycap.All[i].Y);
        var area=new Rect(0,240,640,240);
        var display=new Rect(0,0,640,480);
        var field=new WaterField();
        var visual=new DrawingVisual();
        var source=points[Keycap.All.FindIndex(k=>k.Code==65)];
        Func<int,int,int> peak=(x,y)=>{
            double distance=(source-new Point(x+.5,y+.5)).Length/40;
            double t=(1.55-Math.Sqrt(1.55*1.55-2.2*distance/23))/1.1;
            engine.Render(profile,1+3.2*t,.016);
            using(var dc=visual.RenderOpen()) field.Draw(dc,profile,area,40,points,engine,display);
            var frame=new RenderTargetBitmap(640,480,96,96,PixelFormats.Pbgra32);
            frame.Render(visual);
            var pixel=new int[1];
            frame.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
            return (int)((uint)pixel[0]>>24);
        };
        layer.Mode=0;
        int previous=256;
        foreach(double age in new[]{.04,.12,.22,.32}) {
            engine.Render(profile,1+age*3.2,.016);
            using(var dc=visual.RenderOpen()) field.Draw(dc,profile,area,40,points,engine,display);
            var frame=new RenderTargetBitmap(640,480,96,96,PixelFormats.Pbgra32);
            frame.Render(visual);
            var row=new int[640];
            frame.CopyPixels(new Int32Rect(0,(int)source.Y,640,1),row,2560,0);
            int runs=0,max=0;
            for(int x=(int)source.X+1;x<640;x++) {
                if(row[x]!=0 && row[x-1]==0) runs++;
                max=Math.Max(max,(int)((uint)row[x]>>24));
            }
            assert(runs==1 && max>0 && max<previous,"single fading crest");
            int shoulder=(int)(source.X+40*17*age*(1.55-.55*age)+4);
            int alpha=(int)((uint)row[shoulder]>>24);
            assert(alpha>0 && alpha<max/2,"soft crest edge");
            var scaled=new DrawingVisual();
            using(var dc=scaled.RenderOpen()) {
                dc.PushTransform(new ScaleTransform(40,40));
                field.Draw(dc,profile,new Rect(0,6,16,6),1,Array.ConvertAll(points,q=>new Point(q.X/40,q.Y/40)),engine);
                dc.Pop();
            }
            var preview=new RenderTargetBitmap(640,480,96,96,PixelFormats.Pbgra32);
            preview.Render(scaled);
            var sample=new int[1];
            preview.CopyPixels(new Int32Rect(shoulder,(int)source.Y,1,1),sample,4,0);
            assert(Math.Abs((int)((uint)sample[0]>>24)-alpha)<=5,"scaled preview crest width");
            previous=max;
        }
        layer.Mode=1;
        assert(!profile.WaterFullScreen && peak(638,1)==0,"default keyboard bounds");
        profile.WaterFullScreen=true;
        assert(profile.Copy().WaterFullScreen,"full screen profile copy");
        // Compare actual rendered alpha along the same path to the far corner.
        Func<double,int> along=f=>peak((int)Math.Round(source.X+(638-source.X)*f),
                                         (int)Math.Round(source.Y+(1-source.Y)*f));
        int start=along(.1), middle=along(.5), late=along(.8), edge=along(1);
        assert(start>0 && middle<start*.65 && late<middle*.5 && edge<late*.25,"visible fade before clipping");
        assert(peak(638,1)>0 && peak(1,1)>0 && peak(638,478)>0 && peak(1,478)>0,"water reaches all screen corners");
        layer.WaterFade=0;
        int steady=along(.5);
        layer.WaterFade=100;
        assert(steady>middle && along(.5)<middle,"user fade changes brightness at fixed radius");
        layer.WaterFade=73;
        assert(profile.Copy().Layers[0].WaterFade==73,"wave fade XML");
        layer.WaterDefaults();
        assert(layer.WaterFade==50 && along(.5)==middle,"restore default wave fade");
        profile.WaterFullScreen=false;
        assert(peak(1,1)==0,"restore keyboard clip");
    }
}



