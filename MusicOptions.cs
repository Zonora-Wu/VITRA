using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

partial class ControlCenter {
    Board musicPreview;
    StackPanel musicControls;
    MusicStyle? activeMusicStyle;
    double nextMusicDraw;
    bool lastAnimated,hadMusicView;
    string lastTitle,lastArtist,lastNotice,lastAudioStatus;
    System.Windows.Media.Imaging.BitmapImage lastArt;
    double[] lastWave;
    double lastDuration,lastProgress,lastVolume;
    bool lastMuted,lastAvailable,lastPlaying,lastMusicNight;
    bool MusicChanged(Player p,AudioAnalyzer audio) {
        double progress=MusicWidget.DragPosition>=0?MusicWidget.DragPosition:p.Progress;
        string notice=p.Notice;
        if(lastTitle==p.Title && lastArtist==p.Artist && lastNotice==notice && lastArt==p.Art &&
           lastWave==p.Waveform && lastDuration==p.Duration && progress==lastProgress &&
           lastVolume==audio.Volume && lastMuted==audio.Muted && lastAvailable==audio.Available &&
           lastPlaying==p.Playing && lastAudioStatus==audio.Status && lastMusicNight==Board.ClockNight) return false;
        lastTitle=p.Title;lastArtist=p.Artist;lastNotice=notice;lastArt=p.Art;lastWave=p.Waveform;
        lastDuration=p.Duration;lastProgress=progress;lastVolume=audio.Volume;lastMuted=audio.Muted;
        lastAvailable=audio.Available;lastPlaying=p.Playing;lastAudioStatus=audio.Status;lastMusicNight=Board.ClockNight;
        return true;
    }
    int UpdateMusic(bool active,bool musicView,bool show,Board live,double now,double dt,bool lightingAudio) {
        var audio=AudioAnalyzer.Shared;
        var options=s.Music;
        var player=Board.Music;
        if(!active) {
            if(activeMusicStyle.HasValue) {
                player.CancelDecode();
                activeMusicStyle=null;
                lastArt=null;lastWave=null;hadMusicView=false;
            }
            if(!testing) audio.Configure(lightingAudio,lightingAudio,now);
            return 1000;
        }
        if(activeMusicStyle!=options.Style) {
            audio.Reset();
            if(options.Style!=MusicStyle.Waveform) player.CancelDecode();
            activeMusicStyle=options.Style;
            nextMusicDraw=0;
            lastAnimated=true;
        }
        // The smart bar needs transport and volume, but never FFT or widget animations.
        if(!testing) audio.Configure(true,lightingAudio || (musicView && options.Analyzed && player.Playing),now);
        bool morph=MorphIcons.Update(player.Playing,now);
        bool spinning=options.Style==MusicStyle.Vinyl || options.Style==MusicStyle.Cassette;
        if(spinning) Board.Spin(dt);
        if(!musicView) {
            if(hadMusicView && options.Analyzed) audio.Reset();
            hadMusicView=false;
            lastAnimated=true;
            return 100;
        }
        hadMusicView=true;
        if(options.Analyzed) audio.Step(dt,options,player.Playing);
        bool animate=(spinning && (player.Playing || player.Speed>.1)) ||
            (options.Analyzed && (player.Playing || audio.Moving)) || MusicWidget.DragPosition>=0;
        bool dirty=animate || morph || lastAnimated;
        lastAnimated=animate || morph;
        if(dirty || now>=nextMusicDraw) {
            nextMusicDraw=now+100;
            if(!MusicChanged(player,audio) && !dirty) return 100;
            if(show) preview.RefreshMusic();
            if(live!=null) live.RefreshMusic();
            if(musicPreview!=null) musicPreview.RefreshMusic();
            if(show && page==3) foreach(var sample in widgetSamples)
                if(sample.Sample==WidgetLayout.Music) sample.RefreshMusic();
        }
        return morph?16:animate?32:100;
    }
    void OpenMusicSettings() {
        var dialog=new Window {
            Owner=this,Title="音乐设置",WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=770,Height=Math.Min(804,SystemParameters.WorkArea.Height-32),
            ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Background=Background,
            FontFamily=FontFamily,FontSize=14
        };
        var body=new DockPanel{Margin=new Thickness(20,12,20,16)};
        dialog.Content=body;
        var heading=new DockPanel{Margin=new Thickness(0,0,0,8)};
        var done=ActionButton("完成",dialog.Close,true);
        DockPanel.SetDock(done,Dock.Right);
        heading.Children.Add(done);
        heading.Children.Add(Label("音乐设置",22));
        DockPanel.SetDock(heading,Dock.Top);
        body.Children.Add(heading);
        musicPreview=new Board{OnlyWidgets=true,Sample=WidgetLayout.Music,Height=210,Width=560,Preview=true};
        var box=new Border{Background=Paint("#24262A"),Child=musicPreview,CornerRadius=new CornerRadius(6),Padding=new Thickness(0,6,0,6)};
        DockPanel.SetDock(box,Dock.Top);
        body.Children.Add(box);
        musicControls=new StackPanel();
        body.Children.Add(new ScrollViewer{Content=musicControls,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.PreviewKeyDown+=(sender,e)=>{
            if(e.Key==Key.Escape && !(e.OriginalSource is TextBox)) dialog.Close();
        };
        try {
            MusicOptions();
            output.KeepMusicInteractive(dialog);
            PrepareDialog(dialog);dialog.ShowDialog();
        } finally {
            musicPreview=null;
            musicControls=null;
            RefreshOptions();
        }
    }
    void ApplyMusicOptions() {
        Changed();
        MusicOptions();
    }
    void MusicChoice(string title,string[] labels,int selected,Action<int> set) {
        var row=Line(title,musicControls);
        for(int i=0;i<labels.Length;i++) {
            int index=i;
            row.Children.Add(ActionButton(labels[i],()=>{
                if(index==selected) return;
                set(index);
                ApplyMusicOptions();
            },index==selected));
        }
    }
    void MusicColor(string title,string color,Action<string> set) {
        var row=Line(title,musicControls);
        row.Children.Add(new Border{Width=20,Height=20,Background=Paint(color),Margin=new Thickness(0,0,10,0)});
        row.Children.Add(ActionButton(color,()=>{
            using(var picker=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(color)}) {
                if(picker.ShowDialog()!=Forms.DialogResult.OK) return;
                set(String.Format("#{0:X2}{1:X2}{2:X2}",picker.Color.R,picker.Color.G,picker.Color.B));
                ApplyMusicOptions();
            }
        }));
    }
    void MusicOptions() {
        var p=s.Music;
        musicControls.Children.Clear();
        var styles=new UniformGrid{Rows=1,Columns=8,Margin=new Thickness(0,8,-5,8)};
        foreach(MusicStyle style in Enum.GetValues(typeof(MusicStyle))) {
            var button=ActionButton(style==MusicStyle.VU?"VU Meter":style.ToString(),()=>{
                p.Style=style;
                ApplyMusicOptions();
            },style==p.Style);
            button.FontSize=13;
            styles.Children.Add(button);
        }
        musicControls.Children.Add(styles);
        var hint=Label("播放控制跟随 Windows 当前媒体会话。音量、静音和频谱使用默认输出设备。",14,muted);
        hint.Margin=new Thickness(4,0,0,12);
        musicControls.Children.Add(hint);
        if(p.Style==MusicStyle.Waveform) {
            var row=Line("完整波形",musicControls);
            row.Children.Add(ActionButton("选择当前歌曲的音频文件",()=>{
                if(Board.Music.Duration<=0) {MessageBox.Show("请先播放有时长信息的歌曲。");return;}
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="音频文件|*.wav;*.mp3;*.wma;*.m4a;*.flac;*.aac"};
                if(picker.ShowDialog()==true) Board.Music.LoadWaveform(picker.FileName);
            }));
            row.Children.Add(Label("无音源时显示进度条",13,muted));
        }
        if(p.Style==MusicStyle.Spectrum) {
            Range("频谱柱数量",12,48,p.Columns,v=>p.Columns=(int)Math.Round(v),"",musicControls);
            Range("频谱柱间距",0,5,p.Spacing,v=>p.Spacing=v,"",musicControls);
        }
        if(p.Style==MusicStyle.Pulse)
            Range("频谱半径",35,65,p.Radius,v=>p.Radius=v,"",musicControls);
        if(p.Style==MusicStyle.Matrix) {
            MusicChoice("点阵形状",new[]{"圆形","方形"},p.Round?0:1,i=>p.Round=i==0);
            MusicChoice("点阵配色",new[]{"单色","分段"},p.Multicolor?1:0,i=>p.Multicolor=i==1);
        }
        if(p.Style==MusicStyle.Matrix || p.Style==MusicStyle.Spectrum) {
            MusicChoice("峰值保持",new[]{"开启","关闭"},p.Peak?0:1,i=>p.Peak=i==0);
            MusicChoice("衰减",new[]{"缓慢","快速"},p.Decay?0:1,i=>p.Decay=i==0);
        }
        if(p.Analyzed && p.Style!=MusicStyle.VU)
            Range("灵敏度",25,200,p.Sensitivity*100,v=>p.Sensitivity=v/100,"%",musicControls);
        if(p.Style==MusicStyle.VU || (p.Style==MusicStyle.Matrix && p.Multicolor))
            MusicColor("警示色",p.Warning,v=>p.Warning=v);
        MusicChoice("配色",new[]{"跟随 VITRA","自定义"},p.FollowTheme?0:1,i=>p.FollowTheme=i==0);
        if(!p.FollowTheme) {
            MusicColor("主题色",p.Color,v=>p.Color=v);
            MusicColor("背景色",p.Background,v=>p.Background=v);
        }
        Range("背景不透明度",0,100,p.Opacity*100,v=>p.Opacity=v/100,"%",musicControls);
    }
}
