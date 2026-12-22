using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;

sealed class AgentHub : IAgentSource {
    readonly CodexLive codex=new CodexLive();
    readonly AgentFeed feed=new AgentFeed();
    readonly object gate=new object();
    AgentTurn[] active=new AgentTurn[0];
    public AgentTurn[] Active {get;private set;}
    bool busy,visible,privateMode;
    int generation;
    DateTime nextScan;
    public AgentHub() {Active=active;}
    void Clear() {codex.Clear();feed.Dispose();activated.Clear();}
    public void Poll(bool enabled,bool privacy,int linger) {
        lock(gate) {
            if(enabled!=visible || privacy!=privateMode) {
                generation++;visible=enabled;privateMode=privacy;
                active=new AgentTurn[0];nextScan=DateTime.MinValue;
                if(!busy) {Clear();}
            }
            Active=active;
            if(!enabled || busy || DateTime.UtcNow<nextScan) return;
            nextScan=DateTime.UtcNow.AddMilliseconds(900);
            string[] custom=Board.Config!=null && Board.Config.Bar!=null?Board.Config.Bar.OtherAgents:null;
            int version=generation;
            busy=true;
            ThreadPool.QueueUserWorkItem(_=>{
                AgentTurn[] result=new AgentTurn[0];
                try { result=Collect(privacy,linger,custom??new string[0]); }
                catch(Exception error) {System.Diagnostics.Debug.WriteLine(error.GetType().Name);}
                finally {
                    lock(gate) {
                        if(version==generation) active=result;
                        else {Clear();}
                        busy=false;
                    }
                }
            });
        }
    }
    public void Dispose() {Poll(false,true,0);}

