using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Globalization;
using Forms=System.Windows.Forms;

sealed class LightingPreview : FrameworkElement {
    readonly WaterField water=new WaterField();
    readonly PressTransforms motion=new PressTransforms();
    public void UpdatePress(double now) {motion.Update(now);}
    public LightingProfile Profile;
    public double DisplayRatio=1.6;
    public readonly HashSet<int> Selected=new HashSet<int>();
    public double Zoom=1;
    Point start,end;
    bool dragging;
    static readonly Dictionary<string,FormattedText> labels=new Dictionary<string,FormattedText>();
    static readonly Typeface Font=new Typeface("Segoe UI");
    static FormattedText KeyLabel(string label,bool dark) {
        string id=(dark?"D":"L")+label;
        FormattedText text;
        if(!labels.TryGetValue(id,out text)) {
            text=new FormattedText(label,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,Font,.23,dark?Brushes.Black:Brushes.White,1);
            labels.Add(id,text);
        }
        return text;
    }
    Rect Viewport {
        get {
            var layout=KeyboardLayout.All[Profile.Layout];
            if(!Profile.WaterFullScreen || !WaterHistory.Enabled(Profile))
                return new Rect(0,0,layout.Width,layout.Height);
            double width=layout.Width/Board.Config.Scale;
            double height=width/DisplayRatio;
            return new Rect((layout.Width-width)/2,layout.Height-height,width,height);
        }
    }
    Matrix Transform {
        get {
            var area=Viewport;
            double scale=Math.Min(ActualWidth/(area.Width+.5),ActualHeight/(area.Height+.5))*Zoom;
            return new Matrix(scale,0,0,scale,(ActualWidth-scale*area.Width)/2-area.X*scale,
                (ActualHeight-scale*area.Height)/2-area.Y*scale);
        }
    }
    public LightingPreview() {ClipToBounds=true;Focusable=true;}
    protected override void OnRender(DrawingContext dc) {
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        VitraBench.Record();if(Profile==null || ActualWidth<=0 || ActualHeight<=0) return;
        var matrix=Transform;

        var selected=new Pen(Brushes.White,.055);
        motion.Clear();
        dc.PushTransform(new MatrixTransform(matrix));
        var layout=KeyboardLayout.All[Profile.Layout];
        water.Draw(dc,Profile,Viewport,1,null,LightingEngine.Shared);
        foreach(var key in layout.Keys) {
            var rect=key.Bounds;
            rect.Inflate(-.045,-.045);
            if(Board.Config.PressAnimation)
                dc.PushTransform(motion.Bind(key.Virtual,key.Center,1,.055));
            if(Selected.Contains(key.Physical)) dc.DrawLine(selected,new Point(rect.Left+.12,rect.Bottom-.08),new Point(rect.Right-.12,rect.Bottom-.08));
            SwitchLight.For(key.Physical).Draw(dc,rect,1);
            var text=KeyLabel(key.Label,false);
            var label=water.Label(key.Physical,Brushes.White);
            if(label!=Brushes.White) text=new FormattedText(key.Label,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,Font,.23,label,1);
            dc.DrawText(text,new Point(rect.X+(rect.Width-text.Width)/2,rect.Y+(rect.Height-text.Height)/2));
            if(Board.Config.PressAnimation) dc.Pop();
        }
        dc.Pop();
        if(dragging) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(50,135,235,0)),new Pen(Brushes.White,1),new Rect(start,end));
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
        if(Profile==null) return;
        start=end=e.GetPosition(this);dragging=CaptureMouse();Focus();
        e.Handled=true;InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        if(dragging) {end=e.GetPosition(this);InvalidateVisual();}
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) {
        if(!dragging) return;
        end=e.GetPosition(this);
        var area=new Rect(start,end);
        bool box=(end-start).Length>=4;
        bool multi=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
        if(!multi) Selected.Clear();
        var transform=Transform;
        var layout=KeyboardLayout.All[Profile.Layout];
        foreach(var key in layout.Keys) {
            Rect rect=Rect.Transform(key.Bounds,transform);
            if(box?rect.IntersectsWith(area):rect.Contains(end)) {
                if(multi && !box && Selected.Contains(key.Physical)) Selected.Remove(key.Physical);
                else Selected.Add(key.Physical);
            }
        }
        ReleaseMouseCapture();e.Handled=true;
    }
    protected override void OnLostMouseCapture(MouseEventArgs e) {dragging=false;InvalidateVisual();}
}

