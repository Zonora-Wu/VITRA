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
 foreach(int n in new[]{1,12}){
 var engine=new LightingEngine();engine.Render(profile,0,.016);
 for(int j=0;j<n;j++)engine.Waves.Add(30+j,j*.065);
 var visual=new DrawingVisual();var field=new WaterField();
 var bmp=new RenderTargetBitmap(1920,1080,96,96,PixelFormats.Pbgra32);
 foreach(int pass in new[]{0,1,2,3,4}){
 var watch=new Stopwatch();
 int count=pass==0?20:pass==4?60:240;
 for(int i=0;i<count;i++){
 engine.Render(profile,.85+.85*(i%60)/60,.016);
 watch.Start();
 using(var dc=visual.RenderOpen())field.Draw(dc,profile,area,120,pts,engine,display);
 if(pass==4){bmp.Clear();bmp.Render(visual);}
 watch.Stop();
 }
 Console.WriteLine("{0} hits pass {1} ms/frame {2:F5}",n,pass,watch.Elapsed.TotalMilliseconds/count);
 }
 }
 }
}
