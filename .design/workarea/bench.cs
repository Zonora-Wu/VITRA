using System;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using System.Linq;
class VitraBench {
 [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h,int a,out System.Drawing.Rectangle r,int size);
 [StructLayout(LayoutKind.Sequential)] struct Info {public int size;public System.Drawing.Rectangle bounds,area;public int flags;}
 [DllImport("user32")] static extern bool GetMonitorInfo(IntPtr h,ref Info i);
 [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h,int flags);
 static void Pump(int ms){
 var sw=System.Diagnostics.Stopwatch.StartNew();
 while(sw.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(10);}
 }
 [STAThread] static void Main(string[] args){
 Desktop.SetProcessDpiAwarenessContext(new IntPtr(-4));
 if(args.Length==4){Desktop.Guard(int.Parse(args[1]),args[2],args[3]);return;}
 var display=Screen.AllScreens.First(s=>!s.Primary);
 var b=display.Bounds;
 var baseArea=display.WorkingArea;
 Console.WriteLine("Before "+baseArea);
 if(args.Length==1){Desktop.Watch(display.DeviceName,true,85,b.Height);Pump(900);return;}
 using(var f=new Form()){
 f.StartPosition=FormStartPosition.Manual; f.ShowInTaskbar=false;f.Text="VITRA 工作区验证";
 f.SetBounds(b.Left+100,b.Top+180,700,400);
 f.Show();Pump(150);var restore=f.Bounds;f.WindowState=FormWindowState.Maximized;Pump(300);
 try {
 foreach(int state in new[]{121,181,180,1,0}){
 Desktop.Watch(display.DeviceName,(state&1)!=0,state>>1,b.Height);
 for(int j=0;j<10;j++){
 Pump(120);
 var info=new Info{size=40};GetMonitorInfo(MonitorFromWindow(f.Handle,0),ref info);
 Console.Write(info.area.Y+"-"+info.area.Height+" ");
 }
 System.Drawing.Rectangle r;
 DwmGetWindowAttribute(f.Handle,9,out r,16);
 Console.WriteLine("height {0} hide {1} max {2} {3},{4},{5},{6} expected {7},{8} primary {9}",state>>1,state&1,f.WindowState,r.X,r.Y,r.Width,r.Height,b.Top+(state>>1),(state&1)==0?baseArea.Bottom:b.Bottom,Screen.PrimaryScreen.WorkingArea);
 }
 f.WindowState=FormWindowState.Normal;Pump(300);Console.WriteLine("Normal "+f.Bounds+" original "+restore);
 }finally{Desktop.Watch(null);}
 }
 }
}