partial class ControlCenter {
    readonly LightingPreview lightingPreview=new LightingPreview();
    readonly Stack<LightingProfile> lightingUndo=new Stack<LightingProfile>(),lightingRedo=new Stack<LightingProfile>();
    int lightingLayer;
    LightingProfile Lighting {
        get {return s.LightingProfiles[Math.Max(0,Math.Min(s.LightingProfiles.Length-1,s.LightingIndex))];}
    }
    void LightingEdited(bool refresh=true) {
        Lighting.Normalize();
        lightingPreview.Profile=Lighting;
        Changed();
        if(refresh) RefreshOptions();
    }
    void RememberLighting() {
        if(lightingUndo.Count>=32) lightingUndo.Clear();
        lightingUndo.Push(Lighting.Copy());lightingRedo.Clear();
    }
    void RestoreEdit(bool redo) {
        var source=redo?lightingRedo:lightingUndo;
        var target=redo?lightingUndo:lightingRedo;
        if(source.Count==0) return;
        target.Push(Lighting.Copy());
        s.LightingProfiles[s.LightingIndex]=source.Pop();lightingLayer=0;
        LightingEdited();
    }
    void LightingButtons(string title,string[] labels,Action<int> apply) {
        var row=WrappingLine(title);
        for(int i=0;i<labels.Length;i++) {
            int index=i;row.Children.Add(ActionButton(labels[i],()=>apply(index)));
        }
    }
    void LightingList(string title,string[] labels,int value,Action<int> apply) {
        var picker=new ComboBox{ItemsSource=labels,SelectedIndex=value,Width=213,MinHeight=32};
        picker.SelectionChanged+=(sender,e)=>{if(picker.SelectedIndex>=0) apply(picker.SelectedIndex);};
        Line(title).Children.Add(picker);
    }
    string PickLightingColor(string value) {
        var color=LightingEngine.Parse(value);
        using(var picker=new Forms.ColorDialog{FullOpen=true,Color=System.Drawing.Color.FromArgb(color.R,color.G,color.B)}) {
            return picker.ShowDialog()==Forms.DialogResult.OK?
                String.Format("#{0:X2}{1:X2}{2:X2}",picker.Color.R,picker.Color.G,picker.Color.B):null;
        }
    }
    void LightingFile(bool import) {
        try {
            if(import) {
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="VITRA 灯效配置|*.json"};
                if(picker.ShowDialog(sheet??this)==true) AddLighting(LightingProfile.Read(picker.FileName));
            } else {
                var picker=new Microsoft.Win32.SaveFileDialog{Filter="VITRA 灯效配置|*.json",FileName="VITRA-灯效.json"};
                if(picker.ShowDialog(sheet??this)==true) Lighting.Write(picker.FileName);
            }
        } catch(Exception error) {MessageBox.Show(this,error.Message,"灯效配置");}
    }
    void SelectLighting(int index) {
        s.LightingIndex=index;lightingLayer=0;lightingPreview.Selected.Clear();
        lightingUndo.Clear();lightingRedo.Clear();LightingEdited();
    }
    void AddLighting(LightingProfile profile) {
        s.LightingProfiles=s.LightingProfiles.Concat(new[]{profile}).ToArray();
        SelectLighting(s.LightingProfiles.Length-1);
    }
    void EditKeys(LightingLayer layer,bool gradient,double brightness) {
        if(lightingPreview.Selected.Count==0) return;
        string first=PickLightingColor(layer.Colors.Split(',')[0]);
        if(first==null) return;
        string last=gradient?PickLightingColor(first):first;
        if(last==null) return;
        RememberLighting();
        var keys=KeyboardLayout.All[Lighting.Layout].Keys.Where(k=>lightingPreview.Selected.Contains(k.Physical)).ToArray();
        double left=keys.Min(k=>k.Center.X),right=keys.Max(k=>k.Center.X);
        var a=LightingEngine.Parse(first);var b=LightingEngine.Parse(last);
        var edits=keys.Select(k=>{
            double t=right==left?0:(k.Center.X-left)/(right-left);
            return new KeyPaint{Key=k.Physical,Brightness=brightness,Color=String.Format("#{0:X2}{1:X2}{2:X2}",
                (int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t))};
        });
        layer.Keys=layer.Keys.Where(k=>!lightingPreview.Selected.Contains(k.Key)).Concat(edits).ToArray();
        LightingEdited();
    }
    void ChangeLayer(int action) {
        var layers=Lighting.Layers.ToList();
        if(action==0 && layers.Count>=16 || action==1 && layers.Count==1 ||
            action==2 && lightingLayer==0 || action==3 && lightingLayer==layers.Count-1) return;
        RememberLighting();
        if(action==0) {layers.Add(new LightingLayer{Effect=LightingEffect.Reactive,Blend=LightingBlend.Add});lightingLayer=layers.Count-1;}
        if(action==1) {layers.RemoveAt(lightingLayer);lightingLayer=Math.Min(lightingLayer,layers.Count-1);}
        if(action==2 || action==3) {
            var layer=layers[lightingLayer];layers.RemoveAt(lightingLayer);
            lightingLayer+=action==2?-1:1;layers.Insert(lightingLayer,layer);
        }
        Lighting.Layers=layers.ToArray();LightingEdited();
    }
    void LightingOptions() {
        var profile=Lighting;
        var layer=profile.Layers[lightingLayer];
        var effect=layer.Effect;
        Toggle("屏幕灯效",s.LightingEnabled,v=>s.LightingEnabled=v);
        LightingList("当前配置",s.LightingProfiles.Select(p=>p.Name).ToArray(),s.LightingIndex,SelectLighting);
        LightingList("灯效",Enum.GetNames(typeof(LightingEffect)).Select((n,i)=>n+" · "+LightingEngine.Titles[i]).ToArray(),(int)effect,i=>{
            RememberLighting();layer.Effect=(LightingEffect)i;layer.Mode=0;
            if(layer.Effect==LightingEffect.Water) layer.WaterDefaults();
            LightingEngine.Shared.ResetWater();LightingEdited();
        });
        Range("亮度",0,100,layer.Brightness*100,v=>layer.Brightness=v/100,"%");
        var feedback=Line("按键反馈");
        Toggle("按压动画",s.PressAnimation,v=>{
            s.PressAnimation=v;
            if(v) PressMotion.Capture(Board.Now);
        },feedback);
        Toggle("按键高亮",s.KeyHighlight,v=>s.KeyHighlight=v,feedback);
        DetailLinks(Detail("sliders-horizontal","灯效参数",EffectOptions),Detail("layers","图层与选区",LayerOptions),Detail("folder-open","配置管理",ProfileOptions));
    }
    void ProfileOptions() {
        var profile=Lighting;
        var name=new TextBox{Text=profile.Name,Width=173,Height=30};
        var nameRow=Line("配置名称");
        nameRow.Children.Add(name);
        nameRow.Children.Add(ActionButton("重命名",()=>{if(!String.IsNullOrWhiteSpace(name.Text)) {profile.Name=name.Text.Trim();LightingEdited();}}));
        LightingList("灯效配置",s.LightingProfiles.Select(p=>p.Name).ToArray(),s.LightingIndex,SelectLighting);
        LightingButtons("管理配置",new[]{"新建","复制","删除","导入 JSON","导出 JSON"},i=>{
            if(i==0) AddLighting(new LightingProfile{Name="新配置"});
            if(i==1) {var copy=profile.Copy();copy.Name+=" 副本";AddLighting(copy);}
            if(i==2 && s.LightingProfiles.Length>1 && MessageBox.Show(sheet??this,"删除当前灯效配置？","灯效",MessageBoxButton.YesNo)==MessageBoxResult.Yes) {
                s.LightingProfiles=s.LightingProfiles.Where(p=>p!=profile).ToArray();SelectLighting(0);
            }
            if(i>=3) LightingFile(i==3);
        });
        LightingList("键盘配列",KeyboardLayout.Names,profile.Layout,i=>{
            RememberLighting();profile.Layout=i;lightingPreview.Selected.Clear();
            foreach(var item in profile.Layers) {item.Mask=new int[0];item.Keys=new KeyPaint[0];}
            LightingEdited();
        });
        Range("预览缩放",50,150,lightingPreview.Zoom*100,v=>{lightingPreview.Zoom=v/100;lightingPreview.InvalidateVisual();},"%");
        Toggle("后台运行",profile.Background,v=>profile.Background=v);
        Line("实体键盘").Children.Add(Label("当前无可用的已验证 RGB 输出协议",14,muted));
    }
    void LayerOptions() {
        var profile=Lighting;
        var layer=profile.Layers[lightingLayer];
        var effect=layer.Effect;
        LightingList("当前图层",profile.Layers.Select((l,i)=>(i+1)+" · "+LightingEngine.Titles[(int)l.Effect]).ToArray(),lightingLayer,i=>{lightingLayer=i;RefreshOptions();});
        LightingButtons("图层",new[]{"新增","删除","上移","下移"},ChangeLayer);
        LightingButtons("编辑",new[]{"撤销","重做","恢复图层默认"},i=>{
            if(i<2) RestoreEdit(i==1);
            else {RememberLighting();profile.Layers[lightingLayer]=new LightingLayer{Effect=effect};
                if(effect==LightingEffect.Water) profile.Layers[lightingLayer].WaterDefaults();
                LightingEdited();}
        });
        LightingList("混合模式",Enum.GetNames(typeof(LightingBlend)),(int)layer.Blend,i=>{RememberLighting();layer.Blend=(LightingBlend)i;LightingEdited();});
        LightingButtons("图层状态",new[]{layer.Enabled?"可见":"隐藏","使用选区作遮罩","清除遮罩"},i=>{
            if(i==1 && lightingPreview.Selected.Count==0) return;
            RememberLighting();
            if(i==0) layer.Enabled=!layer.Enabled;
            else layer.Mask=i==1?lightingPreview.Selected.ToArray():new int[0];
            LightingEdited();
        });
        var regions=new[]{"","主键区","功能区","导航区","数字区"};
        LightingList("生效区域",new[]{"全键盘","主键区","功能区","导航区","数字区"},Math.Max(0,Array.IndexOf(regions,layer.Region)),i=>{RememberLighting();layer.Region=regions[i];LightingEdited();});
        Range("图层不透明度",0,100,layer.Opacity*100,v=>layer.Opacity=v/100,"%");
        if(effect==LightingEffect.Custom || effect==LightingEffect.Static) LightingPaintOptions(layer);
    }
    void EffectOptions() {
        var profile=Lighting;
        var layer=profile.Layers[lightingLayer];
        if(layer.Effect==LightingEffect.Water) {
            Toggle("覆盖整个副屏",profile.WaterFullScreen,v=>{
                RememberLighting();
                profile.WaterFullScreen=v;
            });
            Range("扩散速度",WaterHistory.MinSpeedPercent,WaterHistory.MaxSpeedPercent,layer.Speed*100,v=>layer.Speed=v/100,"%");
            Range("淡出强度",0,100,layer.WaterFade,v=>layer.WaterFade=(int)v,"%").ToolTip=
                "0% 保持亮度，50% 为默认值，数值越大越早变淡。扩散速度不变。";
            LightingList("波纹颜色",new[]{"单色","依次循环","随机色板","扩散渐变","按键位置","彩虹"},layer.WaterColor,i=>{RememberLighting();layer.WaterColor=i;LightingEdited();});
            if(layer.WaterColor!=5) {
                var palette=layer.Colors.Split(',');
                var row=WrappingLine("颜色");
                for(int j=0;j<Math.Min(layer.WaterColor==0?1:4,palette.Length);j++) {
                    int n=j;
                    var button=ActionButton("",()=>{
                        var next=PickLightingColor(palette[n]);
                        if(next==null)return;
                        RememberLighting();palette[n]=next;layer.Colors=String.Join(",",palette);LightingEdited();
                    });
                    button.Content=new Border{Width=32,Height=17,CornerRadius=new CornerRadius(4),Background=new SolidColorBrush(LightingEngine.Parse(palette[n]))};
                    button.ToolTip=palette[n];row.Children.Add(button);
                }
            }
            Choice("标识联动",new[]{"关闭","提亮","跟随波色"},layer.Mode,i=>layer.Mode=i);
            return;
        }
        Choice("按键联动",new[]{"关闭","余辉","扩散","横向光轨"},profile.Interaction,i=>{
            RememberLighting();profile.Interaction=i;
        });
        if(profile.Interaction>0)
            Range("余辉时长",150,2000,profile.Persistence*1000,v=>profile.Persistence=v/1000," ms");
        LightingParameters(layer);
    }
    void LightingPaintOptions(LightingLayer layer) {
        var layout=KeyboardLayout.All[Lighting.Layout];
        LightingButtons("选择按键",new[]{"全选","清除选区","反选","同行","同列","同区域"},i=>{
            var set=lightingPreview.Selected;
            var selected=layout.Keys.FirstOrDefault(k=>set.Contains(k.Physical));
            if(i==0) set.UnionWith(layout.Keys.Select(k=>k.Physical));
            if(i==1) set.Clear();
            if(i==2) set.SymmetricExceptWith(layout.Keys.Select(k=>k.Physical));
            if(i>=3 && selected!=null)
                set.UnionWith(layout.Keys.Where(k=>i==3?Math.Abs(k.Bounds.Y-selected.Bounds.Y)<.15:
                    i==4?selected.Center.X>=k.Bounds.Left && selected.Center.X<k.Bounds.Right:k.Zone==selected.Zone).Select(k=>k.Physical));
            lightingPreview.InvalidateVisual();
        });
        double brightness=1;
        Range("单键亮度",0,100,100,v=>brightness=v/100,"%");
        LightingButtons("单键颜色",new[]{"颜色","渐变填充","清除颜色","吸取颜色","仅设置亮度"},i=>{
            if(i<2) {EditKeys(layer,i==1,brightness);return;}
            if(lightingPreview.Selected.Count==0) return;
            RememberLighting();
            if(i==2) layer.Keys=layer.Keys.Where(k=>!lightingPreview.Selected.Contains(k.Key)).ToArray();
            if(i==3) {
                var c=LightingEngine.Shared.Colors[lightingPreview.Selected.Min()];
                layer.Colors=String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);
            }
            if(i==4) foreach(var key in layout.Keys.Where(k=>lightingPreview.Selected.Contains(k.Physical))) {
                var paint=layer.Keys.FirstOrDefault(k=>k.Key==key.Physical);
                if(paint==null) {
                    paint=new KeyPaint{Key=key.Physical,Color=layer.Colors.Split(',')[0]};
                    layer.Keys=layer.Keys.Concat(new[]{paint}).ToArray();
                }
                paint.Brightness=brightness;
            }
            LightingEdited();
        });
    }
}



