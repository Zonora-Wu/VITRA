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
        var profile=new LightingProfile();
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
            Desktop.Devices[input].Clear();
            var legacy=new System.Xml.Serialization.XmlSerializer(typeof(LightingProfile));
            using(var reader=new StringReader("<LightingProfile><Layers><LightingLayer><Effect>Static</Effect></LightingLayer><LightingLayer><Effect>Frost</Effect><WaterFade>28</WaterFade></LightingLayer></Layers></LightingProfile>")) {
                var migrated=(LightingProfile)legacy.Deserialize(reader);
                migrated.Normalize();
                assert(migrated.Layers.Length==1 && migrated.Layers[0].Effect==LightingEffect.Frost && migrated.Layers[0].WaterFade==28,"legacy mixed layers");
            }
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
                layer.WaterDefaults();
                assert(profile.Copy().Layers[0].Effect==effect,"XML effect "+effect);
                for(int layout=0;layout<KeyboardLayout.All.Length;layout++) {
                    profile.Layout=layout;
                    engine.ResetWater();
                    Desktop.Devices[input].Add(65);
                    engine.CaptureInput(profile,frames);
                    Desktop.Devices[input].Clear();
                    engine.Render(profile,frames+.016,.016);
                    assert(engine.Waves.Count==1 && engine.Waves.At(0).Id==KeyboardLayout.All[layout].Find(65).Physical,"input mapping "+effect);
                    assert(profile.NeedsAudio==layer.Audio,"audio demand "+effect);
                    assert(engine.Waves.Active(profile,frames+.016)==layer.Interactive,"input animation "+effect);
                    frames++;
                }
            }
            layer.Effect=LightingEffect.Sonar;layer.Speed=999;layer.WaterFade=-1;
            layer.Mask=new[]{0};layer.Colors="#FF0000";
            profile.Normalize();layer.Prepare();
            assert(layer.Speed==2 && layer.WaterFade==0,"parameter bounds");
            assert(layer.Includes(0) && !layer.Includes(1),"layer mask");
            string file=Path.GetTempFileName();
            try {
                File.WriteAllText(file,"{\"Layers\":[{\"Effect\":12}]}");
                assert(LightingProfile.Read(file).Layers.Single().Effect==LightingEffect.Water,"retired JSON fallback");
                profile.WaterFullScreen=true;
                profile.Layers[0].WaterFade=27;
                profile.Write(file);
                var restored=LightingProfile.Read(file);
                assert(restored.Layers[0].Effect==LightingEffect.Sonar && restored.Layers[0].WaterFade==27 && restored.WaterFullScreen && restored.Layout==profile.Layout && restored.Layers[0].Mask.Single()==0,"lighting JSON");
            } finally {File.Delete(file);}
        } finally {Desktop.Devices.Remove(input);}
    }
}
