using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Runtime.Serialization.Json;
using System.IO;

// Persisted JSON values 0..15 belong to retired LED effects.
public enum LightingEffect { Water=16,Sonar,Frost,Comet,Wake,Aurora,Ember,Curtain,Impact,Domino,Fingertip,Sparks,Pulse }
public class LightingLayer {
    [System.Xml.Serialization.XmlIgnore]
    public LightingEffect Effect=LightingEffect.Water;
    [System.Xml.Serialization.XmlElement("Effect"),System.Runtime.Serialization.IgnoreDataMember]
    public string XmlEffect {
        get {return Effect.ToString();}
        set {
            LightingEffect parsed;
            Effect=Enum.TryParse(value,out parsed)?parsed:(LightingEffect)(-1);
        }
    }
    public bool Enabled=true;
    public double Opacity=1,Brightness=.65,Speed=1;
    public int Mode,WaterColor,WaterFade=50;
    internal bool Audio {get {return Effect==LightingEffect.Sparks || Effect==LightingEffect.Pulse;}}
    internal bool Interactive {get {return !Audio && Effect!=LightingEffect.Aurora;}}
    internal bool Visible {get {return Enabled && Brightness*Opacity>0;}}
    public LightingLayer(){WaterDefaults();}
    public void WaterDefaults() {
        Brightness=.65;Speed=1;Mode=Effect==LightingEffect.Water?1:0;WaterColor=0;WaterFade=50;
        Colors="#E5F7FF,#6ADAFF,#AC8DFF,#F7A4CE";
        switch(Effect) {
            case LightingEffect.Aurora:Colors="#43D6C5,#6CA9F8,#AD88FF,#74EFDF";Brightness=.46;break;
            case LightingEffect.Ember:Colors="#FF9754,#FFD99B,#FF7252,#FB6175";Brightness=.86;break;
            case LightingEffect.Curtain:Colors="#A0BFFF,#C9D9FF,#89D9F7,#CCB9FF";break;
            case LightingEffect.Impact:Colors="#87E7FF,#DDFBFF,#A99EFF,#829EFF";break;
            case LightingEffect.Domino:Colors="#E3D2AC,#FFF2D5,#F7B783,#EFAAAA";Brightness=.84;break;
            case LightingEffect.Fingertip:Colors="#91E0D7,#D5FFF7,#93BFF8,#CDAFFF";break;
            case LightingEffect.Sparks:Colors="#FFBF79,#F88871,#FFDEA4,#FFEEDA";WaterColor=1;Brightness=.84;break;
            case LightingEffect.Pulse:Colors="#BCACFF,#FFB2D2,#8FDEFF,#B1A3FF";WaterColor=3;break;
            case LightingEffect.Sonar:Colors="#62E4DE,#BAFCFF,#779BFF,#CCE6FF";break;
            case LightingEffect.Frost:Colors="#C9ECFF,#A2C8FF,#C2BCFF,#FFFFFF";Brightness=.85;break;
            case LightingEffect.Comet:Colors="#FFCC99,#F29EB5,#BBAAFF,#A1EFFF";break;
            case LightingEffect.Wake:Colors="#8BCEFF,#80EADB,#ABD8FF,#D4C5FF";break;
        }
    }
    public string Region="",Colors="#87EB00,#54D6FF,#B870FF";
    public int[] Mask=new int[0];
    internal string CachedColors;
    internal Color[] CachedPalette;
    // Rebuild the scratch tables in linear time, including in-place editor changes.
    readonly bool[] selected=new bool[128];
    internal void Prepare() {
        if(Mask.Length>0) {
            Array.Clear(selected,0,selected.Length);
            foreach(int key in Mask) if((uint)key<128) selected[key]=true;
        }
    }
    internal bool Includes(int id) {return Mask.Length==0 || selected[id];}
    internal Color[] GetPalette() {
        if(CachedPalette==null || CachedColors!=Colors) {
            CachedColors=Colors;
            CachedPalette=(Colors??"").Split(',').Take(12).Select(LightingEngine.Parse).ToArray();
        }
        return CachedPalette;
    }
}
public class LightingProfile {
    internal bool NeedsAudio {
        get {
            foreach(var layer in Layers) if(layer.Visible && layer.Audio) return true;
            return false;
        }
    }
    public bool WaterFullScreen;
    public string Name="默认";
    public int Layout=2;
    public LightingLayer[] Layers={new LightingLayer()};
    public bool Background;
    public void Normalize() {
        Layout=Math.Max(0,Math.Min(5,Layout));
        Layers=(Layers??new LightingLayer[0]).Where(l=>l!=null && Enum.IsDefined(typeof(LightingEffect),l.Effect)).Take(16).ToArray();
        if(Layers.Length==0) Layers=new[]{new LightingLayer()};
        foreach(var l in Layers) {
            l.WaterFade=Math.Max(0,Math.Min(100,l.WaterFade));
            l.WaterColor=Math.Max(0,Math.Min(5,l.WaterColor));
            l.Region=l.Region??"";
            l.Mask=(l.Mask??new int[0]).Where(i=>i>=0 && i<128).Distinct().Take(128).ToArray();
            l.Colors=String.IsNullOrWhiteSpace(l.Colors)?"#87EB00":l.Colors;
            l.Speed=Limit(l.Speed,.25,2);
            l.Brightness=Limit(l.Brightness,0,1);l.Opacity=Limit(l.Opacity,0,1);
            l.Mode=Math.Max(0,Math.Min(2,l.Mode));
        }
    }
    static double Limit(double value,double min,double max) {
        return double.IsNaN(value)?min:Math.Max(min,Math.Min(max,value));
    }
    public static LightingProfile Read(string path) {
        using(var file=File.OpenRead(path)) {
            if(file.Length>1024*1024) throw new InvalidDataException("配置文件过大");
            var p=(LightingProfile)new DataContractJsonSerializer(typeof(LightingProfile)).ReadObject(file);
            p.Normalize();return p;
        }
    }
    public void Write(string path) {
        using(var file=File.Create(path)) new DataContractJsonSerializer(typeof(LightingProfile)).WriteObject(file,this);
    }
    public LightingProfile Copy() {
        var serializer=new System.Xml.Serialization.XmlSerializer(typeof(LightingProfile));
        using(var data=new MemoryStream()) {
            serializer.Serialize(data,this);data.Position=0;
            return (LightingProfile)serializer.Deserialize(data);
        }
    }
}

