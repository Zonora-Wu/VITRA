using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class HardwareMonitor : IDisposable {
    public static readonly HardwareMonitor Shared=new HardwareMonitor();
    volatile MonitorHistory history=MonitorHistory.Empty;
    public MonitorHistory History {get {return history;}}
    readonly object sync=new object();
    System.Threading.Timer timer;
    HardwareReader reader;
    int period,version;
    bool busy,disposed;
    SensorNeeds requested;
    public void Configure(int interval,SensorNeeds needs=SensorNeeds.All) {
        lock(sync) {
            if(disposed) return;
            if(requested!=needs || period!=interval)
                CpuAccess.Demand(interval>0 && (needs&SensorNeeds.Cpu)!=0);
            requested=needs;
            if(period==interval) return;
            period=interval;
            version++;
            if(timer!=null) {
                timer.Dispose();
                Microsoft.Win32.SystemEvents.PowerModeChanged-=PowerChanged;
            }
            timer=null;
            if(period>0) {
                Microsoft.Win32.SystemEvents.PowerModeChanged+=PowerChanged;
                timer=new System.Threading.Timer(Read,null,0,period);
            }
            else {
                history=MonitorHistory.Empty;
                if(!busy) ReleaseAsync();
            }
        }
    }
    void PowerChanged(object sender,Microsoft.Win32.PowerModeChangedEventArgs e) {
        if(e.Mode==Microsoft.Win32.PowerModes.StatusChange) return;
        lock(sync) {
            version++;
            history=MonitorHistory.Empty;
            if(!busy) ReleaseAsync();
            if(timer!=null && e.Mode==Microsoft.Win32.PowerModes.Resume) timer.Change(0,period);
        }
    }
    void ReleaseAsync() {
        var old=reader;
        reader=null;
        if(old!=null) ThreadPool.QueueUserWorkItem(state=>old.Dispose());
    }
    void Release() {
        if(reader!=null) reader.Dispose();
        reader=null;
    }
    void Read(object state) {
        int generation,interval;
        SensorNeeds needs;
        lock(sync) {
            if(busy || period==0) return;
            busy=true;
            generation=version;
            needs=requested;
            interval=period;
        }
        try {
            bool reset=reader==null || history==MonitorHistory.Empty || Board.Now-history.Latest.Time>Math.Max(3500,interval*2.5);
            if(reset) {
                if((needs&SensorNeeds.Cpu)!=0 && !CpuAccess.Running) CpuAccess.WakeService();
                Release();reader=new HardwareReader();
            }
            var sample=reader.Read(needs);
            lock(sync) if(generation==version)
                history=(reset?MonitorHistory.Empty:history).Append(sample);
        } catch(Exception error) {Debug.WriteLine(error);}
        finally {
            lock(sync) {
                if(period==0) ReleaseAsync();
                busy=false;
            }
        }
    }
    public void Dispose() {lock(sync) {Configure(0);disposed=true;}}
}

