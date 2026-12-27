using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Globalization;
using System.Xml;
using System.Management;
using System.Reflection;
using System.Diagnostics;

[Flags]
enum SensorNeeds { None=0, Cpu=1, Board=2, Disk=4, Graphics=8, All=15 }

// This object belongs to the existing background HardwareReader. No second timer.
sealed class ThermalSensors : IDisposable {
    SensorNeeds last;
    HardwareSample cached;
    double next,probeAt;
    IDisposable device;
    Action<HardwareSample> read;
    public static SensorNeeds Required(string[] keys,bool details) {
        var mask=SensorNeeds.None;
        if(keys==null) return mask;
        foreach(string key in keys) {
            switch(key) {
                case "CPU":if(details) mask|=SensorNeeds.Cpu;break;
                case "CPU °C":case "CPU W":case "MAX °C":mask|=SensorNeeds.Cpu;break;
                case "FAN":case "MB °C":case "VRM °C":mask|=SensorNeeds.Board;break;
                case "DISK":if(details) mask|=SensorNeeds.Disk;break;
                case "SSD °C":mask|=SensorNeeds.Disk;break;
                case "GPU":case "GPU °C":case "GPU MHz":case "GPU W":case "VRAM":case "VRAM GB":mask|=SensorNeeds.Graphics;break;
            }
        }
        return mask;
    }
    static ThermalSensors() {
        AppDomain.CurrentDomain.AssemblyResolve+=(sender,args)=>{
            if(new AssemblyName(args.Name).Name!="LibreHardwareMonitorLib") return null;
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"third_party","LibreHardwareMonitor","LibreHardwareMonitorLib.dll");
            return File.Exists(path)?Assembly.LoadFrom(path):null;
        };
    }
    public void Read(HardwareSample target,SensorNeeds needs,Action<HardwareSample> wmi) {
        if((needs&SensorNeeds.Cpu)!=0 && !CpuAccess.Running && CpuAccess.ReadService(target) &&
            !double.IsNaN(target["CPU °C"])) needs&=~SensorNeeds.Cpu;
        if(last!=needs) {
            Dispose();last=needs;next=probeAt=0;
        }
        if(needs==SensorNeeds.None) return;
        if(target.Time>=next || cached==null) {
            cached=new HardwareSample();
            next=target.Time+1950;
            var local=needs&(SensorNeeds.Cpu|SensorNeeds.Board);
            if(local!=0 && device==null && target.Time>=probeAt && CpuAccess.Elevated) {
                probeAt=target.Time+15000;
                try {
                    using(var service=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO"))
                    using(var install=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                        if(service!=null || install!=null) Open(local);
                } catch(Exception ex){Debug.WriteLine(ex.Message);}
            }
            if(read!=null) {
                try {read(cached);}
                catch(Exception ex){
                    Debug.WriteLine(ex.Message);
                    Dispose();
                    cached=new HardwareSample();
                    probeAt=target.Time+15000;
                }
            }
            if((needs&SensorNeeds.Disk)!=0) {
                try {ReadStorage(cached);} catch(Exception ex){Debug.WriteLine(ex.Message);}
            }
            bool graphicsMissing=(needs&SensorNeeds.Graphics)!=0 && double.IsNaN(target["GPU °C"]);
            bool storageMissing=(needs&SensorNeeds.Disk)!=0 && double.IsNaN(cached["SSD °C"]);
            if(Missing(local,cached) || graphicsMissing) {
                try {cached.MergeMissing(AidaSensors.Read());} catch(Exception ex){Debug.WriteLine(ex.Message);}
            }
            if(Missing(local,cached) || storageMissing || graphicsMissing) {
                var external=new HardwareSample();
                wmi(external);
                external.CpuSource="WMI";
                cached.MergeMissing(external);
            }
        }
        if((needs&SensorNeeds.Cpu)!=0 && !CpuAccess.Elevated) CpuAccess.Read(target);
        target.MergeMissing(cached);
    }
    static bool Missing(SensorNeeds needs,HardwareSample s) {
        return ((needs&SensorNeeds.Cpu)!=0 && (double.IsNaN(s["CPU °C"]) || double.IsNaN(s["CPU W"]) || double.IsNaN(s["MAX °C"]))) ||
            ((needs&SensorNeeds.Board)!=0 && (double.IsNaN(s["FAN"]) || double.IsNaN(s["MB °C"]) || double.IsNaN(s["VRM °C"])));
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    void Open(SensorNeeds needs) {
        var reader=new LibreSensors(needs);
        device=reader;read=reader.Read;
    }
    public void Dispose() {
        var old=device;device=null;read=null;cached=null;
        if(old!=null) try {old.Dispose();} catch(Exception ex){Debug.WriteLine(ex.Message);}
    }
    static void ReadStorage(HardwareSample sample) {
        using(var search=new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage","SELECT * FROM MSFT_PhysicalDisk WHERE MediaType=4"))
        using(var disks=search.Get())
            foreach(ManagementObject disk in disks) using(disk)
            using(var counters=disk.GetRelated("MSFT_StorageReliabilityCounter"))
                foreach(ManagementObject counter in counters) using(counter) {
                    if(counter["Temperature"]!=null) Max(sample,"SSD °C",Convert.ToDouble(counter["Temperature"]));
                }
    }
    public static void Max(HardwareSample s,string key,double value) {
        if(value>0 && value<150 && (double.IsNaN(s[key]) || value>s[key])) s[key]=value;
    }
}

static class AidaSensors {
    public static HardwareSample Read() {
        using(var map=MemoryMappedFile.OpenExisting("AIDA64_SensorValues",MemoryMappedFileRights.Read))
        using(var stream=map.CreateViewStream(0,0,MemoryMappedFileAccess.Read)) {
            var bytes=new byte[(int)Math.Min(stream.Length,262144)];
            int n=stream.Read(bytes,0,bytes.Length);
            int end=Array.IndexOf(bytes,(byte)0,0,n);
            if(end<=0) return new HardwareSample();
            return Parse(Encoding.Default.GetString(bytes,0,end));
        }
    }
    internal static HardwareSample Parse(string input) {
        var result=new HardwareSample{CpuSource="AIDA64"};
        var document=new XmlDocument{XmlResolver=null};
        var options=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=262200};
        using(var reader=XmlReader.Create(new StringReader("<s>"+input+"</s>"),options)) document.Load(reader);
        foreach(XmlNode row in document.DocumentElement.ChildNodes) {
            var id=row["id"];var number=row["value"];
            double v;
            if(id==null || number==null || !double.TryParse(number.InnerText.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out v)) continue;
            string key=id.InnerText;
            if(row.Name=="temp" && v>0 && v<150) {
                if(key=="TCPUPKG") result["CPU °C"]=v;
                if(key.StartsWith("TCC-1-",StringComparison.Ordinal)) ThermalSensors.Max(result,"MAX °C",v);
                if(key=="TMOBO") result["MB °C"]=v;
                if(key=="TGPU1" || key=="TGPU1DIO") result["GPU °C"]=v;
                if(key=="TVRM" || key=="TCPUVRM") result["VRM °C"]=v;
            }
            if(row.Name=="fan" && key=="FCPU") result["FAN"]=v;
            if(row.Name=="pwr" && key=="PCPUPKG") result["CPU W"]=v;
        }
        return result;
    }
}