sealed class LightingEngine {
    public static readonly LightingEngine Shared=new LightingEngine();
    public static readonly string[] Titles={"水波纹","声纳回响","冰裂纹","彗星横扫","打字唤醒","极光","余烬","十字光幕","双向冲击","多米诺","指尖涟漪","节拍星火","音乐冲击波"};
    internal const int Offset=(int)LightingEffect.Water;
    readonly bool[] down=new bool[128];
    KeyboardLayout layout;
    LightingProfile current;
    internal double FrameTime {get;private set;}
    internal readonly WaterHistory Waves=new WaterHistory();
    internal readonly BeatTracker Beats=new BeatTracker();
    public void ResetWater(){Waves.Clear();Beats.Clear();current=null;Array.Clear(down,0,down.Length);}
    public static Color Parse(string text) {
        if(text==null || text.Length>16) return System.Windows.Media.Colors.Black;
        try {return (Color)ColorConverter.ConvertFromString(text);}
        catch(FormatException) {return System.Windows.Media.Colors.Black;}
        catch(NotSupportedException) {return System.Windows.Media.Colors.Black;}
    }
    public bool Animate(LightingProfile profile,double now) {
        foreach(var layer in profile.Layers) {
            if(!layer.Visible) continue;
            if(layer.Effect==LightingEffect.Aurora) return true;
            if(layer.Audio && (Beats.Active(layer,now) || Beats.HasNewBlock)) return true;
        }
        return Waves.Active(profile,now);
    }
    public void CaptureInput(LightingProfile profile,double now) {
        var next=KeyboardLayout.All[profile.Layout];
        if(next!=layout || profile!=current) {
            ResetWater();layout=next;current=profile;
        }
        Waves.Trim(now);
        foreach(var key in layout.Keys) {
            int id=key.Physical;
            bool held=key.Virtual!=0 && Desktop.HeldPhysical(key.Virtual);
            if(held==down[id]) continue;
            if(held) Waves.Add(id,now);
            down[id]=held;
        }
    }
    public void Render(LightingProfile profile,double now,double elapsed) {
        CaptureInput(profile,now);
        FrameTime=now;
        if(profile.NeedsAudio) Beats.Update(AudioAnalyzer.Shared.RecentBlock,now);
        else Beats.Clear();
    }
}
