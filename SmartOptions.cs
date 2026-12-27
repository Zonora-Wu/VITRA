using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Collections.Generic;

partial class ControlCenter {
    SmartBar barPreview;
    int selectedSlot;
    double nextBarRefresh;
    void InitSmartBar() {
        SmartBar.WidthChanged=()=>BarChanged();
        SmartBar.ToggleOutput=ToggleContent;
        SmartBar.Edit=i=>{
            selectedSlot=i;
            Open();
            Navigate(3);
            OpenSheet("智能栏设置",SmartOptions);
        };
        SmartBar.DropModule=(i,m)=>{
            selectedSlot=i;
            var slot=s.Bar.Slots[i];
            slot.Modules=new[]{m}.Concat(slot.Modules.Skip(1).Where(other=>other!=m)).ToArray();
            SmartBar.Select(i,0);BarChanged();
        };
        SmartBar.SwapSlots=(i,j)=>{
            var slots=s.Bar.Slots;
            var old=slots[i];slots[i]=slots[j];slots[j]=old;
            SmartBar.Select(i,0);SmartBar.Select(j,0);
            BarChanged();
        };
    }
    bool UpdateSmartBar(double now,bool show,bool refresh) {
        bool active=s.Bar.Enabled && (output.Bar!=null || (show && !preview.OnlyKeys));
        if(testing) return false;
        if(!active) {
            SmartBar.Agent.Poll(false,true,0);
            return false;
        }
        if(now<nextBarRefresh && !refresh) return true;
        nextBarRefresh=now+200;
        SmartBar.Agent.Poll(s.Bar.Agent,s.Bar.Privacy,(int)s.Bar.Linger);
        if(refresh) SmartActions.Update(now);
        SmartBar.Tick(now);
        if(show) barPreview.Refresh();
        if(output.Bar!=null) output.Bar.Refresh();
        return true;
    }
    void BarChanged(bool rebuild=true) {
        s.Bar.Normalize();
        if(!testing) SmartBar.Agent.Poll(s.Bar.Enabled && s.Bar.Agent,s.Bar.Privacy,(int)s.Bar.Linger);
        barPreview.CloseDetails();
        if(output.Bar!=null) output.Bar.CloseDetails();
        Fit();output.SyncBar();Changed();
        if(rebuild) RefreshOptions();
        Dispatcher.BeginInvoke(new Action(()=>barPreview.Refresh(true)));
    }
    void SmartLibrary() {
        var row=new DockPanel{Margin=new Thickness(0,2,0,5)};
        row.Children.Add(Label("智能栏",19));
        var hint=Label("拖到上方三区替换模块，滚轮切换，右键设置",14,muted);
        hint.HorizontalAlignment=HorizontalAlignment.Right;
        row.Children.Add(hint);options.Children.Add(row);
        if(!s.Bar.Enabled) {
            row.Children.Add(ActionButton("启用智能栏",()=>{s.Bar.Enabled=true;BarChanged();}));
            return;
        }
        var shelf=new UniformGrid{Rows=1,Columns=7,Margin=new Thickness(0,0,-5,9)};
        for(int i=0;i<SmartBar.Names.Length;i++) {
            int index=i;
            var card=new Border{Background=panel,Cursor=Cursors.Hand,Margin=new Thickness(0,0,5,0),
                CornerRadius=new CornerRadius(10),Padding=new Thickness(0,9,0,9)};
            var content=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            content.Children.Add(MorphIcons.View(SmartBar.Icons[index],ink,15));
            var caption=Label(SmartBar.Names[index],14);
            caption.Margin=new Thickness(7,0,0,0);content.Children.Add(caption);card.Child=content;
            Point start=new Point();
            card.MouseLeftButtonDown+=(o,e)=>start=e.GetPosition(card);
            card.MouseMove+=(o,e)=>{
                if(e.LeftButton==MouseButtonState.Pressed && (e.GetPosition(card)-start).Length>=6)
                    DragDrop.DoDragDrop(card,new DataObject("VitraModule",index),DragDropEffects.Move);
            };
            shelf.Children.Add(card);
        }
        options.Children.Add(shelf);
        Dispatcher.BeginInvoke(new Action(()=>barPreview.Refresh(true)));
    }
    WrapPanel WrappingLine(string title) {
        var row=Line(title);
        row.LastChildFill=true;
        var buttons=new WrapPanel();
        row.Children.Add(buttons);
        return buttons;
    }
    void SmartToggle(string label,bool value,Action<bool> apply) {
        Toggle(label,value,next=>{apply(next);BarChanged(false);});
    }
    void SmartOptions() {
        var bar=s.Bar;
        if(!bar.Enabled) {SmartToggle("智能栏",false,v=>bar.Enabled=v);return;}
        var quick=Line("显示选项");
        Toggle("智能栏",bar.Enabled,v=>{bar.Enabled=v;BarChanged(false);},quick);
        Toggle("玻璃背景",bar.Glass,v=>{bar.Glass=v;BarChanged(false);},quick);
        Toggle("动画",bar.Motion,v=>{bar.Motion=v;BarChanged(false);},quick);
        Range("智能栏高度",3,10,bar.Height*100,v=>{bar.Height=v/100;BarChanged(false);},"%");
        Range("左侧宽度",15,40,bar.Left*100,v=>{bar.Left=v/100;BarChanged(false);},"%");
        Range("右侧宽度",15,40,bar.Right*100,v=>{bar.Right=v/100;BarChanged(false);},"%");
        Choice("编辑区域",new[]{"左侧","中间","右侧"},selectedSlot,i=>selectedSlot=i);
        var slot=bar.Slots[selectedSlot];
        var modules=WrappingLine("已放置模块");
        for(int i=0;i<slot.Modules.Length;i++) {
            int index=i;
            var item=ActionButton(SmartBar.Names[(int)slot.Modules[i]],()=>{
                SmartBar.Select(selectedSlot,index);BarChanged();
            },i==SmartBar.Index(selectedSlot));
            item.ToolTip="点击显示，右键移除";
            item.MouseRightButtonUp+=(o,e)=>{
                slot.Modules=slot.Modules.Where((m,n)=>n!=index).ToArray();
                SmartBar.Select(selectedSlot,0);BarChanged();
            };
            modules.Children.Add(item);
        }
        var add=WrappingLine("叠加模块");
        foreach(BarModule m in Enum.GetValues(typeof(BarModule))) {
            if(slot.Modules.Contains(m) || m==BarModule.Empty) continue;
            add.Children.Add(ActionButton(SmartBar.Names[(int)m],()=>{
                slot.Modules=slot.Modules.Where(old=>old!=BarModule.Empty).Concat(new[]{m}).ToArray();
                SmartBar.Select(selectedSlot,slot.Modules.Length-1);BarChanged();
            }));
        }
        if(slot.Modules.Length>1) {
            SmartToggle("自动轮播",slot.Rotate,v=>slot.Rotate=v);
            if(slot.Rotate) Range("轮播间隔",3,120,slot.Seconds,v=>slot.Seconds=v,"s");
        }
        if(slot.Modules.Contains(BarModule.Launcher)) {
            var apps=Line("拖入应用或文件夹");
            apps.AllowDrop=true;
            apps.Background=Brushes.Transparent;
            apps.Drop+=(o,e)=>{
                var files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(files==null) return;
                bar.Apps=bar.Apps.Concat(files.Where(f=>File.Exists(f)||Directory.Exists(f))).Distinct().Take(32).ToArray();
                BarChanged();
            };
            apps.Children.Add(ActionButton("添加应用",()=>{
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="应用与快捷方式|*.exe;*.lnk",Multiselect=true};
                if(picker.ShowDialog(this)==true) {bar.Apps=bar.Apps.Concat(picker.FileNames).Distinct().Take(32).ToArray();BarChanged();}
            }));
            OrderedItems("启动顺序",bar.Apps,v=>bar.Apps=v);
        }
        if(slot.Modules.Contains(BarModule.System)) {
            SmartToggle("显示时间",bar.ShowSystemTime,v=>bar.ShowSystemTime=v);
            OrderedItems("控制顺序",bar.Controls,v=>bar.Controls=v);
            var controls=WrappingLine("添加控制");
            foreach(string name in new[]{"音量","麦克风","亮度","锁屏","截图","快捷设置","副屏显示"}.Except(bar.Controls))
                controls.Children.Add(ActionButton(name,()=>{bar.Controls=bar.Controls.Concat(new[]{name}).ToArray();BarChanged();}));
        }
        if(slot.Modules.Contains(BarModule.Music) && slot.HasMediaFallback)
            SmartToggle("媒体空闲时切换",bar.HideMedia,v=>bar.HideMedia=v);
        if(slot.Modules.Contains(BarModule.Performance)) {
            Choice("性能摘要",new[]{"数字","折线","进度条"},bar.MetricStyle,i=>{bar.MetricStyle=i;BarChanged(false);});
            var metrics=WrappingLine("监测指标");
            foreach(string key in new[]{"CPU","GPU","RAM","DISK","TX","RX","CPU °C","GPU °C","SSD °C","MB °C"}) {
                metrics.Children.Add(ActionButton(key,()=>{
                    if(bar.Metrics.Contains(key)) {
                        if(bar.Metrics.Length>1) bar.Metrics=bar.Metrics.Where(k=>k!=key).ToArray();
                    } else if(bar.Metrics.Length<4) bar.Metrics=bar.Metrics.Concat(new[]{key}).ToArray();
                    BarChanged();
                },bar.Metrics.Contains(key)));
            }
        }
        if(slot.Modules.Contains(BarModule.Shortcuts)) {
            var addAction=Line("应用快捷键");
            var process=new TextBox{Width=116,Text="code",ToolTip="进程名（不含 .exe）"};
            var title=new TextBox{Width=100,Text="保存",ToolTip="操作名称"};
            var key=new TextBox{Width=134,Text="Ctrl+S",ToolTip="Ctrl、Alt、Shift 与字母或数字组合"};
            addAction.Children.Add(process);addAction.Children.Add(title);addAction.Children.Add(key);
            addAction.Children.Add(ActionButton("添加",()=>{
                string shortcut=key.Text.Trim().ToUpperInvariant();
                if(!System.Text.RegularExpressions.Regex.IsMatch(shortcut,@"^(CTRL\+|ALT\+|SHIFT\+)+[A-Z0-9]$") ||
                    process.Text.Contains("|") || title.Text.Contains("|")) {key.Focus();key.SelectAll();return;}
                string entry=process.Text.Trim().ToLowerInvariant()+"|"+title.Text+"|"+shortcut.Replace("CTRL+","^").Replace("ALT+","%").Replace("SHIFT+","+").ToLowerInvariant();
                bar.CustomActions=bar.CustomActions.Concat(new[]{entry}).Distinct().ToArray();BarChanged();
            }));
            OrderedItems("自定义操作",bar.CustomActions,v=>bar.CustomActions=v);
        }
        Section("Agent 联动");
        SmartToggle("Agent 运行时显示在中间",bar.Agent,v=>bar.Agent=v);
        if(bar.Agent) {
            var other=Line("其他 Agent");
            other.Children.Add(ActionButton("添加应用",()=>{
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="Agent 应用|*.exe",Multiselect=true};
                if(picker.ShowDialog(this)!=true) return;
                bar.OtherAgents=bar.OtherAgents.Concat(picker.FileNames).Distinct(StringComparer.OrdinalIgnoreCase).Take(24).ToArray();
                BarChanged();
            }));
            other.Children.Add(ActionButton("接入说明",()=>SmartActions.Open(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"agents","接入说明.txt"))));
            OrderedItems("通用样式",bar.OtherAgents,v=>bar.OtherAgents=v);
            SmartToggle("隐私模式",bar.Privacy,v=>bar.Privacy=v);
            Range("完成提示停留",1,30,bar.Linger,v=>bar.Linger=v,"s");
        }
    }
    void OrderedItems(string title,string[] items,Action<string[]> save) {
        if(items.Length==0) return;
        var row=Line(title);
        var list=new ComboBox{ItemsSource=items.Select(p=>p.Contains("|")?p:Path.GetFileName(p)).ToArray(),SelectedIndex=0,Width=195};
        var style=new Style(typeof(ComboBoxItem));
        style.Setters.Add(new Setter(AllowDropProperty,true));
        style.Setters.Add(new EventSetter(MouseMoveEvent,new MouseEventHandler((sender,e)=>{
            if(e.LeftButton!=MouseButtonState.Pressed) return;
            var item=(ComboBoxItem)sender;
            int index=list.ItemContainerGenerator.IndexFromContainer(item);
            if(index>=0) DragDrop.DoDragDrop(item,new DataObject("VitraOrder",index),DragDropEffects.Move);
        })));
        style.Setters.Add(new EventSetter(DropEvent,new DragEventHandler((sender,e)=>{
            if(!e.Data.GetDataPresent("VitraOrder")) return;
            int from=(int)e.Data.GetData("VitraOrder");
            int to=list.ItemContainerGenerator.IndexFromContainer((ComboBoxItem)sender);
            if(from==to || from<0 || from>=items.Length || to<0) return;
            var next=items.ToList();
            next.RemoveAt(from);next.Insert(to,items[from]);
            list.IsDropDownOpen=false;
            save(next.ToArray());BarChanged();
            e.Handled=true;
        })));
        list.ItemContainerStyle=style;
        row.Children.Add(list);
        foreach(int offset in new[]{-1,1,0}) {
            row.Children.Add(ActionButton(offset==0?"移除":offset<0?"前移":"后移",()=>{
                int index=list.SelectedIndex;
                if(index<0 || index+offset<0 || index+offset>=items.Length) return;
                var next=items.ToList();next.RemoveAt(index);
                if(offset!=0) next.Insert(index+offset,items[index]);
                save(next.ToArray());BarChanged();
            }));
        }
    }
}
