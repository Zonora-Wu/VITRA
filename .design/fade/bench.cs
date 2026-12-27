using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
class VitraBench {
 [STAThread] static void Main(){
 var profile=new LightingProfile{WaterFullScreen=true};
 var layer=profile.Layers[0];layer.Effect=LightingEffect.Water;layer.WaterDefaults();
 var pts=new Point[Keycap.All.Count];
 for(int i=0;i<pts.Length;i++)pts[i]=new Point(120*Keycap.All[i].X,360+120*Keycap.All[i].Y);
 var area=new Rect(0,360,1920,720);var display=new Rect(0,0,1920,1080);

 var engine=new LightingEngine();engine.Render(profile,0,.016);
 var visual=new DrawingVisual();var field=new WaterField();
 var key=KeyboardLayout.All[profile.Layout].Find(65);
 engine.Waves.Add(key.Physical,0);
 var source=pts[Keycap.All.FindIndex(k=>k.Code==65)];
 double far=(source-new Point(1920,0)).Length;
 var strip=new DrawingVisual();
 using(var panel=strip.RenderOpen()){
 panel.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,24,33)),null,new Rect(0,0,1280,720));
 int i=0;
 foreach(double f in new[]{.1,.5,.8,1.0}){
 double t=(1.55-Math.Sqrt(1.55*1.55-2.2*f*far/(display.Size.Width*1.15*Math.Sqrt(1+.5625*.5625))))/1.1;
 engine.Render(profile,t*3.2,.016);
 using(var dc=visual.RenderOpen())field.Draw(dc,profile,area,120,pts,engine,display);
 var bmp=new RenderTargetBitmap(1920,1080,96,96,PixelFormats.Pbgra32);
 bmp.Render(visual);
 var data=new int[1920*1080];bmp.CopyPixels(data,7680,0);
 int max=0;foreach(int c in data)max=Math.Max(max,(int)((uint)c>>24));
 Console.WriteLine("{0} {1}",f,max);
 double x=i%2*640,y=i/2*360;
 panel.DrawImage(bmp,new Rect(x,y,640,360));
 panel.DrawRectangle(null,new Pen(Brushes.DimGray,1),new Rect(x,y,640,360));
 panel.DrawText(new FormattedText(f.ToString("P0"),System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),20,Brushes.White,1),new Point(x+16,y+12));
 i++;
 }
 }
 var result=new RenderTargetBitmap(1280,720,96,96,PixelFormats.Pbgra32);
 result.Render(strip);
 var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(result));
 using(var output=System.IO.File.Create(".design/fade/sequence.png"))encoder.Save(output);
 }
}