    static readonly Dictionary<string,string> apps=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
        {"codex","Codex"},{"claude","Claude Code"},{"claude-code","Claude Code"},
        {"copilot","GitHub Copilot"},{"github-copilot","GitHub Copilot"},{"copilot-language-server","GitHub Copilot"},
        {"Cursor","Cursor"},{"cursor-agent","Cursor"},{"Antigravity","Antigravity"},{"agy","Antigravity"},
        {"geminicodeassist","Gemini Code Assist"},{"gemini-code-assist","Gemini Code Assist"},
        {"opencode","OpenCode"},{"opencode-cli","OpenCode"},{"opencode-desktop","OpenCode"},
        {"TRAE","TRAE"},{"TRAE CN","TRAE CN"},{"TRAE SOLO","TRAE SOLO"},{"TRAE SOLO CN","TRAE SOLO CN"},
        {"Kiro","Kiro"},{"kiro-cli","Kiro"},{"Windsurf","Windsurf"},{"Devin","Devin"},{"Cline","Cline"},
        {"Warp","Warp"},{"aider","Aider"},{"Qoder","Qoder"},{"gemini","Gemini CLI"},{"kilo","Kilo Code"}
    };
    static readonly HashSet<string> editors=new HashSet<string>(new[]{"Code","Code - Insiders","devenv","idea64","pycharm64","webstorm64","rider64"},StringComparer.OrdinalIgnoreCase);
    int session=-1;
    static readonly Dictionary<string,string> extensions=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
        {"GitHub.copilot-chat","GitHub Copilot"},{"GitHub.copilot","GitHub Copilot"},
        {"Google.geminicodeassist","Gemini Code Assist"},{"saoudrizwan.claude-dev","Cline"},
        {"RooVeterinaryInc.roo-cline","Roo Code"},{"Continue.continue","Continue"},{"kilocode.kilo-code","Kilo Code"}
    };
    static void Register(Dictionary<string,AgentTurn> seen,string name,Process process,bool extension) {
        AgentTurn old;
        if(seen.TryGetValue(name,out old) && (extension || old.IconPath!="")) return;
        var t=new AgentTurn{Name=name,Id=name,Host=process.ProcessName,ProcessId=process.Id,Idle=true,State="已打开"};
        if(!extension && process.MainWindowHandle!=IntPtr.Zero) {
            try {t.IconPath=process.MainModule.FileName;} catch(System.ComponentModel.Win32Exception) {}
        }
        seen[name]=t;
    }
    // Only count extensions activated in a running editor's current log session.
    readonly Dictionary<string,Tuple<DateTime,string[]>> activated=new Dictionary<string,Tuple<DateTime,string[]>>();
    void DetectExtensions(Dictionary<string,AgentTurn> seen,Process editor) {
        string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),editor.ProcessName,"logs");
        if(!Directory.Exists(root)) return;
        var latest=new DirectoryInfo(root).GetDirectories().OrderByDescending(d=>d.Name).FirstOrDefault();
        if(latest==null || latest.CreationTimeUtc<editor.StartTime.ToUniversalTime().AddSeconds(-30)) return;
        foreach(var window in latest.GetDirectories("window*").Take(12)) {
            string log=Path.Combine(window.FullName,"exthost","exthost.log");
            if(!File.Exists(log)) continue;
            var at=File.GetLastWriteTimeUtc(log);
            Tuple<DateTime,string[]> known;
            if(activated.TryGetValue(log,out known) && known.Item1==at) {
                foreach(string name in known.Item2) Register(seen,name,editor,true);
                continue;
            }
            var names=new HashSet<string>();
            string data=AgentFeed.Tail(log,131072);
            int start=data.LastIndexOf("Extension host with pid ",StringComparison.OrdinalIgnoreCase);
            if(start>=0) data=data.Substring(start);
            if(data.IndexOf("Extension host terminating",StringComparison.OrdinalIgnoreCase)>=0) continue;
            foreach(var line in data.Split('\n')) {
                if(line.IndexOf("_doActivateExtension",StringComparison.OrdinalIgnoreCase)<0) continue;
                foreach(var ext in extensions)
                    if(line.IndexOf(ext.Key,StringComparison.OrdinalIgnoreCase)>=0) names.Add(ext.Value);
            }
            if(activated.Count>=32) activated.Clear();
            activated[log]=Tuple.Create(at,names.ToArray());
            foreach(string name in names) Register(seen,name,editor,true);
        }
    }
    AgentTurn[] Collect(bool privacy,int linger,string[] custom) {
        var seen=new Dictionary<string,AgentTurn>(StringComparer.OrdinalIgnoreCase);
        var hosts=new Dictionary<string,Process>(StringComparer.OrdinalIgnoreCase);
        if(session<0) using(var self=Process.GetCurrentProcess()) session=self.SessionId;
        HashSet<string> customNames=null;
        if(custom.Length!=0)
            customNames=new HashSet<string>(custom.Select(Path.GetFileNameWithoutExtension),StringComparer.OrdinalIgnoreCase);
        var processes=Process.GetProcesses();
        try {
            foreach(var p in processes) {
                try {
                    string name,exe=p.ProcessName;
                    bool app=apps.TryGetValue(exe,out name);
                    if(!app && !editors.Contains(exe)) {
                        if(customNames==null || !customNames.Contains(exe)) continue;
                        if(!custom.Contains(p.MainModule.FileName,StringComparer.OrdinalIgnoreCase)) continue;
                        name=exe;app=true;
                    }
                    if(p.SessionId!=session || p.HasExited) continue;
                    if(app) Register(seen,name,p,false);
                    else if(p.MainWindowHandle!=IntPtr.Zero) hosts[exe]=p;
                } catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
            }
            foreach(var host in hosts.Values) {
                try {DetectExtensions(seen,host);} catch(Exception e) {Debug.WriteLine(e.GetType().Name);}
            }
            feed.Read(seen,hosts,privacy,linger);
        } finally {foreach(var p in processes) p.Dispose();}
        var list=seen.Values.Where(t=>t.Name!="Codex").ToList();
        AgentTurn codexApp;
        if(seen.TryGetValue("Codex",out codexApp)) {
            try {
                var turns=codex.Scan(privacy,linger);
                foreach(var turn in turns) {turn.IconPath=codexApp.IconPath;turn.ProcessId=codexApp.ProcessId;}
                list.AddRange(turns);
            } catch(Exception e) {Debug.WriteLine(e.GetType().Name);list.Add(codexApp);}
        } else codex.Clear();
        return list.OrderByDescending(t=>t.Priority).ThenByDescending(t=>t.Updated)
            .ThenBy(t=>t.Name=="Codex"?0:1).ThenBy(t=>Array.FindIndex(custom,f=>String.Equals(Path.GetFileNameWithoutExtension(f),t.Host,StringComparison.OrdinalIgnoreCase))).ThenBy(t=>t.Name).ToArray();
    }
}
