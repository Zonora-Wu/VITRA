using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Security.Principal;
using System.Threading;
using System.Security.AccessControl;
using System.IO;

// Session-only channel. The worker publishes three fixed readings. It accepts
// no paths, driver operations or register addresses from the UI.
static class CpuAccess {
    public static void Manage(string operation) {
        if(operation!="Install" && operation!="Disable" && operation!="Enable" && operation!="Uninstall")
            throw new ArgumentException("Unknown service operation");
        string script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools","ManageCpuService.ps1");
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -NonInteractive -File \""+script+"\" -Action "+operation) {
            UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,
            WorkingDirectory=Environment.SystemDirectory
        };
        using(var process=Process.Start(info)) {
            process.WaitForExit();
            if(process.ExitCode!=0) throw new InvalidOperationException("服务操作未完成，请检查安装文件和管理员权限。");
        }
    }
    public static void WakeService() {
        try {
            EventWaitHandle signal;
            if(EventWaitHandle.TryOpenExisting(CpuChannel.Request,EventWaitHandleRights.Modify,out signal))
                using(signal) signal.Set();
        } catch(UnauthorizedAccessException) {} catch(IOException) {}
    }
    public static bool Installed {
        get {
            using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+CpuChannel.Service))
                return key!=null;
        }
    }
    public static bool ServiceActive {
        get {
            EventWaitHandle signal;
            if(!EventWaitHandle.TryOpenExisting(CpuChannel.Request,EventWaitHandleRights.Modify,out signal)) return false;
            signal.Dispose();
            return true;
        }
    }
    // One demand pulse per sample. Do not hold handles across service restarts.
    public static bool ReadService(HardwareSample sample) {
        try {
            EventWaitHandle signal;
            if(!EventWaitHandle.TryOpenExisting(CpuChannel.Request,EventWaitHandleRights.Modify,out signal)) return false;
            using(signal) signal.Set();
            using(var file=MemoryMappedFile.OpenExisting(CpuChannel.Map,MemoryMappedFileRights.Read))
            using(var data=file.CreateViewAccessor(0,64,MemoryMappedFileAccess.Read)) {
                long stamp=data.ReadInt64(0);
                long age=Stopwatch.GetTimestamp()-stamp;
                if(stamp==0 || age<0 || age>5*Stopwatch.Frequency) return true;
                var result=new HardwareSample{CpuSource="VITRA 温度服务"};
                for(int i=0;i<keys.Length;i++) result[keys[i]]=data.ReadDouble(8+i*8);
                if(stamp==data.ReadInt64(0)) sample.MergeMissing(result);
                return true;
            }
        } catch(UnauthorizedAccessException) {return false;}
          catch(IOException) {return false;}
    }
    static readonly object sync=new object();
    static readonly string[] keys={"CPU °C","MAX °C","CPU W"};
    static readonly string name="Local\\VitraCpu."+Guid.NewGuid().ToString("N");
    static MemoryMappedFile map;
    static MemoryMappedViewAccessor view;
    static Process worker;
    static bool needed;
    public static readonly bool Elevated=IsAdmin();
    static bool IsAdmin() {
        using(var id=WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }
    public static bool Running {
        get { lock(sync) return worker!=null && !worker.HasExited; }
    }
    public static void Demand(bool active) {
        lock(sync) {
            if(needed==active) return;
            needed=active;
            if(view!=null) view.Write(0,active?1:0);
        }
    }
    public static void Start() {
        if(Elevated || Running) return;
        Stop();
        using(var self=Process.GetCurrentProcess()) {
            lock(sync) {
                map=MemoryMappedFile.CreateNew(name,64);
                view=map.CreateViewAccessor();
                view.Write(0,needed?1:0);
            }
            try {
                var info=new ProcessStartInfo(self.MainModule.FileName,"cpu-sensors "+self.Id+" "+name.Substring(name.Length-32)){
                    UseShellExecute=true,Verb="runas",WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory
                };
                var child=Process.Start(info);
                lock(sync) worker=child;
            } catch {Stop();throw;}
        }
    }
    public static void Stop() {
        lock(sync) {
            if(view!=null) {view.Write(0,-1);view.Dispose();view=null;}
            if(map!=null) {map.Dispose();map=null;}
            if(worker!=null) {worker.Dispose();worker=null;}
        }
    }
    public static void Read(HardwareSample sample) {
        lock(sync) {
            if(view==null || !needed || !Running) return;
            long stamp=view.ReadInt64(8);
            long age=Stopwatch.GetTimestamp()-stamp;
            if(stamp==0 || age<0 || age>5*Stopwatch.Frequency) return;
            var result=new HardwareSample{CpuSource="PawnIO · 本次授权"};
            for(int i=0;i<keys.Length;i++) result[keys[i]]=view.ReadDouble(16+i*8);
            if(stamp==view.ReadInt64(8)) sample.MergeMissing(result);
        }
    }
    public static int Run(string pid,string token) {
        int id;Guid nonce;
        if(!Elevated || !int.TryParse(pid,out id) || !Guid.TryParseExact(token,"N",out nonce)) return 1;
        try {
            using(var owner=Process.GetProcessById(id))
            using(var self=Process.GetCurrentProcess()) {
                if(owner.SessionId!=self.SessionId || !String.Equals(owner.MainModule.FileName,self.MainModule.FileName,StringComparison.OrdinalIgnoreCase)) return 2;
                using(var channel=MemoryMappedFile.OpenExisting("Local\\VitraCpu."+nonce.ToString("N")))
                using(var data=channel.CreateViewAccessor(0,64)) {
                    // Register the hardware library resolver before loading LibreSensors.
                    using(var bootstrap=new ThermalSensors()) Poll(owner,data);
                }
            }
            return 0;
        } catch(Exception ex) {Debug.WriteLine(ex);return 3;}
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Poll(Process owner,MemoryMappedViewAccessor data) {
        while(!owner.HasExited) {
            int state=data.ReadInt32(0);
            if(state<0) return;
            if(state==0) {owner.WaitForExit(1000);continue;}
            using(var reader=new LibreSensors(SensorNeeds.Cpu)) {
                do {
                    var result=new HardwareSample();
                    reader.Read(result);
                    data.Write(8,0L);
                    for(int i=0;i<keys.Length;i++) data.Write(16+i*8,result[keys[i]]);
                    data.Write(8,Stopwatch.GetTimestamp());
                } while(!owner.WaitForExit(2000) && data.ReadInt32(0)==1);
                data.Write(8,0L);
            }
        }
    }
}
