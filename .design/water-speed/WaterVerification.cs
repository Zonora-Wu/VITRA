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
        keys.Clear();engine.CaptureInput(profile,1.03);
        keys.Add(65);keys.Add(72);engine.CaptureInput(profile,1.08);
        assert(engine.Waves.Count==3 && engine.Waves.At(0).Time==1 && engine.Waves.At(1).Time==1.08,"independent waves");
        keys.Clear();engine.Render(profile,1.22,.016);
        assert(engine.Waves.Count==3 && engine.Animate(profile,1.22),"release preserves waves");
        assert(WaterField.Sample(0)>0 && WaterField.Sample(.16)<0,"signed wave");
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
        assert(!engine.Animate(profile,2.7),"wave idle");
        engine.Render(profile,5,.016);
        assert(engine.Waves.Count==0,"expired waves cleared");
    }
}


