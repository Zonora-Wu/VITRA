using System;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Diagnostics;
using System.ServiceProcess;
using LibreHardwareMonitor.Hardware;

sealed class VitraCpuService : ServiceBase {
    readonly ManualResetEvent stop=new ManualResetEvent(false);
    Thread worker;
    EventWaitHandle request;
    MemoryMappedFile shared;
    public VitraCpuService(){ServiceName=CpuChannel.Service;AutoLog=false;}
    static void Main(){Run(new VitraCpuService());}
    protected override void OnStart(string[] args) {
        var interactive=new SecurityIdentifier(WellKnownSidType.InteractiveSid,null);
        var system=new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null);
        var events=new EventWaitHandleSecurity();
        events.AddAccessRule(new EventWaitHandleAccessRule(system,EventWaitHandleRights.FullControl,AccessControlType.Allow));
        events.AddAccessRule(new EventWaitHandleAccessRule(interactive,EventWaitHandleRights.Modify,AccessControlType.Allow));
        var files=new MemoryMappedFileSecurity();
        files.AddAccessRule(new AccessRule<MemoryMappedFileRights>(system,MemoryMappedFileRights.FullControl,AccessControlType.Allow));
        files.AddAccessRule(new AccessRule<MemoryMappedFileRights>(interactive,MemoryMappedFileRights.Read,AccessControlType.Allow));
        shared=MemoryMappedFile.CreateNew(CpuChannel.Map,64,MemoryMappedFileAccess.ReadWrite,MemoryMappedFileOptions.None,files,System.IO.HandleInheritability.None);
        bool created;
        request=new EventWaitHandle(false,EventResetMode.AutoReset,CpuChannel.Request,out created,events);
        if(!created) throw new InvalidOperationException("Channel already in use");
        stop.Reset();
        worker=new Thread(Collect){IsBackground=true};
        worker.Start();
    }
    protected override void OnStop() {
        stop.Set();
        if(worker.Join(6000)){request.Dispose();shared.Dispose();}
    }
    static void Sample(Computer computer,MemoryMappedViewAccessor data) {
        double package=double.NaN,max=double.NaN,watts=double.NaN;
        foreach(var hw in computer.Hardware) {
            if(hw.HardwareType!=HardwareType.Cpu) continue;
            hw.Update();
            foreach(var sensor in hw.Sensors) {
                if(!sensor.Value.HasValue) continue;
                double value=sensor.Value.Value;
                if(sensor.SensorType==SensorType.Power && sensor.Name=="CPU Package") watts=value;
                if(sensor.SensorType!=SensorType.Temperature || !(value>0 && value<150)) continue;
                switch(sensor.Name) {
                    case "CPU Package":case "Core (Tdie)":case "Core (Tctl/Tdie)":package=value;break;
                    case "Core (Tctl)":if(double.IsNaN(package)) package=value;break;
                    case "Core Max":max=value;break;
                }
            }
        }
        data.Write(0,0L);
        data.Write(8,package);data.Write(16,max);data.Write(24,watts);
        data.Write(0,Stopwatch.GetTimestamp());
    }
    void Collect() {
        var waits=new WaitHandle[]{stop,request};
        using(var data=shared.CreateViewAccessor()) {
            while(WaitHandle.WaitAny(waits)==1) {
                Computer cpu=null;
                try {
                    cpu=new Computer{IsCpuEnabled=true};
                    cpu.Open();
                    do {
                        Sample(cpu,data);
                        if(stop.WaitOne(2000)) return;
                    } while(WaitHandle.WaitAny(waits,3500)==1);
                } catch(Exception ex) {Debug.WriteLine(ex);stop.WaitOne(3000);}
                finally {
                    data.Write(0,0L);
                    try {if(cpu!=null)cpu.Close();}catch(Exception ex){Debug.WriteLine(ex);}
                }
            }
        }
    }
}
