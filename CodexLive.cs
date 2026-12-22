using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

interface IAgentSource : IDisposable {
    AgentTurn[] Active {get;}
    void Poll(bool enabled,bool privacy,int linger);
}

sealed class CodexLimits {
    public DateTime At;
    public string Primary,Secondary,FirstLabel,SecondLabel,Reset,NextReset,Credits;
    public string Summary(DateTime now,bool details=false) {
        var values=new List<string>();
        if(Credits!="") values.Add("积分余额 "+Credits);
        AddWindow(values,FirstLabel,Primary,Reset,now,details);
        AddWindow(values,SecondLabel,Secondary,NextReset,now,details);
        if(values.Count==0) return "";
        if(details) values.Add("最近更新   "+At.ToLocalTime().ToString("MM-dd HH:mm"));
        return String.Join(details?"\n":"     ",values);
    }
    public string Compact(DateTime now) {
        var result=new List<string>();
        long next=long.MaxValue;
        foreach(bool first in new[]{true,false}) {
            string quota=first?Primary:Secondary;
            if(String.IsNullOrEmpty(quota)) continue;
            long stamp;
            if(long.TryParse(first?Reset:NextReset,out stamp) && stamp>0 && stamp<=253402300799) {
                if(DateTimeOffset.FromUnixTimeSeconds(stamp).UtcDateTime<=now) continue;
                next=Math.Min(stamp,next);
            }
            result.Add((first?FirstLabel:SecondLabel).Replace("小时","H").Replace("天","D")+" "+quota);
        }
        if(!String.IsNullOrEmpty(Credits)) result.Add("积分 "+Credits);
        if(next!=long.MaxValue) {
            var span=DateTimeOffset.FromUnixTimeSeconds(next).UtcDateTime-now;
            result.Add("重置 "+(int)span.TotalHours+":"+span.Minutes.ToString("00"));
        }
        return String.Join("   ",result);
    }
    static void AddWindow(List<string> values,string label,string quota,string reset,DateTime now,bool details) {
        if(quota=="") return;
        long epoch;
        if(long.TryParse(reset,out epoch) && epoch>0 && epoch<=253402300799) {
            var time=DateTimeOffset.FromUnixTimeSeconds(epoch);
            if(time.UtcDateTime<=now) {
                if(details) values.Add(label+"   等待更新");
                return;
            }
            if(details) quota+="   ·   "+time.LocalDateTime.ToString("MM-dd HH:mm")+" 重置";
        }
        values.Add(label+" 剩余 "+quota);
    }
}

sealed class AgentTurn {
    public string Id,Project="",Model="",Task="",File="",State="",Tokens="",Context="";
    public CodexLimits Limits;
    public string Name="Codex",Host="Codex",Info="",IconPath="";
    public int ProcessId;
    public string Brief(bool privacy) {
        if(privacy) return State;
        return String.Join("    ",new[]{Model,Limits==null?Info:Limits.Compact(DateTime.UtcNow)}.Where(v=>v!="").DefaultIfEmpty(State));
    }
    public bool Idle;
    public string Balance {get {return Limits==null?Info:Limits.Summary(DateTime.UtcNow);}}
    public DateTime Started,Finished,WaitingSince,Updated;
    public TimeSpan Wait;
    public bool Waiting {get {return WaitingSince!=default(DateTime);}}
    public bool Done {get {return Finished!=default(DateTime);}}
    public int Priority {get {return Idle?0:Waiting?4:State=="出错"?3:Done?1:2;}}
    public AgentTurn Copy() {return (AgentTurn)MemberwiseClone();}
    public TimeSpan WaitingTime(DateTime now) {return Wait+(Waiting?now-WaitingSince:TimeSpan.Zero);}
    public string Clock(DateTime now) {
        var elapsed=(Done?Finished:now)-Started-WaitingTime(now);
        if(elapsed<TimeSpan.Zero) elapsed=TimeSpan.Zero;
        return elapsed.TotalHours>=1?elapsed.ToString(@"hh\:mm\:ss"):elapsed.ToString(@"mm\:ss");
    }
    public void Resume(DateTime at) {
        if(Waiting) Wait+=at-WaitingSince;
        WaitingSince=default(DateTime);
    }
    public string Details(bool privacy) {
        DateTime now=DateTime.UtcNow;
        var lines=new List<string>{Name+"   ·   "+State};
        if(!privacy) {
            if(Project!="") lines.Add(Project);
            if(Task!="") lines.Add(Task);
            if(File!="") lines.Add(File);
        }
        if(!privacy && Model!="") lines.Add("模型   "+Model);
        if(!Idle) lines.Add("执行   "+Clock(now)+"      等待   "+WaitingTime(now).ToString(@"hh\:mm\:ss"));
        if(!privacy) {
            if(Limits!=null) lines.Add(Limits.Summary(now,true));
            if(Info!="") lines.Add(Info);
            if(Tokens!="") lines.Add("会话 Token   "+Tokens);
            if(Context!="") lines.Add("上下文估算   "+Context);
        }
        return String.Join("\n",lines);
    }
}

