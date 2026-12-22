using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

// The optional command bridge only publishes allowlisted fields in session memory.
// No prompts, credentials, raw hook payloads or usage history are stored.
sealed partial class AgentFeed : IDisposable {
    static readonly string Channel=@"Local\VITRA.AgentFeed.1"+(Environment.GetEnvironmentVariable("VITRA_AGENT_TEST")=="1"?".test":"");
    const int Size=65536;
    MemoryMappedFile memory;
    static readonly string[] fields={"model","plan","provider","balance","credits","spent","limit","extra","remaining","requests","total","reset","cost","context","five","week","fiveReset","weekReset"};
    static readonly string[] states={"start","working","edit","run","wait","done","fail","idle"};
    static string Text(Map m,string key) {
        object value;
        if(m==null || !m.TryGetValue(key,out value) || value==null || value is Map || value is Array) return "";
        string s=Convert.ToString(value,CultureInfo.InvariantCulture).Trim();
        return s.Length>64 || s.Any(Char.IsControl)?"":s;
    }
    static Map Child(Map m,string key) {
        object v;
        return m!=null && m.TryGetValue(key,out v)?v as Map:null;
    }
    static bool Number(string s,out double n) {
        return double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out n) && n>=0 && n<1e15;
    }
    static long Stamp(Map m,string key) {
        long n;
        return long.TryParse(Text(m,key),out n) && n>0 && n<253402300799?n:0;
    }
    static void Window(Map source,Map target,string key) {
        double used;
        if(!Number(Text(source,"used_percentage"),out used) || used>100) return;
        target[key]=(100-used).ToString("0.#",CultureInfo.InvariantCulture);
        target[key+"Reset"]=Text(source,"resets_at");
    }
    static Map Load(MemoryMappedViewAccessor view) {
        int n=view.ReadInt32(0);
        if(n<1 || n>Size-4) return new Map();
        byte[] bytes=new byte[n];
        view.ReadArray(4,bytes,0,n);
        return new JavaScriptSerializer().Deserialize<Map>(Encoding.UTF8.GetString(bytes))??new Map();
    }
    static void Save(MemoryMappedViewAccessor view,Map data) {
        byte[] bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data));
        if(bytes.Length>=Size-4) return;
        view.Write(0,0);
        view.WriteArray(4,bytes,0,bytes.Length);
        view.Write(0,bytes.Length);
    }
    static bool Enter(Mutex mutex) {
        try {return mutex.WaitOne(150);} catch(AbandonedMutexException) {return true;}
    }
    public static int Publish(string[] args) {
        try {
            if(args.Length<2 || args[1].Length>36 || args[1].Any(Char.IsControl)) return 0;
            string name=args[1],state=args.Length>2?args[2]:"";
            Map input=new Map();
            if(Console.IsInputRedirected) {
                var reader=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8);
                var buf=new char[262144];
                int count=reader.ReadBlock(buf,0,buf.Length);
                if(count>0 && count<buf.Length) {
                    try {input=new JavaScriptSerializer().Deserialize<Map>(new string(buf,0,count))??input;}
                    catch(ArgumentException) {}
                }
            }
            if(name=="Claude Code" && args.Length==2) {
                string display=Text(Child(input,"model"),"display_name");
                if(display!="") Console.WriteLine(display);
            }
            using(var mm=MemoryMappedFile.OpenExisting(Channel))
            using(var mutex=new Mutex(false,Channel+".lock"))
            using(var view=mm.CreateViewAccessor()) {
                if(!Enter(mutex)) return 0;
                try {
                    var all=Load(view);
                    if(all.Count>=24 && !all.ContainsKey(name)) return 0;
                    var item=Child(all,name)??new Map();
                    long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    if(now-Stamp(item,"at")>3600) item=new Map();
                    if(Text(input,"reset")!="" && Text(input,"reset")!=Text(item,"reset"))
                        foreach(string k in new[]{"credits","spent","remaining","requests","extra","balance"}) item.Remove(k);
                    foreach(string k in fields) {
                        if(Text(input,k)!="") item[k]=Text(input,k);
                    }
                    if(fields.Any(k=>k!="model" && k!="plan" && k!="provider" && Text(input,k)!="") || Child(input,"rate_limits")!=null)
                        item["measured"]=now;
                    if(name=="Claude Code") {
                        if(Text(Child(input,"model"),"display_name")!="") item["model"]=Text(Child(input,"model"),"display_name");
                        Window(Child(Child(input,"rate_limits"),"five_hour"),item,"five");
                        Window(Child(Child(input,"rate_limits"),"seven_day"),item,"week");
                        if(Child(input,"context_window")!=null) item["context"]=Text(Child(input,"context_window"),"used_percentage");
                    }
                    if(state=="done" && (Text(input,"status")=="error" || Text(input,"status")=="failed")) state="fail";
                    string tool=Text(input,"tool_name")+Text(input,"toolName");
                    if(state=="working") {
                        if(tool.IndexOf("edit",StringComparison.OrdinalIgnoreCase)>=0 || tool.IndexOf("write",StringComparison.OrdinalIgnoreCase)>=0) state="edit";
                        else if(tool.IndexOf("command",StringComparison.OrdinalIgnoreCase)>=0 || tool.IndexOf("shell",StringComparison.OrdinalIgnoreCase)>=0) state="run";
                    }
                    if(states.Contains(state)) {
                        if(state=="start" || Stamp(item,"started")==0 || new[]{"done","idle","fail"}.Contains(Text(item,"state"))) {
                            item["started"]=now;item["wait"]=0;item["waiting"]=0;
                        }
                        long since=Stamp(item,"waiting");
                        if(state=="wait" && since==0) item["waiting"]=now;
                        if(state!="wait" && since>0) {item["wait"]=Stamp(item,"wait")+now-since;item["waiting"]=0;}
                        item["state"]=state;item["changed"]=now;
                    }
                    item["at"]=now;
                    all[name]=item;
                    Save(view,all);
                } finally {mutex.ReleaseMutex();}
            }
        } catch(Exception e) {Debug.WriteLine(e.GetType().Name);}
        return 0;
    }
    static string Numeric(Map data,string key,string prefix="",string suffix="",double max=1e15) {
        double n;
        if(!Number(Text(data,key),out n) || n>max) return "";
        return prefix+n.ToString("0.####",CultureInfo.InvariantCulture)+suffix;
    }
    static string Join(params string[] parts) {return String.Join("    ",parts.Where(p=>p!=""));}
    static string Ratio(Map m,string key,string total,string label) {
        string current=Numeric(m,key),maximum=Numeric(m,total);
        return current==""?"":label+current+(maximum==""?"":" / "+maximum);
    }
    public static void Apply(AgentTurn t,Map m,bool privacy,int linger) {
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),changed=Stamp(m,"changed");
        if(now-Stamp(m,"at")>3600 || Stamp(m,"at")>now+5) return;
        string state=Text(m,"state");
        bool done=state=="done" || state=="fail";
        bool recent=t.Updated==default(DateTime) || DateTimeOffset.FromUnixTimeSeconds(changed).UtcDateTime>=t.Updated.AddSeconds(-1);
        if(recent && t.Idle && (done || state=="idle")) t.State="空闲";
        if(changed>0 && recent && states.Contains(state) && state!="idle" && (!done || now-changed<linger)) {
            t.Idle=false;
            t.Updated=DateTimeOffset.FromUnixTimeSeconds(changed).UtcDateTime;
            t.Started=DateTimeOffset.FromUnixTimeSeconds(Stamp(m,"started")).UtcDateTime;
            t.State=state=="wait"?"等待确认":state=="edit"?"编辑文件":state=="run"?"执行命令":
                state=="start"?"思考中":state=="done"?"已完成":state=="fail"?"出错":"执行中";
            if(done) t.Finished=t.Updated;
            t.Wait=TimeSpan.FromSeconds(Stamp(m,"wait"));
            if(state=="wait") t.WaitingSince=DateTimeOffset.FromUnixTimeSeconds(Stamp(m,"waiting")).UtcDateTime;
        }
        if(privacy) return;
        if(Text(m,"model")!="") t.Model=Text(m,"model");
        long measured=Stamp(m,"measured");
        if(measured!=0 && now-measured>3600) return;
        string plan=Text(m,"plan"),credits=Numeric(m,"credits","积分 "),remaining=Numeric(m,"remaining","剩余 ","%",100);
        long reset=Stamp(m,"reset");
        string time=reset>now?DateTimeOffset.FromUnixTimeSeconds(reset).LocalDateTime.ToString("MM-dd HH:mm")+" 重置":"";
        bool valid=reset==0 || reset>now;
        switch(t.Name) {
            case "Claude Code":
                string first=Numeric(m,"five","","%",100),second=Numeric(m,"week","","%",100);
                if(first!="" || second!="") t.Limits=new CodexLimits{At=DateTimeOffset.FromUnixTimeSeconds(measured!=0?measured:Stamp(m,"at")).UtcDateTime,
                    Primary=first,Secondary=second,FirstLabel="5小时",SecondLabel="7天",Reset=Text(m,"fiveReset"),NextReset=Text(m,"weekReset"),Credits=""};
                t.Context=Numeric(m,"context","","%",100);
                break;
            case "GitHub Copilot":
                t.Info=Join(plan,valid?Ratio(m,"credits","limit","剩余积分 "):"",valid?Numeric(m,"spent","已用 "):"",time);break;
            case "Cursor":
                t.Info=Join(plan,valid?Numeric(m,"balance","剩余 $"):"",valid?Numeric(m,"extra","额外 $"):"",time);break;
            case "Antigravity":
                t.Info=Join(valid?remaining:"",credits,time);break;
            case "Gemini Code Assist":
                t.Info=Join(valid?Ratio(m,"requests","total","今日剩余 "):"",time);break;
            case "OpenCode":
                t.Model=Join(Text(m,"provider"),t.Model);
                t.Info=Join(Numeric(m,"cost","$"),Numeric(m,"context","上下文 ","%",100));break;
            default: t.Info=Join(valid?remaining:"",credits,time);break;
        }
    }
    public static string Tail(string path,int bytes) {
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
            long start=Math.Max(0,f.Length-bytes);f.Position=start;
            byte[] data=new byte[bytes];
            string result=Encoding.UTF8.GetString(data,0,f.Read(data,0,bytes));
            return start==0?result:result.Substring(result.IndexOf('\n')+1);
        }
    }
    public void Read(Dictionary<string,AgentTurn> seen,Dictionary<string,Process> hosts,bool privacy,int linger) {
        foreach(var turn in seen.Values) {
            try {
                if(turn.Name=="Claude Code") Claude(turn,privacy,linger);
                if(turn.Name=="OpenCode") OpenCode(turn,privacy,linger);
            } catch(Exception e) {Debug.WriteLine(e.GetType().Name);}
        }
        try {
            if(memory==null) memory=MemoryMappedFile.CreateOrOpen(Channel,Size);
            using(var mutex=new Mutex(false,Channel+".lock"))
            using(var view=memory.CreateViewAccessor()) {
                if(!Enter(mutex)) return;
                try {
                    var all=Load(view);
                    bool dirty=false;
                    foreach(string name in all.Keys.ToArray()) {
                        Map m=Child(all,name);
                        AgentTurn turn;
                        if(!seen.TryGetValue(name,out turn)) {
                            var editor=hosts.Values.FirstOrDefault();
                            if(editor==null || DateTimeOffset.UtcNow.ToUnixTimeSeconds()-Stamp(m,"at")>120 ||
                               (name!="GitHub Copilot" && name!="Gemini Code Assist" && name!="Claude Code")) {
                                all.Remove(name);dirty=true;continue;
                            }
                            seen[name]=turn=new AgentTurn{Name=name,Id=name,Host=editor.ProcessName,ProcessId=editor.Id,Idle=true,State="空闲"};
                        }
                        Apply(turn,m,privacy,linger);
                    }
                    if(dirty) Save(view,all);
                } finally {mutex.ReleaseMutex();}
            }
        } catch(Exception e) {Debug.WriteLine(e.GetType().Name);}
    }
    public void Dispose() {if(memory!=null) {memory.Dispose();memory=null;}}
}
