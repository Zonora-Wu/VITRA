using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading;
class VitraBench {
 public static List<double> frames=new List<double>();
 public static void Record(){frames.Add(Board.Now);}
 [STAThread] static void Main(){
 var app=new Application();
 Board.Config=new Settings{Output=false,LightingEnabled=true};
 Board.Config.Bar.Normalize();Board.Config.Performance.Normalize();
 var main=new ControlCenter(true);
 main.RunBench();
 }
}
partial class ControlCenter {
 [DllImport("user32")] static extern bool PostMessage(IntPtr h,int m,IntPtr w,IntPtr l);
 public void RunBench(){
 var layer=Lighting.Layers[0];layer.Effect=LightingEffect.Water;layer.WaterDefaults();layer.Speed=.25;
 Left=-12000;Top=-12000;WindowStartupLocation=WindowStartupLocation.Manual;ShowInTaskbar=false;ShowActivated=false;Show();
 Navigate(2);UpdateLayout();saveAt=double.MaxValue;
 var handle=new WindowInteropHelper(this).Handle;
 var engine=LightingEngine.Shared;
 engine.Render(Lighting,Board.Now/1000,.016);
 int events=0;
 HwndSource.FromHwnd(handle).AddHook(delegate(IntPtr h,int m,IntPtr w,IntPtr l,ref bool handled){if(m==512) events++;return IntPtr.Zero;});
 timer.Start();
 foreach(int hz in new[]{0,1000,0,1000}){
 engine.Waves.Clear();
 for(int j=0;j<4;j++)engine.Waves.Add(30+j,Board.Now/1000-.08*j);
 Frame();
 events=0;
 var loop=new DispatcherFrame();
 double start=Board.Now;
 VitraBench.frames.Clear();
 var thread=new Thread(()=>{
 int n=0;
 while(Board.Now-start<2400){
 if(hz>0)while(n<(Board.Now-start)*hz/1000) {PostMessage(handle,512,IntPtr.Zero,(IntPtr)((250<<16)+150+(n++%500)));}
 Thread.Sleep(1);
 }
 Dispatcher.BeginInvoke(DispatcherPriority.Send,new Action(()=>loop.Continue=false));
 });
 thread.Start();Dispatcher.PushFrame(loop);
 var frames=VitraBench.frames.Where(t=>t>start+400).ToArray();
 var gaps=frames.Skip(1).Select((v,i)=>v-frames[i]).OrderBy(v=>v).ToArray();
 if(gaps.Length>0)Console.WriteLine("messages={0} frames={1} median={2:F2} p95={3:F2} max={4:F2} over25={5}",events,frames.Length,gaps[gaps.Length/2],gaps[(int)(gaps.Length*.95)],gaps.Last(),gaps.Count(x=>x>25));
 else Console.WriteLine("no frames");
 }
 if(!waveClock || timer.IsEnabled)throw new Exception("clock overlap");
 engine.Waves.Clear();
 var idle=new DispatcherFrame();
 var watchdog=new DispatcherTimer(DispatcherPriority.Send){Interval=TimeSpan.FromMilliseconds(450)};
 watchdog.Tick+=(o,e)=>{watchdog.Stop();idle.Continue=false;};
 watchdog.Start();Dispatcher.PushFrame(idle);
 if(waveClock || !timer.IsEnabled)throw new Exception("clock did not return to idle");
 Console.WriteLine("Idle restored, timer interval="+timer.Interval.TotalMilliseconds);
 timer.Stop();Application.Current.Shutdown();
 }
}
