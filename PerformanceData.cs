using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

public enum PerformanceStyle { Mono,Ring,Linear,Gauge,Graph,Matrix,Orbit,Terminal }
public class PerformanceSettings {
    public PerformanceStyle Style;
    public string[] Items={"CPU","GPU","RAM"};
    public bool Details=true,FollowTheme=true,Alerts=true,Segments,RoundDots=true,Bars=true;
    public int Interval=1000,Seconds=60,Palette,Primary;
    public double Opacity,LoadLimit=90,TempLimit=85;
    public string Color="#87EB00";
    public void Normalize() {
        Items=(Items??new string[0]).Where(Metric.All.ContainsKey).Distinct().Take(6).ToArray();
        if(Items.Length==0) Items=new[]{"CPU","GPU","RAM"};
        if(Primary<0 || Primary>=Items.Length) Primary=0;
        if(Interval!=500 && Interval!=2000) Interval=1000;
        if(Seconds!=30 && Seconds!=300) Seconds=60;
    }
}

sealed class Metric {
    public static readonly Dictionary<string,Metric> All=new Dictionary<string,Metric>();
    public readonly string Key,Name,Unit,Extra;
    public readonly double Scale;
    public bool Load {get {return Unit=="%" && Key!="BAT";}}
    public bool HasThermalReading {get {return Key=="CPU" || Key=="GPU";}}
    public bool Temperature {get {return Unit=="°C";}}
    Metric(string key,string name,string unit,double scale=100,string extra=null) {
        Key=key;Name=name;Unit=unit;Scale=scale;Extra=extra;
        All.Add(key,this);
    }
    static Metric() {
        new Metric("CPU","CPU 总使用率","%",100,"CPU °C");
        new Metric("CPU MHz","CPU 当前频率","MHz",6000);
        new Metric("CPU °C","CPU 温度","°C",100,"CPU W");
        new Metric("CPU W","CPU 功耗","W",250);
        new Metric("GPU","GPU 使用率","%",100,"GPU °C");
        new Metric("GPU °C","GPU 温度","°C",100,"GPU W");
        new Metric("GPU MHz","GPU 核心频率","MHz",3500);
        new Metric("VRAM","显存使用率","%",100,"VRAM GB");
        new Metric("VRAM GB","显存总容量","GiB",32);
        new Metric("GPU W","GPU 功耗","W",500);
        new Metric("RAM","内存使用率","%",100,"USED");
        new Metric("USED","已用内存","GiB",64,"TOTAL");
        new Metric("FREE","可用内存","GiB",64);
        new Metric("TOTAL","内存总容量","GiB",128);
        new Metric("DISK","系统盘活动时间","%",100,"SSD °C");
        new Metric("SPACE","系统盘已用容量","GiB",1024,"CAP");
        new Metric("CAP","系统盘总容量","GiB",1024);
        new Metric("READ","系统盘读取","MiB/s",1000);
        new Metric("WRITE","系统盘写入","MiB/s",1000);
        new Metric("SSD °C","SSD 温度（最高）","°C");
        new Metric("MB °C","主板温度","°C");
        new Metric("MAX °C","CPU 核心最高温度","°C");
        new Metric("VRM °C","供电温度","°C");
        new Metric("TX","上传速度","MiB/s",125,"TX SUM");
        new Metric("RX","下载速度","MiB/s",125,"RX SUM");
        new Metric("TX SUM","累计上传","GiB",1024);
        new Metric("RX SUM","累计下载","GiB",1024);
        new Metric("FAN","风扇转速","RPM",4000);
        new Metric("FPS","桌面合成帧率","fps",240,"FRAME");
        new Metric("AVG FPS","桌面平均帧率（60 秒）","fps",240);
        new Metric("FRAME","桌面平均帧时间","ms",50);
        new Metric("UPTIME","系统运行时长","h",168);
        new Metric("BAT","电池电量","%",100,"CHARGE");
        new Metric("CHARGE","充电状态","",1);
        for(int i=0;i<Environment.ProcessorCount;i++) new Metric("C"+i,"逻辑核心 "+i,"%");
    }
    public string Number(double value) {
        if(double.IsNaN(value)) return "N/A";
        if(Key=="CHARGE") return value==1?"ON":"OFF";
        return value.ToString(value>=100 || Temperature || Unit=="%" || Unit=="RPM"?"0":value<1 && value>0?"0.00":"0.0",CultureInfo.InvariantCulture);
    }
    public string Format(double value) {return Number(value)+(double.IsNaN(value)?"":Unit);}
    public double Fraction(double value,HardwareSample data) {
        double scale=Scale;
        if(Key=="SPACE") scale=data["CAP"];
        if(Key=="USED" || Key=="FREE") scale=data["TOTAL"];
        return double.IsNaN(value) || !(scale>0)?0:Math.Max(0,Math.Min(1,value/scale));
    }
}

sealed class HardwareSample {
    public readonly double Time=Board.Now;
    public string CpuSource;
    public void MergeMissing(HardwareSample source) {
        foreach(var pair in source.values) if(!values.ContainsKey(pair.Key)) {
            this[pair.Key]=pair.Value;
            if(pair.Key=="CPU °C") CpuSource=source.CpuSource;
        }
    }
    readonly Dictionary<string,double> values=new Dictionary<string,double>();
    public double this[string key] {
        get {double v;return key!=null && values.TryGetValue(key,out v)?v:double.NaN;}
        set {if(value>=0 && !double.IsInfinity(value)) values[key]=value;}
    }
}

sealed class MonitorHistory {
    public static readonly MonitorHistory Empty=new MonitorHistory(new HardwareSample[0]);
    public readonly HardwareSample[] Samples;
    public readonly HardwareSample Latest;
    MonitorHistory(HardwareSample[] samples) {
        Samples=samples;Latest=samples.LastOrDefault()??new HardwareSample();
    }
    public MonitorHistory Append(HardwareSample next) {
        int first=Math.Max(0,Samples.Length-601);
        while(first<Samples.Length && Samples[first].Time<next.Time-301000) first++;
        var result=new HardwareSample[Samples.Length-first+1];
        Array.Copy(Samples,first,result,0,result.Length-1);
        result[result.Length-1]=next;
        return new MonitorHistory(result);
    }
}
