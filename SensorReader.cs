using System;
using System.Management;
using System.Runtime.InteropServices;
using System.Diagnostics;

sealed class SensorReader : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Utilization {public uint Gpu,Memory;}
    [StructLayout(LayoutKind.Sequential)] struct Memory {public ulong Total,Free,Used;}
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr gpu,out Utilization value);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr gpu,out Memory memory);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr gpu,uint type,out uint value);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr gpu,uint type,out uint value);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr gpu,out uint value);
    IntPtr gpu;
    bool initialized;
    public SensorNeeds Needs=SensorNeeds.All;
    readonly ThermalSensors thermal=new ThermalSensors();
    string provider;
    double retryAt;
    double gpuProbeAt,temperatureAt;
    double gpuTemperature=double.NaN;
    void OpenNvidia() {
        try {
            initialized=nvmlInit_v2()==0;
            if(initialized) nvmlDeviceGetHandleByIndex_v2(0,out gpu);
        } catch(DllNotFoundException) {} catch(EntryPointNotFoundException) {}
    }
    void Nvidia(HardwareSample s) {
        Utilization load;
        Memory memory;
        uint value;
        if(nvmlDeviceGetUtilizationRates(gpu,out load)==0) s["GPU"]=load.Gpu;
        if(nvmlDeviceGetMemoryInfo(gpu,out memory)==0 && memory.Total>0) {
            s["VRAM"]=100.0*memory.Used/memory.Total;
            s["VRAM GB"]=memory.Total/1073741824.0;
        }
        if(nvmlDeviceGetClockInfo(gpu,0,out value)==0) s["GPU MHz"]=value;
        if(s.Time>=temperatureAt) {
            gpuTemperature=nvmlDeviceGetTemperature(gpu,0,out value)==0?value:double.NaN;
            temperatureAt=s.Time+1950;
        }
        s["GPU °C"]=gpuTemperature;
        if(nvmlDeviceGetPowerUsage(gpu,out value)==0) s["GPU W"]=value/1000.0;
    }
    static void Query(string path,string sql,Action<ManagementBaseObject> process) {
        var options=new EnumerationOptions{Timeout=TimeSpan.FromMilliseconds(400),Rewindable=false};
        using(var search=new ManagementObjectSearcher(new ManagementScope(path),new ObjectQuery(sql),options))
        using(var rows=search.Get())
            foreach(ManagementBaseObject row in rows) using(row) process(row);
    }
    static void Sensor(ManagementBaseObject row,HardwareSample s) {
        if(row["Value"]==null) return;
        string id=Convert.ToString(row["Identifier"]).ToLowerInvariant();
        string type=Convert.ToString(row["SensorType"]);
        string name=Convert.ToString(row["Name"]);
        Map(id,type,name,Convert.ToDouble(row["Value"]),s);
    }
    internal static void Map(string id,string type,string name,double value,HardwareSample s) {
        bool cpu=id.Contains("cpu"),graphics=id.Contains("gpu");
        if(type=="Temperature") {
            if(value<=0 || value>=150) return;
            if(cpu && (name=="CPU Package" || name=="Core (Tctl/Tdie)" || name=="Core (Tctl)" || name=="CPU (Tctl/Tdie)" || name=="Core (Tdie)")) s["CPU °C"]=value;
            if(cpu && (name=="Core Max" || name.StartsWith("CPU Core #")) && !name.Contains("Distance") && !name.Contains("TjMax")) ThermalSensors.Max(s,"MAX °C",value);
            if(!cpu && !graphics && (name=="Motherboard" || name=="System")) s["MB °C"]=value;
            if(!graphics && (name=="VRM" || name=="VRM MOS" || name=="CPU VRM")) s["VRM °C"]=value;
            if(graphics && (name=="GPU Core" || name=="GPU Temperature")) s["GPU °C"]=value;
            if(id.Contains("ssd") || id.Contains("nvme")) ThermalSensors.Max(s,"SSD °C",value);
        }
        if(type=="Power" && cpu && name.Contains("Package")) s["CPU W"]=value;
        if(type=="Fan" && double.IsNaN(s["FAN"])) s["FAN"]=value;
        if(!graphics) return;
        if(type=="Power" && double.IsNaN(s["GPU W"])) s["GPU W"]=value;
        if(type=="Clock" && name.Contains("Core") && double.IsNaN(s["GPU MHz"])) s["GPU MHz"]=value;
        if(type=="Load" && name.Contains("Core") && double.IsNaN(s["GPU"])) s["GPU"]=value;
        if(type=="Load" && name=="GPU Memory" && double.IsNaN(s["VRAM"])) s["VRAM"]=value;
        if(name=="GPU Memory Total" && type=="SmallData" && double.IsNaN(s["VRAM GB"])) s["VRAM GB"]=value/1024;
    }
    public void Read(HardwareSample s) {
        if((Needs&SensorNeeds.Graphics)==0) {
            if(initialized) CloseNvidia();
        } else if(gpu==IntPtr.Zero && s.Time>=gpuProbeAt) {
            if(initialized) CloseNvidia();
            OpenNvidia();gpuProbeAt=s.Time+30000;
        }
        if(gpu!=IntPtr.Zero) {
            try {Nvidia(s);} catch(EntryPointNotFoundException) {gpu=IntPtr.Zero;}
        }
        thermal.Read(s,Needs,External);
        if((Needs&SensorNeeds.Graphics)==0 || !double.IsNaN(s["GPU"])) return;
        Engines(s);
    }
    void External(HardwareSample s) {
        if(s.Time>=retryAt) {
            foreach(string path in provider==null?new[]{@"root\LibreHardwareMonitor",@"root\OpenHardwareMonitor"}:new[]{provider}) {
                try {
                    bool any=false;
                    Query(path,"SELECT * FROM Sensor",row=>{any=true;Sensor(row,s);});
                    if(!any) {provider=null;retryAt=s.Time+15000;continue;}
                    provider=path;
                    break;
                } catch(Exception) {provider=null;retryAt=s.Time+15000;}
            }
            if(provider!=null) retryAt=0;
        }
    }
    static void Engines(HardwareSample s) {
        var engines=new System.Collections.Generic.Dictionary<string,double>();
        double peak=double.NaN;
        Query(@"root\CIMV2","SELECT Name,UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine",row=>{
            if(row["UtilizationPercentage"]==null) return;
            string name=Convert.ToString(row["Name"]);
            int index=name.IndexOf("luid_",StringComparison.Ordinal);
            if(index<0) return;
            string engine=name.Substring(index);
            double sum;
            engines.TryGetValue(engine,out sum);
            sum+=Convert.ToDouble(row["UtilizationPercentage"]);
            engines[engine]=sum;
            if(double.IsNaN(peak) || peak<sum) peak=sum;
        });
        s["GPU"]=Math.Min(100,peak);
    }
    void CloseNvidia() {
        if(initialized) nvmlShutdown();
        gpu=IntPtr.Zero;initialized=false;temperatureAt=gpuProbeAt=0;
    }
    public void Dispose() {thermal.Dispose();CloseNvidia();}
}