sealed class HardwareReader : IDisposable {
    const double GiB=1073741824,MiB=1048576;
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx([In,Out] ulong[] memory);
    [DllImport("kernel32")] static extern ulong GetTickCount64();
    [StructLayout(LayoutKind.Sequential)] struct Core {public long Idle,Kernel,User,Dpc,Interrupt; public uint Count;}
    [DllImport("ntdll")] static extern int NtQuerySystemInformation(int type,[Out] Core[] data,int length,out int returned);
    [DllImport("powrprof")] static extern uint CallNtPowerInformation(int level,IntPtr input,int length,[Out] uint[] output,int bytes);
    [StructLayout(LayoutKind.Sequential,Pack=1,Size=320)]
    struct Timing {
        public uint Size,RefreshNumerator,RefreshDenominator;
        public long RefreshPeriod,ComposeRate,VBlank;
        public ulong Refresh;
        public uint DxRefresh;
        public long Compose;
        public ulong Frame;
    }
    [DllImport("dwmapi")] static extern int DwmGetCompositionTimingInfo(IntPtr window,ref Timing timing);
    long total,idle;
    Core[] previous;
    Core[] coreBuffer;
    readonly string[] coreNames=new string[Environment.ProcessorCount];
    readonly uint[] frequency=new uint[Environment.ProcessorCount*6];
    readonly ulong[] memory=new ulong[8];
    readonly Action<HardwareSample>[] readers;
    readonly HashSet<string> seen=new HashSet<string>();
    readonly List<string> stale=new List<string>();
    Timing lastFrame;
    readonly Queue<Timing> frames=new Queue<Timing>();
    readonly SensorReader sensors=new SensorReader();
    readonly DriveInfo drive=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
    readonly Dictionary<string,long[]> traffic=new Dictionary<string,long[]>();
    readonly List<PerformanceCounter> counters=new List<PerformanceCounter>();
    double lastTime;
    public HardwareReader() {
        readers=new Action<HardwareSample>[]{Cpu,Memory,Disk,Network,Battery,DesktopFrames,sensors.Read};
        for(int i=0;i<coreNames.Length;i++) coreNames[i]="C"+i;
        foreach(string name in new[]{"Disk Read Bytes/sec","Disk Write Bytes/sec","% Idle Time"}) {
            try {counters.Add(new PerformanceCounter("LogicalDisk",name,drive.Name.Substring(0,2),true));}
            catch(Exception) {counters.Add(null);}
        }
    }
    public HardwareSample Read(SensorNeeds needs=SensorNeeds.All) {
        sensors.Needs=needs;
        var sample=new HardwareSample();
        sample["UPTIME"]=GetTickCount64()/3600000.0;
        foreach(var read in readers) {
            try {read(sample);} catch(Exception error) {Debug.WriteLine(error.Message);}
        }
        lastTime=sample.Time;
        return sample;
    }
    void Cpu(HardwareSample s) {
        long currentIdle,kernel,user;
        if(GetSystemTimes(out currentIdle,out kernel,out user)) {
            long current=kernel+user;
            if(total>0 && current>total) s["CPU"]=100.0*(1-(currentIdle-idle)/(double)(current-total));
            total=current;idle=currentIdle;
        }
        int count=coreNames.Length;
        var cores=coreBuffer??new Core[count];
        int bytes;
        if(NtQuerySystemInformation(8,cores,count*Marshal.SizeOf(typeof(Core)),out bytes)==0) {
            if(previous!=null) for(int i=0;i<count;i++) {
                long delta=cores[i].Kernel+cores[i].User-previous[i].Kernel-previous[i].User;
                if(delta>0) s[coreNames[i]]=100.0*(1-(cores[i].Idle-previous[i].Idle)/(double)delta);
            }
            coreBuffer=previous;previous=cores;
        }
        if(CallNtPowerInformation(11,IntPtr.Zero,0,frequency,frequency.Length*4)==0) {
            double sum=0;
            for(int i=0;i<count;i++) sum+=frequency[i*6+2];
            if(sum>0) s["CPU MHz"]=sum/count;
        }
    }
    void Memory(HardwareSample s) {
        memory[0]=64;
        if(!GlobalMemoryStatusEx(memory) || memory[1]==0) return;
        s["TOTAL"]=memory[1]/GiB;
        s["FREE"]=memory[2]/GiB;
        s["USED"]=s["TOTAL"]-s["FREE"];
        s["RAM"]=100*s["USED"]/s["TOTAL"];
    }
    void Disk(HardwareSample s) {
        long capacity=drive.TotalSize;
        s["CAP"]=capacity/GiB;
        s["SPACE"]=(capacity-drive.TotalFreeSpace)/GiB;
        for(int i=0;i<counters.Count;i++) {
            if(counters[i]==null) continue;
            try {
                double v=counters[i].NextValue();
                if(lastTime==0) continue;
                if(i==2) s["DISK"]=Math.Max(0,Math.Min(100,100-v));
                else s[i==0?"READ":"WRITE"]=v/MiB;
            } catch(InvalidOperationException) {}
        }
    }
    void Network(HardwareSample s) {
        double tx=0,rx=0,up=0,down=0;
        bool known=false;
        seen.Clear();
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()) {
            if(nic.OperationalStatus!=OperationalStatus.Up || nic.NetworkInterfaceType==NetworkInterfaceType.Loopback ||
                nic.NetworkInterfaceType==NetworkInterfaceType.Tunnel) continue;
            var stats=nic.GetIPStatistics();
            long sent=stats.BytesSent,received=stats.BytesReceived;
            tx+=sent;rx+=received;
            long[] old;
            if(traffic.TryGetValue(nic.Id,out old) && sent>=old[0] && received>=old[1]) {
                up+=sent-old[0];down+=received-old[1];known=true;
            }
            if(old==null) traffic[nic.Id]=old=new long[2];
            old[0]=sent;old[1]=received;
            seen.Add(nic.Id);
        }
        stale.Clear();
        foreach(var id in traffic.Keys) if(!seen.Contains(id)) stale.Add(id);
        foreach(var id in stale) traffic.Remove(id);
        if(seen.Count==0) return;
        s["TX SUM"]=tx/GiB;s["RX SUM"]=rx/GiB;
        if(known && s.Time>lastTime) {
            s["TX"]=up*1000/MiB/(s.Time-lastTime);
            s["RX"]=down*1000/MiB/(s.Time-lastTime);
        }
    }
    void Battery(HardwareSample s) {
        var power=SystemInformation.PowerStatus;
        var flags=power.BatteryChargeStatus;
        if(flags==BatteryChargeStatus.Unknown || flags.HasFlag(BatteryChargeStatus.NoSystemBattery)) return;
        if(power.BatteryLifePercent<=1) s["BAT"]=power.BatteryLifePercent*100;
        s["CHARGE"]=flags.HasFlag(BatteryChargeStatus.Charging)?1:0;
    }
    void DesktopFrames(HardwareSample s) {
        var timing=new Timing{Size=292};
        if(DwmGetCompositionTimingInfo(IntPtr.Zero,ref timing)!=0) return;
        if(timing.Frame<lastFrame.Frame || timing.Compose<lastFrame.Compose) frames.Clear();
        if(frames.Count>0 && timing.Compose>lastFrame.Compose && timing.Frame>lastFrame.Frame) {
            s["FPS"]=(timing.Frame-lastFrame.Frame)*(double)Stopwatch.Frequency/(timing.Compose-lastFrame.Compose);
            s["FRAME"]=1000/s["FPS"];
            while(frames.Count>1 && timing.Compose-frames.Peek().Compose>60L*Stopwatch.Frequency) frames.Dequeue();
            var first=frames.Peek();
            s["AVG FPS"]=(timing.Frame-first.Frame)*(double)Stopwatch.Frequency/(timing.Compose-first.Compose);
        }
        if(frames.Count>=122) frames.Dequeue();
        frames.Enqueue(timing);
        lastFrame=timing;
    }
    public void Dispose() {
        foreach(var counter in counters) if(counter!=null) counter.Dispose();
        sensors.Dispose();
    }
}
