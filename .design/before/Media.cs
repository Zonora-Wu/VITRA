using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

class Player {
    GlobalSystemMediaTransportControlsSessionManager manager;
    GlobalSystemMediaTransportControlsSession session;
    public bool HasSession {get {return session!=null;}}
    public string Source {get {return session==null?"":session.SourceAppUserModelId;}}
    public string Title="暂无播放",Artist="";
    public BitmapImage Art;
    public double Angle,Speed,Duration;
    public double[] Waveform;
    public bool CanSeek;
    double start,position,stamp,rate=1;
    string identity="";
    public string Message="";
    double messageUntil;
    public double Position {get {return Math.Min(Duration,Math.Max(0,position+(Playing?(Board.Now-stamp)*rate/1000:0)));}}
    public double Progress {get {return Duration>0?Position/Duration:0;}}
    public string Notice {get {return Board.Now<messageUntil?Message:"";}}
    System.Threading.CancellationTokenSource decoding;
    public void Notify(string text) {Message=text;messageUntil=Board.Now+3000;}
    public void CancelDecode() {
        if(decoding!=null) decoding.Cancel();
        decoding=null;
    }
    public async void LoadWaveform(string path) {
        CancelDecode();
        var task=new System.Threading.CancellationTokenSource();
        decoding=task;
        double duration=Duration;
        try {
            var peaks=await System.Threading.Tasks.Task.Run(()=>TrackWaveform.Decode(path,duration,task.Token));
            if(!task.IsCancellationRequested) Waveform=peaks;
        } catch(OperationCanceledException) {}
        catch(Exception ex) {Notify(ex is InvalidOperationException?ex.Message:"无法解码音频");}
        finally {if(decoding==task) decoding=null;task.Dispose();}
    }
    public bool Playing;
    bool busy;
    double retryAt;
    internal static async System.Threading.Tasks.Task<T> Resolve<T>(Windows.Foundation.IAsyncOperation<T> request) {
        while(request.Status==Windows.Foundation.AsyncStatus.Started) await System.Threading.Tasks.Task.Delay(40);
        return request.GetResults();
    }
    public async void Update() {
        if(busy || Board.Now<retryAt) return;
        busy=true;
        try {
            if(manager==null) manager=await Resolve(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            session=manager.GetCurrentSession();
            if(session==null) { Clear(); return; }
            var info=session.GetPlaybackInfo();
            Playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            rate=info.PlaybackRate??1;
            var timeline=session.GetTimelineProperties();
            start=timeline.StartTime.TotalSeconds;
            Duration=Math.Max(0,(timeline.EndTime-timeline.StartTime).TotalSeconds);
            CanSeek=Duration>0 && info.Controls.IsPlaybackPositionEnabled;
            position=(timeline.Position-timeline.StartTime).TotalSeconds;
            double elapsed=(DateTimeOffset.Now-timeline.LastUpdatedTime).TotalSeconds;
            if(Playing && elapsed>0 && elapsed<Duration) position+=elapsed*rate;
            stamp=Board.Now;
            var track=await Resolve(session.TryGetMediaPropertiesAsync());
            string key=String.Join("|",session.SourceAppUserModelId,track.Title,track.Artist,track.AlbumTitle,track.TrackNumber);
            if(identity==key && Art!=null) return;
            if(identity!=key) {CancelDecode();Waveform=null;identity=key;}
            Art=null;
            Title=String.IsNullOrWhiteSpace(track.Title)?"未知曲目":track.Title;
            Artist=track.Artist;
            if(track.Thumbnail==null) return;
            try {await ReadCover(track);}
            catch(Exception) {Art=null;}
        } catch(Exception) {
            manager=null;
            Clear();
            retryAt=Board.Now+5000;
            Notify("系统媒体会话不可用");
            messageUntil=retryAt;
        } finally { busy=false; }
    }
    async System.Threading.Tasks.Task ReadCover(GlobalSystemMediaTransportControlsSessionMediaProperties track) {
            using(var stream=await Resolve(track.Thumbnail.OpenReadAsync()))
            using(var reader=new Windows.Storage.Streams.DataReader(stream)) {
                if(stream.Size>16000000) return;
                var bytes=new byte[await Resolve(reader.LoadAsync((uint)stream.Size))];
                reader.ReadBytes(bytes);
                using(var source=new MemoryStream(bytes)) {
                    var bitmap=new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption=BitmapCacheOption.OnLoad;
                    bitmap.DecodePixelWidth=180;
                    bitmap.StreamSource=source;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    Art=bitmap;
                }
            }
    }
    void Clear() {
        CancelDecode();Waveform=null;session=null;identity="";
        Playing=CanSeek=false;Duration=position=0;Title="暂无播放";Artist="";Art=null;
    }
    public async void Seek(double fraction) {
        if(session==null || !CanSeek) {Notify("当前播放器不支持跳转");return;}
        var active=session;
        double target=Duration*Math.Max(0,Math.Min(1,fraction));
        try {
            if(await Resolve(active.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(start+target).Ticks))) {
                if(active==session) {position=target;stamp=Board.Now;}
            } else Notify("播放器拒绝跳转");
        } catch(Exception) {Notify("跳转失败");}
    }
    public async void Control(int command) {
        bool delivered=false;
        var active=session;
        if(active!=null) {
            try {
                var request=command<0?active.TrySkipPreviousAsync():
                    command>0?active.TrySkipNextAsync():active.TryTogglePlayPauseAsync();
                delivered=await Resolve(request);
            } catch(Exception) {manager=null;session=null;}
        }
        if(!delivered && !MediaKeys.Send(command)) {
            Notify("Windows 未接收媒体控制指令");
            return;
        }
        await System.Threading.Tasks.Task.Delay(150);
        Update();
    }
}

static class MediaKeys {
    // Win64 INPUT includes a 32-byte union after the aligned type field.
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
    }
    [DllImport("user32")] static extern uint SendInput(uint count,Input[] inputs,int size);
    public static bool WinShortcut(ushort key) {
        var events=new[]{new Input{Type=1,Key=91,Flags=1},new Input{Type=1,Key=key},
            new Input{Type=1,Key=key,Flags=2},new Input{Type=1,Key=91,Flags=3}};
        return SendInput(4,events,Marshal.SizeOf(typeof(Input)))==4;
    }
    public static bool Send(int command) {
        ushort key=(ushort)(command<0?0xB1:command>0?0xB0:0xB3);
        var events=new[]{new Input{Type=1,Key=key,Flags=1},new Input{Type=1,Key=key,Flags=3}};
        return SendInput(2,events,Marshal.SizeOf(typeof(Input)))==2;
    }
}
