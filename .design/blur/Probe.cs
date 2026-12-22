using System;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Interop;
partial class ControlCenter {
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc,int x,int y);
    void ProbeGlass(string file) {
        var box=new Rectangle(100,140,320,160);
        using(var pattern=new Form{StartPosition=FormStartPosition.Manual,FormBorderStyle=FormBorderStyle.None,Bounds=box,TopMost=true,ShowInTaskbar=false}) {
            pattern.Paint+=(o,e)=>{
                e.Graphics.Clear(Color.White);
                for(int i=0;i<320;i+=16)e.Graphics.FillRectangle(Brushes.Black,i,0,8,160);
            };
            pattern.Show();pattern.Refresh();
            RunTrayFrames(120);
            using(var glass=new WallpaperBlur()){
                glass.Start(box,1);
                Desktop.SetWindowPos(glass.Handle,new IntPtr(-1),box.Left,box.Top,box.Width,box.Height,0x50);
                foreach(int n in new[]{0,25,60,100}){
                    glass.SetAmount(n);
                    RunTrayFrames(260);
                    var dc=GetDC(IntPtr.Zero);
                    int lo=255,hi=0;
                    for(int i=96;i<224;i++){
                        int q=(int)(GetPixel(dc,box.Left+i,box.Top+60)&255);
                        lo=Math.Min(lo,q);hi=Math.Max(hi,q);
                    }
                    ReleaseDC(IntPtr.Zero,dc);
                    File.AppendAllText(file,n+"%: "+lo+".."+hi+Environment.NewLine);
                }
            }
        }
    }
}
