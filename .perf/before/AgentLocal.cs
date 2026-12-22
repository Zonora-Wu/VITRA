using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

sealed partial class AgentFeed {
    static readonly string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly JavaScriptSerializer parser=new JavaScriptSerializer{MaxJsonLength=131072};
    static Map Parse(string value) {
        try {return parser.Deserialize<Map>(value);}
        catch(ArgumentException) {} catch(InvalidOperationException) {}
        return null;
    }
    // Session metadata ties a transcript to a live Claude Code process.
    static void Claude(AgentTurn turn,bool privacy,int linger) {
        string root=Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")??Path.Combine(home,".claude");
        string session=Path.Combine(root,"sessions",turn.ProcessId+".json");
        if(!File.Exists(session)) return;
        var meta=Parse(AgentFeed.Tail(session,8192));
        Guid id;
        if(!Guid.TryParse(Text(meta,"sessionId"),out id)) return;
        string cwd=ChildPath(meta);
        if(cwd=="" || !Path.IsPathRooted(cwd)) return;
        string folder=System.Text.RegularExpressions.Regex.Replace(cwd,"[^A-Za-z0-9]","-");
        string path=Path.Combine(root,"projects",folder,id+".jsonl");
        if(!File.Exists(path)) return;
        DateTime started=default(DateTime),updated=default(DateTime);
        string state="";
        foreach(string line in Tail(path,131072).Split('\n')) {
            if(!line.Contains("\"type\":\"assistant\"") && !line.Contains("\"type\":\"user\"") && !line.Contains("\"turn_duration\"")) continue;
            var m=Parse(line);
            DateTime at;
            if(!DateTime.TryParse(Text(m,"timestamp"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out at)) continue;
            string type=Text(m,"type");
            var msg=Child(m,"message");
            if(type=="user") {
                if(Text(m,"isMeta")=="True" || Child(m,"toolUseResult")!=null) continue;
                started=updated=at;state="思考中";
            } else if(type=="assistant") {
                if(!privacy && Text(msg,"model")!="" && Text(msg,"model")!="<synthetic>") turn.Model=Text(msg,"model");
                string reason=Text(msg,"stop_reason");
                updated=at;
                state=Text(m,"isApiErrorMessage")=="True"?"出错":reason=="end_turn" || reason=="stop_sequence"?"已完成":
                    reason=="tool_use"?"执行中":"正在回复";
            } else if(Text(m,"subtype")=="turn_duration") {updated=at;state="已完成";}
        }
        if(state!="") turn.State="空闲";
        bool done=state=="出错" || state=="已完成";
        if(started==default(DateTime) || updated<started || (DateTime.UtcNow-updated).TotalSeconds>=(done?linger:3600)) return;
        turn.State=state;turn.Idle=false;turn.Started=started;turn.Updated=updated;
        if(done) turn.Finished=updated;
    }
    static string ChildPath(Map m) {
        object value;
        return m!=null && m.TryGetValue("cwd",out value)?value as string??"":"";
    }
    // Bounded, read-only lookup for OpenCode installations using the v1 message table.
    [DllImport("winsqlite3")] static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3")] static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)]string sql,int length,out IntPtr stmt,IntPtr tail);
    [DllImport("winsqlite3")] static extern int sqlite3_step(IntPtr stmt);
    [DllImport("winsqlite3")] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int col);
    [DllImport("winsqlite3")] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport("winsqlite3")] static extern int sqlite3_close(IntPtr db);
    static void OpenCode(AgentTurn t,bool privacy,int linger) {
        string root=Environment.GetEnvironmentVariable("XDG_DATA_HOME")??Path.Combine(home,".local","share");
        string path=Path.Combine(root,"opencode","opencode.db");
        if(!File.Exists(path)) return;
        IntPtr db=IntPtr.Zero,stmt=IntPtr.Zero;
        try {
            if(sqlite3_open_v2(System.Text.Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0) return;
            const string sql="SELECT data FROM message WHERE session_id=(SELECT id FROM session WHERE parent_id IS NULL AND time_archived IS NULL ORDER BY time_updated DESC LIMIT 1) AND length(data)<131072 ORDER BY time_created DESC LIMIT 32";
            if(sqlite3_prepare16_v2(db,sql,-1,out stmt,IntPtr.Zero)!=0) return;
            long start=0,finish=0;string state="";bool assistant=false;
            while(sqlite3_step(stmt)==100) {
                var msg=Parse(Marshal.PtrToStringUni(sqlite3_column_text16(stmt,0))??"");
                var time=Child(msg,"time");
                if(Text(msg,"role")=="user") {
                    if(start==0) start=Millis(time,"created");
                    if(state!="") break;
                    state="思考中";
                } else if(Text(msg,"role")=="assistant" && !assistant) {
                    assistant=true;
                    if(!privacy) {
                        t.Model=Join(Text(msg,"providerID"),Text(msg,"modelID"));
                        t.Info=Numeric(msg,"cost","本次回复 $");
                        string tokens=Numeric(Child(msg,"tokens"),"total");
                        if(tokens!="") t.Info=Join(t.Info,tokens+" tokens");
                    }
                    if(state=="") {
                        finish=Millis(time,"completed");
                        state=finish==0?"执行中":Child(msg,"error")!=null?"出错":"已完成";
                    }
                    if(start!=0) break;

                }
            }

            if(state!="") t.State="空闲";
            if(start==0 || state=="" || (finish!=0 && finish<start)) return;
            long elapsed=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-(finish==0?start:finish);
            if(elapsed<0 || elapsed>=(finish==0?3600000:linger*1000)) return;
            t.Started=DateTimeOffset.FromUnixTimeMilliseconds(start).UtcDateTime;
            t.Updated=t.Started;t.State=state;t.Idle=false;
            if(finish>0) t.Updated=t.Finished=DateTimeOffset.FromUnixTimeMilliseconds(finish).UtcDateTime;
        } finally {
            if(stmt!=IntPtr.Zero) sqlite3_finalize(stmt);
            if(db!=IntPtr.Zero) sqlite3_close(db);
        }
    }
    static long Millis(Map time,string key) {
        long value;
        return long.TryParse(Text(time,key),out value) && value>0 && value<253402300799000?value:0;
    }
}
