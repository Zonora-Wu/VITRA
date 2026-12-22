using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

// Isolated WPF drawing and computation costs, no desktop input, settings writes or hardware output.
class VitraBench {
    static void Run(string name,int n,Action<int> action) {
        for(int i=0;i<15;i++) action(i);
        for(int r=0;r<3;r++) {
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            long start=Stopwatch.GetTimestamp();
            for(int i=0;i<n;i++) action(i);
            double us=(Stopwatch.GetTimestamp()-start)*1e6/Stopwatch.Frequency/n;
            Console.WriteLine("{0},{1},{2:F2},{3}",name,n,us,(GC.GetAllocatedBytesForCurrentThread()-bytes)/n);
        }
    }
    static byte[] Pixels(Board board) {
        var image=new System.Windows.Media.Imaging.RenderTargetBitmap(1920,1080,96,96,PixelFormats.Pbgra32);
        image.Render(board);
        var buffer=new byte[1920*1080*4];
        image.CopyPixels(buffer,1920*4,0);
        return buffer;
    }
    static void Compare(string name,byte[] actual,byte[] expected) {
        int max=0,count=0;
        for(int i=0;i<actual.Length;i++) if(actual[i]!=expected[i]) {
            count++;max=Math.Max(max,Math.Abs(actual[i]-expected[i]));
        }
        Console.WriteLine("{0}: different channels={1}, max={2}",name,count,max);
        if(count!=0) throw new Exception("Unexpected visual difference in "+name);
    }
    static void Verify(Board board,Settings settings,DateTime t) {
        settings.Widgets=new[]{1,4,5,0};
        board.RefreshWidgets();
        foreach(var style in new[]{ClockStyle.Linear,ClockStyle.Analog})
        foreach(bool seconds in new[]{false,true}) {
            settings.Time.Style=style;
            settings.Time.ShowSeconds=seconds;
            board.RefreshClocks(t,true);
            foreach(int ms in new[]{0,123,956,999,1001,59999,60015}) {
                var current=t.AddMilliseconds(ms);
                if(!seconds && style==ClockStyle.Analog) continue;
                board.RefreshClocks(current,false);
                var retained=Pixels(board);
                board.RefreshClocks(current,true);
                Compare(style+" "+seconds+" "+ms,retained,Pixels(board));
            }
        }
        settings.Widgets=new[]{3,0,0,0};
        board.RefreshWidgets();
        foreach(int span in new[]{30,60,300}) {
            settings.Performance.Seconds=span;
            foreach(int n in new[]{3,6}) {
                settings.Performance.Items=new[]{"CPU","GPU","RAM","TX","RX","DISK"}.Take(n).ToArray();
                Board.Clock.Start();
                board.RefreshPerformance(true);
                System.Threading.Thread.Sleep(77);
                Board.Clock.Stop();
                board.RefreshPerformance();
                var retained=Pixels(board);
                board.RefreshPerformance(true);
                Compare("graph "+span+" "+n,retained,Pixels(board));
            }
        }
        Board.Clock.Start();
        using(var reader=new HardwareReader()) {
            reader.Read();
            System.Threading.Thread.Sleep(600);
            var real=reader.Read();
            if(double.IsNaN(real["CPU"]) || double.IsNaN(real["RAM"])) throw new Exception("Sensor sample");
        }
        Console.WriteLine("PASS rendering and live CPU/RAM");
    }
    [STAThread] static void Main(string[] args) {
        var app=new Application();
        var s=Board.Config=new Settings();
        s.Performance.Style=PerformanceStyle.Graph;
        s.Time.Style=ClockStyle.Linear;
        s.Music.Style=MusicStyle.Spectrum;
        var history=MonitorHistory.Empty;
        var stamp=typeof(HardwareSample).GetField("Time");
        for(int i=0;i<600;i++) {
            var v=new HardwareSample();
            stamp.SetValue(v,Board.Now-299500+i*500);
            foreach(string key in s.Performance.Items) v[key]=i%101;
            history=history.Append(v);
        }
        typeof(HardwareMonitor).GetField("history",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(HardwareMonitor.Shared,history);
        s.Performance.Seconds=300;
        var board=new Board();
        board.Measure(new Size(1920,1080));
        board.Arrange(new Rect(0,0,1920,1080));
        board.UpdateLayout();
        if(board.Buttons.Count==0) throw new Exception("missing widgets");
        if(args.Contains("window")) {
            var host=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Width=1920,Height=1080,
                Left=-30000,Top=-30000,Background=Brushes.Transparent,ShowActivated=false,ShowInTaskbar=false,Content=board};
            host.Show();host.UpdateLayout();
            var process=Process.GetCurrentProcess();
            int tick=0;
            long bytes=0;
            long work=0;
            int gen=0;
            var clock=new Stopwatch();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(32)};
            var historyField=typeof(HardwareMonitor).GetField("history",BindingFlags.Instance|BindingFlags.NonPublic);
            timer.Tick+=(sender,e)=>{
                if(tick==30) {
                    gen=GC.CollectionCount(0);
                    work=0;
                    bytes=GC.GetAllocatedBytesForCurrentThread();
                    clock.Start();
                }
                if(tick==330) {
                    timer.Stop();process.Refresh();
                    Console.WriteLine("300 frames: {0:F0} ms wall, {1:F0} ms update wall, {2} UI bytes, {3} Gen0, {4} peak WS",
                        clock.Elapsed.TotalMilliseconds,work*1000.0/Stopwatch.Frequency,
                        GC.GetAllocatedBytesForCurrentThread()-bytes,GC.CollectionCount(0)-gen,process.PeakWorkingSet64);
                    host.Close();app.Shutdown();return;
                }
                if(tick%30==0) {
                    var item=new HardwareSample();
                    foreach(string key in s.Performance.Items) item[key]=tick%101;
                    historyField.SetValue(HardwareMonitor.Shared,history=history.Append(item));
                }
                long begin=Stopwatch.GetTimestamp();
                board.RefreshClocks(DateTime.Now,false);
                board.RefreshPerformance();board.RefreshMusic();
                work+=Stopwatch.GetTimestamp()-begin;
                tick++;
            };
            timer.Start();app.Run();return;
        }
        var t=new DateTime(2026,6,8,12,0,0);
        if(args.Contains("verify")) {
            Verify(board,s,t);
            app.Shutdown();return;
        }
        Console.WriteLine("case,iterations,us_per_call,bytes_per_call");
        Run("linear",600,i=>board.RefreshClocks(t.AddMilliseconds(32*i),false));
        Run("graph",600,i=>board.RefreshPerformance());
        Run("music",600,i=>board.RefreshMusic());
        var p=new LightingProfile();
        var layer=p.Layers[0];
        var engine=new LightingEngine();
        layer.Effect=LightingEffect.Rainbow;
        Run("rainbow",1500,i=>{engine.Render(p,i/60.0,1.0/60);SwitchLight.Update(KeyboardLayout.All[p.Layout],engine);});
        layer.Effect=LightingEffect.Custom;
        layer.Keys=Enumerable.Range(0,128).Select(i=>new KeyPaint{Key=i,Color="#FFFFFF"}).ToArray();
        layer.Mask=Enumerable.Range(0,128).ToArray();
        Run("custom",1500,i=>engine.Render(p,i/60.0,1.0/60));
        var audio=new AudioProcessor(NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(48000,2));
        var data=new byte[2048*8];
        Run("stereo",500,i=>audio.Add(data,data.Length));
        var bar=new SmartBar(false);
        var barHost=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Width=1920,Height=54,Left=-30000,Top=-30000,Background=Brushes.Transparent,ShowActivated=false,ShowInTaskbar=false,Content=bar};
        barHost.Show();
        s.Bar.Slots[0]=new BarSlot(BarModule.Music);
        bar.Measure(new Size(1920,54));bar.Arrange(new Rect(0,0,1920,54));bar.UpdateLayout();
        Run("smartbar",1000,i=>bar.Refresh());
        if(!bar.IsVisible) throw new Exception("hidden benchmark");
        SmartBar.Agent.GetType().GetProperty("Active").SetValue(SmartBar.Agent,new[]{
            new AgentTurn{Id="bench",Started=DateTime.UtcNow,State="执行中",Model="Test"}
        },null);
        Run("activebar",1000,i=>bar.Refresh());
        barHost.Close();
        app.Shutdown();
    }
}
