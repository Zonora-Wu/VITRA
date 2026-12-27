using System;
using LibreHardwareMonitor.Hardware;

// Only enable selected groups. The library opens an already installed driver.
sealed class LibreSensors : IDisposable {
    readonly Computer computer=new Computer();
    public LibreSensors(SensorNeeds needs) {
        computer.IsCpuEnabled=(needs&SensorNeeds.Cpu)!=0;
        computer.IsMotherboardEnabled=(needs&SensorNeeds.Board)!=0;
        try {computer.Open();} catch {computer.Close();throw;}
    }
    public void Read(HardwareSample s) {
        foreach(var hardware in computer.Hardware) Visit(hardware,s);
        if(!double.IsNaN(s["CPU °C"])) s.CpuSource="LibreHardwareMonitor";
    }
    static void Visit(IHardware hw,HardwareSample s) {
        hw.Update();
        foreach(var sensor in hw.Sensors) {
            var value=sensor.Value;
            if(value.HasValue) SensorReader.Map(hw.Identifier.ToString(),sensor.SensorType.ToString(),sensor.Name,value.Value,s);
        }
        foreach(var child in hw.SubHardware) Visit(child,s);
    }
    public void Dispose(){computer.Close();}
}