// Read only live turn metadata from the existing Codex session stream.
sealed class CodexLive {
    readonly string root;
    readonly Dictionary<string,Session> sessions=new Dictionary<string,Session>(StringComparer.OrdinalIgnoreCase);
    DateTime nextDiscovery;
    public void Clear() {sessions.Clear();nextDiscovery=DateTime.MinValue;}
    public CodexLive(string directory=null) {
        string home=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(String.IsNullOrEmpty(home)) home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        root=directory??Path.Combine(home,"sessions");
    }
    static AgentTurn[] Idle(CodexLimits limits) {
        return new[]{new AgentTurn{Idle=true,Id="codex-idle",State="空闲",Limits=limits}};
    }
    public AgentTurn[] Scan(bool privacy,int linger) {
        DateTime now=DateTime.UtcNow;
        if(!Directory.Exists(root)) {sessions.Clear();return Idle(null);}
        // DirectoryInfo already supplies size and timestamps. Keep only the top 24
        // instead of sorting every historical session and re-opening each path.
        var recent=new List<FileInfo>(25);
        if(now>=nextDiscovery) {
            foreach(var file in new DirectoryInfo(root).EnumerateFiles("*.jsonl",SearchOption.AllDirectories))
                KeepRecent(recent,file);
            nextDiscovery=now.AddSeconds(8);
        } else {
            var today=DateTime.Now.Date;
            var days=new HashSet<DateTime>{today,today.AddDays(-1),now.Date};
            var pending=new HashSet<string>(sessions.Keys,StringComparer.OrdinalIgnoreCase);
            foreach(var day in days) {
                var folder=new DirectoryInfo(Path.Combine(root,day.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture)));
                if(!folder.Exists) continue;
                foreach(var file in folder.EnumerateFiles("*.jsonl")) {
                    pending.Remove(file.FullName);
                    KeepRecent(recent,file);
                }
            }
            foreach(var path in pending) {
                var file=new FileInfo(path);
                if(file.Exists) KeepRecent(recent,file);
            }
        }
        var files=recent
            .Where((f,i)=>now-f.LastWriteTimeUtc<TimeSpan.FromHours(6) || (!privacy && i<3)).ToArray();
        foreach(var old in sessions.Keys.Except(files.Select(f=>f.FullName)).ToArray()) sessions.Remove(old);
        foreach(var file in files) {
            Session session;
            if(!sessions.TryGetValue(file.FullName,out session) || session.Offset>file.Length)
                sessions[file.FullName]=session=new Session();
            try {if(session.Offset!=file.Length) session.Read(file,privacy);}
            catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {}
            var turn=session.Turn;
            if(turn!=null && (turn.Done?(now-turn.Finished).TotalSeconds>=linger:(now-turn.Updated).TotalMinutes>=60))
                session.Turn=null;
        }
        var limits=privacy?null:sessions.Values.Select(s=>s.Limits).Where(l=>l!=null).OrderByDescending(l=>l.At).FirstOrDefault();
        var turns=sessions.Values.Select(s=>s.Turn).Where(t=>t!=null)
            .OrderByDescending(t=>t.Priority).ThenByDescending(t=>t.Updated).Select(t=>t.Copy()).ToArray();
        foreach(var turn in turns) turn.Limits=limits;
        if(turns.Length!=0) return turns;
        var idle=Idle(limits);
        if(!privacy) idle[0].Model=files.Select(f=>sessions[f.FullName].Model).FirstOrDefault(m=>!String.IsNullOrEmpty(m))??"";
        return idle;
    }
    static void KeepRecent(List<FileInfo> recent,FileInfo file) {
        int pos=recent.Count;
        while(pos>0 && file.LastWriteTimeUtc>recent[pos-1].LastWriteTimeUtc) pos--;
        if(pos==24) return;
        recent.Insert(pos,file);
        if(recent.Count>24) recent.RemoveAt(24);
    }
    sealed class Session {
        public long Offset;
        public string Model;
        public AgentTurn Turn;
        public CodexLimits Limits;
        static string WindowLabel(JsonMap window,string fallback) {
            int minutes;
            if(!int.TryParse(Get(window,"window_minutes"),out minutes) || minutes<=0) return fallback;
            return minutes%1440==0?minutes/1440+"天":minutes%60==0?minutes/60+"小时":minutes+"分钟";
        }
        readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=262144};
        static string Get(JsonMap data,string key) {
            object value;
            return data!=null && data.TryGetValue(key,out value)?Convert.ToString(value,CultureInfo.InvariantCulture):"";
        }
        static JsonMap Child(JsonMap data,string key) {
            object value;
            return data!=null && data.TryGetValue(key,out value)?value as JsonMap:null;
        }
        static string Short(string text) {
            text=text.Replace('\n',' ').Replace('\r',' ').Trim();
            return text.Length>80?text.Substring(0,79)+"…":text;
        }
        static string Quota(JsonMap window) {
            double used;
            if(!double.TryParse(Get(window,"used_percent"),NumberStyles.Float,CultureInfo.InvariantCulture,out used)) return "";
            return Math.Max(0,100-used).ToString("0.#")+"%";
        }
        static readonly byte[] startTag=System.Text.Encoding.ASCII.GetBytes("\"type\":\"task_started\"");
        static readonly byte[] quotaTag=System.Text.Encoding.ASCII.GetBytes("\"rate_limits\":{");
        // Match ASCII markers directly in the UTF-8 buffer. Avoid one large
        // temporary UTF-16 string per block while seeking a long transcript.
        static int FindTag(byte[] data,int length,byte[] tag) {
            for(int i=length-tag.Length;i>=0;i--) {
                if(data[i]!=tag[0] || data[i+1]!=tag[1]) continue;
                int j=2;
                while(j<tag.Length && data[i+j]==tag[j]) j++;
                if(j==tag.Length) return i;
            }
            return -1;
        }
        // Search backward in small overlapping blocks to skip previous turns.
        static long LatestStart(FileStream stream,long end) {
            const int block=65536;
            var bytes=new byte[block+512];
            long floor=Math.Max(0,end-32*1024*1024);
            long task=-1,limits=-1;
            for(long cursor=end;cursor>floor;cursor-=block) {
                long start=Math.Max(floor,cursor-block);
                stream.Position=start;
                int read=stream.Read(bytes,0,(int)Math.Min(bytes.Length,end-start));
                int index=task<0?FindTag(bytes,read,startTag):-1;
                if(task<0 && index>=0) {
                    int newline=Array.LastIndexOf(bytes,(byte)10,index);
                    if(newline>=0 || start==0) task=start+newline+1;
                }
                int quota=limits<0?FindTag(bytes,read,quotaTag):-1;
                if(limits<0 && quota>=0) {
                    int newline=Array.LastIndexOf(bytes,(byte)10,quota);
                    if(newline>=0 || start==0) limits=start+newline+1;
                }
                if(task>=0 && limits>=0) return Math.Min(task,limits);
                if(task>=0 && task-start>=1024*1024) return task;
            }
            return task>=0?task:floor;
        }
        public void Read(FileInfo file,bool privacy) {
            using(var stream=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                long end=stream.Length;
                if(end==0) return;
                stream.Position=end-1;
                if(stream.ReadByte()!=10) return;
                long start=Offset==0?LatestStart(stream,end):Offset;
                stream.Position=start;
                var buffer=new byte[16384];
                using(var line=new MemoryStream()) {
                    bool skip=false;
                    while(stream.Position<end) {
                        int read=stream.Read(buffer,0,(int)Math.Min(buffer.Length,end-stream.Position));
                        if(read==0) return;
                        int segment=0;
                        for(int i=0;i<=read;i++) {
                            if(i<read && buffer[i]!=10) continue;
                            if(line.Length+i-segment>262144) skip=true;
                            if(!skip) line.Write(buffer,segment,i-segment);
                            if(i==read) break;
                            if(!skip && line.Length>20) {
                                string value=System.Text.Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length);
                                if(!value.Contains("\"type\":\"reasoning\"") && !value.Contains("\"type\":\"token_usage_record\"")) {
                                    try {Parse(value,privacy,file.Name);}
                                    catch(ArgumentException) {} catch(InvalidOperationException) {} catch(FormatException) {}
                                }
                            }
                            line.SetLength(0);skip=false;segment=i+1;
                        }
                    }
                }
                Offset=end;
            }
        }
        void Parse(string line,bool privacy,string id) {
            var record=json.Deserialize<JsonMap>(line);
            var data=Child(record,"payload");
            string type=Get(data,"type"),kind=Get(record,"type");
            DateTime at;
            if(!DateTime.TryParse(Get(record,"timestamp"),CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out at)) return;
            if(kind=="event_msg" && type=="task_started") Turn=new AgentTurn{Id=id,Started=at,State="思考中",Updated=at};
            if(!privacy && kind=="event_msg" && type=="token_count") {
                var limits=Child(data,"rate_limits");
                var first=Child(limits,"primary");
                var second=Child(limits,"secondary");
                var credits=Child(limits,"credits");
                string balance=Get(credits,"balance");
                if(Get(credits,"unlimited")=="True") balance="不限";
                if(first!=null || second!=null || balance!="")
                    Limits=new CodexLimits{At=at,Primary=Quota(first),Secondary=Quota(second),Credits=balance,
                        FirstLabel=WindowLabel(first,"当前额度"),SecondLabel=WindowLabel(second,"第二额度"),
                        Reset=Get(first,"resets_at"),NextReset=Get(second,"resets_at")};
            }
            if(Turn==null || Turn.Done) return;
            Turn.Updated=at;
            if(kind=="turn_context") {
                Turn.Model=Model=Get(data,"model");
                if(!privacy) Turn.Project=Path.GetFileName(Get(data,"cwd").TrimEnd('\\','/'));
            }
            if(kind=="event_msg" && type=="token_count" && !privacy) {
                var info=Child(data,"info");
                double total,used;
                if(info!=null) Turn.Tokens=Get(Child(info,"total_token_usage"),"total_tokens");
                if(double.TryParse(Get(info,"model_context_window"),out total) && total>0 &&
                   double.TryParse(Get(Child(info,"last_token_usage"),"total_tokens"),out used))
                    Turn.Context=(used*100/total).ToString("0.#")+"%";
            }
            if(!privacy && kind=="event_msg" && type=="user_message") Turn.Task=Short(Get(data,"message"));
            if(!privacy && kind=="event_msg" && type=="item_completed") {
                var item=Child(data,"item");
                object contents;
                if(Get(item,"type")=="UserMessage" && item.TryGetValue("content",out contents) && contents is System.Collections.IEnumerable)
                    foreach(var part in (System.Collections.IEnumerable)contents) {
                        string text=Get(part as JsonMap,"text");
                        if(text!="" && !text.StartsWith("<")) {Turn.Task=Short(text);break;}
                    }
            }
            if(type=="task_complete" || type=="turn_aborted" || type=="task_failed") {
                Turn.Resume(at);Turn.Finished=at;
                Turn.State=type=="task_complete"?"已完成":type=="task_failed"?"出错":"已中断";
                return;
            }
            string tool=Get(data,"name");
            if(type=="exec_approval_request" || type=="apply_patch_approval_request" || type=="request_user_input" ||
               tool=="request_user_input" || tool=="request_user_input_async") {
                if(!Turn.Waiting) Turn.WaitingSince=at;
                Turn.State="等待确认";return;
            }
            if(type=="function_call_output" || type=="custom_tool_call_output" || type=="exec_command_end" || type=="user_message") {
                Turn.Resume(at);Turn.State="思考中";return;
            }
            if(Turn.Waiting) return;
            if(type=="function_call" || type=="custom_tool_call") {
                Turn.State=tool=="apply_patch"?"编辑文件":tool=="exec_command"?"执行命令":"执行中";
                if(!privacy && tool=="apply_patch") {
                    string patch=Get(data,"input");
                    var match=System.Text.RegularExpressions.Regex.Match(patch,@"\*\*\* (?:Add|Delete|Update) File: ([^\r\n]+)");
                    if(match.Success) Turn.File=Path.GetFileName(match.Groups[1].Value);
                }
            }
            if(type=="agent_message") Turn.State="正在回复";
        }
    }
}
