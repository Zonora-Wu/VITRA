using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;

partial class ControlCenter {
    void VerifyLighting(Action<bool,string> assert) {
        var tap=new PressMotion();
        tap.Change(true,100);
        tap.Change(false,104);
        assert(tap.Depth(100)==0 && tap.Depth(162)==1 && tap.Depth(350)==0,"tap travel and return");
        tap.Change(true,400);
        tap.Change(true,530);
        assert(tap.Depth(800)==1,"held key");
        tap.Change(false,800);
        double depth=tap.Depth(835);
        tap.Change(true,835);
        assert(Math.Abs(depth-tap.Depth(835))<.001,"continuous re-press");
        var engine=new LightingEngine();
        var profile=new LightingProfile{Interaction=0};
        var input=new IntPtr(-17);
        Desktop.Devices[input]=new HashSet<int>();
        try {
            var ansi=KeyboardLayout.All[2];
            assert(ansi.Keys.Count==84,"ANSI 84 layout");
            foreach(var cap in Keycap.All) {
                var key=ansi.Find(cap.Code);
                assert(key!=null && key.Center.X==cap.X && key.Center.Y==cap.Y &&
                    key.Bounds.Width==cap.Width && key.Label==cap.Label,"switch mapping "+cap.Label);
            }
            VerifyWater(assert,input,ansi);
            var response=new LightingProfile{Interaction=2};
            Desktop.Devices[input].UnionWith(new[]{65,72});
            engine.CaptureInput(response,1);
            Desktop.Devices[input].Remove(65);
            engine.CaptureInput(response,1.004);
            engine.Render(response,1.016,.016);
            assert(engine.Intensity[ansi.Find(65).Physical]>.9,"short tap");
            engine.Render(response,2,.016);
            assert(engine.Intensity[ansi.Find(72).Physical]==1 && engine.Intensity[ansi.Find(65).Physical]==0,"hold and fade");
            Desktop.Devices[input].Clear();
            engine.Render(response,2.1,.016);
            engine.Render(response,3,.016);
            assert(!engine.Animate(response,3) && engine.Intensity.All(v=>v==0),"idle response");
            foreach(var layout in KeyboardLayout.All) {
                assert(layout.Keys.Count==layout.Keys.Select(k=>k.Physical).Distinct().Count(),"physical ID uniqueness");
                foreach(var key in layout.Keys) {
                    assert(key.Bounds.Left>=0 && key.Bounds.Right<=layout.Width,"key bounds");
                    foreach(var other in layout.Keys.Where(k=>k.Physical>key.Physical)) {
                        var overlap=System.Windows.Rect.Intersect(key.Bounds,other.Bounds);
                        assert(overlap.IsEmpty || overlap.Width<.001 || overlap.Height<.001,
                            "overlap "+key.Label+" "+other.Label);
                    }
                }
            }
            int frames=0;
            var layer=profile.Layers[0];
            foreach(LightingEffect effect in Enum.GetValues(typeof(LightingEffect))) {
                layer.Effect=effect;
                layer.Mode=effect==LightingEffect.Ripple?2:0;
                layer.Palette=effect==LightingEffect.Custom?0:2;
                layer.Keys=new[]{new KeyPaint{Key=0,Color="#FFFFFF"}};
                for(int layout=0;layout<KeyboardLayout.All.Length;layout++) {
                    profile.Layout=layout;
                    bool lit=false;
                    for(int j=0;j<240;j++) {
                        if(j%60==1) Desktop.Devices[input].Add(65);
                        if(j%60==30) Desktop.Devices[input].Clear();
                        engine.Render(profile,frames++/60.0,1/60.0);
                        lit|=engine.Colors.Take(KeyboardLayout.All[layout].Keys.Count).Any(c=>c.R>0 || c.G>0 || c.B>0);
                    }
                    if(effect==LightingEffect.Water) lit=engine.Waves.Count>0;
                    assert(lit==(effect!=LightingEffect.Spectrum),"output "+effect+" layout "+layout);
                }
            }
            layer.Effect=LightingEffect.Static;layer.Speed=999;layer.Width=0;
            layer.Mask=new[]{0};layer.Colors="#FF0000";
            profile.Normalize();
            assert(layer.Speed==10 && layer.Width==.1,"parameter bounds");
            engine.Render(profile,frames/60.0,1/60.0);
            assert(engine.Colors[0].R>0 && engine.Colors[1].R==0,"layer region mask");
            string file=Path.GetTempFileName();
            try {
                profile.WaterFullScreen=true;
                profile.Layers[0].WaterFade=27;
                profile.Write(file);
                var restored=LightingProfile.Read(file);
                assert(restored.Layers[0].WaterFade==27 && restored.WaterFullScreen && restored.Layout==profile.Layout && restored.Layers[0].Mask.Single()==0,"lighting JSON");
            } finally {File.Delete(file);}
        } finally {Desktop.Devices.Remove(input);}
    }
}
