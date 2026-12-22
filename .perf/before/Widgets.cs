using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

// The saved layout uses 0 for empty space and 5 for the second half of a wide widget.
static class WidgetLayout {
    public const int Tail=5;
    public const int Music=4;
    public const int Analog=6;
    public const int Pet=7;
    public static int Start(int[] slots,int cell) {
        return slots[cell]==Tail?cell-1:cell;
    }
    public static int Width(int[] slots,int start) {
        return start+1<slots.Length && slots[start+1]==Tail?2:1;
    }
    public static int[] Place(int[] slots,int start,int type,int width) {
        var next=(int[])slots.Clone();
        // Preserve the untouched half when the drop splits a two-cell widget.
        int end=start+width;
        if(end<slots.Length && slots[end]==Tail) next[end]=slots[end-1];
        next[start]=type;
        if(width==2) next[start+1]=type==0?0:Tail;
        return next;
    }
    public static int[] Swap(int[] slots,int source,int target) {
        if(SplitsMusic(slots,source,target))
            return Place(Place(slots,source,0,1),target,slots[source],1);
        if(Width(slots,source)==2 && target<3 && slots[target]==0 && slots[target+1]==0)
            return Place(Place(slots,source,0,2),target,slots[source],2);
        int left=Math.Min(source,target);
        int right=Math.Max(source,target);
        if(left==right) return slots;
        int leftWidth=Width(slots,left);
        int rightWidth=Width(slots,right);
        var next=(int[])slots.Clone();
        Array.Copy(slots,right,next,left,rightWidth);
        Array.Copy(slots,left+leftWidth,next,left+rightWidth,right-left-leftWidth);
        Array.Copy(slots,left,next,right+rightWidth-leftWidth,leftWidth);
        return next;
    }
    public static bool SplitsMusic(int[] slots,int source,int cell) {
        int start=Start(slots,cell);
        return Width(slots,source)==1 && slots[start]==Music && Width(slots,start)==2;
    }
}

partial class ControlCenter {
    const int SlotBarHeight=44;
    static readonly string[] WidgetNames={"留空","时钟","日历","系统性能","音乐","","指针时钟","桌面宠物"};
    static readonly int[] LibraryTypes={1,2,3,WidgetLayout.Music,WidgetLayout.Pet};
    readonly System.Collections.Generic.List<Board> widgetSamples=new System.Collections.Generic.List<Board>();
    Grid slotGrid;
    Canvas dragCanvas;
    Border targetMark;
    WidgetDrag drag;

    class WidgetDrag {
        public int Type,Source,Target=-1;
        public Point Origin;
        public Border Ghost;
    }
    static void AddCell(Grid grid,UIElement element,int start,int width,int row=0) {
        Grid.SetColumn(element,start);
        Grid.SetColumnSpan(element,width);
        Grid.SetRow(element,row);
        grid.Children.Add(element);
    }
    static double SampleHeight(double height) { return Math.Max(58,Math.Min(90,(height-650)*.35+58)); }
    void WidgetLibrary() {
        RefreshSlots();
        var heading=new DockPanel {Margin=new Thickness(0,3,0,9)};
        heading.Children.Add(Label("组件库",19));
        var hint=Label("拖到上方放置，拖动已有组件可换位",14,muted);
        hint.HorizontalAlignment=HorizontalAlignment.Right;
        heading.Children.Add(hint);
        options.Children.Add(heading);
        var shelf=new UniformGrid {Columns=LibraryTypes.Length,Rows=1,Margin=new Thickness(-5,0,-5,10)};
        foreach(int type in LibraryTypes) {
            var card=new Border {Margin=new Thickness(5,0,5,0),Padding=new Thickness(1),ToolTip="拖到上方预览区",
                BorderThickness=new Thickness(2),BorderBrush=Brushes.Transparent,CornerRadius=new CornerRadius(6),
                Background=panel,Cursor=Cursors.Hand};
            var contents=new StackPanel();
            card.Child=contents;
            bool player=type==WidgetLayout.Music;
            var sample=new Board {OnlyWidgets=true,Sample=type,IsHitTestVisible=player,Preview=player,Height=SampleHeight(ActualHeight)};
            widgetSamples.Add(sample);
            contents.Children.Add(new Border{Background=Paint(night?"#191C20":"#30363B"),CornerRadius=new CornerRadius(4),
                Padding=new Thickness(4,7,4,7),Child=sample});
            var caption=new DockPanel {Margin=new Thickness(10,7,10,7)};
            caption.Children.Add(Label(WidgetNames[type],15));
            if(type==1 || type==2 || type==3 || type==WidgetLayout.Music) {
                Action open=OpenMusicSettings;
                if(type==1) open=OpenClockSettings;
                if(type==2) open=OpenCalendarSettings;
                if(type==3) open=OpenPerformanceSettings;
                var settings=ActionButton("设置",open);
                var content=new StackPanel{Orientation=Orientation.Horizontal};
                content.Children.Add(MorphIcons.View("settings",ink,14));
                var title=Label("设置",13);
                title.Margin=new Thickness(5,0,0,0);
                content.Children.Add(title);
                settings.Content=content;
                settings.FontSize=13;
                settings.ToolTip=WidgetNames[type]+"设置";
                settings.Margin=new Thickness(0,-5,0,-5);
                System.Windows.Automation.AutomationProperties.SetName(settings,WidgetNames[type]+"设置");
                settings.HorizontalAlignment=HorizontalAlignment.Right;
                caption.Children.Add(settings);
            }
            contents.Children.Add(caption);
            card.MouseEnter+=(o,e)=>card.BorderBrush=green;
            card.MouseLeave+=(o,e)=>card.BorderBrush=Brushes.Transparent;
            card.MouseLeftButtonDown+=(o,e)=>StartWidgetDrag(e,type,-1);
            if(type==WidgetLayout.Pet) card.ToolTip="拖入槽位启动原版 7paws";
            shelf.Children.Add(card);
        }
        options.Children.Add(shelf);
    }
    Button SlotAction(string text,string hint,Action action) {
        var button=ActionButton(text,action);
        button.ToolTip=hint;
        button.FontSize=13;
        button.Margin=new Thickness(0,0,3,0);
        button.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(button,Dock.Right);
        return button;
    }
    void RefreshSlots() {
        slotGrid.Children.Clear();
        for(int i=0;i<4;i++) {
            int index=i,type=s.Widgets[i];
            if(type==WidgetLayout.Tail) continue;
            int width=WidgetLayout.Width(s.Widgets,index);
            var area=new Border {Background=Brushes.Transparent};
            var bar=new DockPanel {Background=panel};
            if(type==0) {
                var plus=MorphIcons.View("plus",Brushes.White,22);
                plus.HorizontalAlignment=HorizontalAlignment.Center;
                area.Child=plus;
                var empty=Label("拖到这里",14,muted);
                empty.HorizontalAlignment=HorizontalAlignment.Center;
                bar.Children.Add(empty);
            } else {
                area.Cursor=Cursors.Hand;
                if(type==2) {
                    area.ToolTip="滚轮切换月份，点击回到今天";
                    area.MouseWheel+=(o,e)=>{preview.BrowseDate(index,e.Delta);e.Handled=true;};
                }
                if(type==WidgetLayout.Music && width==2) preview.BindMusicInput(area);
                area.MouseLeftButtonDown+=(o,e)=>StartWidgetDrag(e,type,index);
                if(type==WidgetLayout.Pet) {
                    area.ToolTip="右键点击原版猫咪打开设置，拖动下方名称换位";
                }
                var remove=SlotAction("×","移除"+WidgetNames[type],()=>ApplyWidgets(WidgetLayout.Place(s.Widgets,index,0,width)));
                remove.Content=MorphIcons.View("x",ink,12);
                System.Windows.Automation.AutomationProperties.SetName(remove,"移除"+WidgetNames[type]);
                bar.Children.Add(remove);
                bool wide=width==2;
                bool growRight=index<3 && s.Widgets[index+1]==0;
                bool canGrow=growRight || (index>0 && s.Widgets[index-1]==0);
                if(wide || canGrow) {
                    var resize=SlotAction(wide?"缩小":"加宽",wide?"缩为单格":"扩为双格",()=>{
                        if(wide) ApplyWidgets(WidgetLayout.Place(s.Widgets,index+1,0,1));
                        else ApplyWidgets(WidgetLayout.Place(s.Widgets,growRight?index:index-1,type,2));
                    });
                    bar.Children.Add(resize);
                }
                var name=Label("⠿  "+WidgetNames[type],14);
                name.TextTrimming=TextTrimming.CharacterEllipsis;
                name.Margin=new Thickness(10,0,0,0);
                name.Cursor=Cursors.SizeAll;
                name.MouseLeftButtonDown+=(o,e)=>StartWidgetDrag(e,type,index);
                bar.Children.Add(name);
            }
            AddCell(slotGrid,area,index,width);
            AddCell(slotGrid,bar,index,width,1);
        }
        targetMark=new Border {BorderBrush=green,BorderThickness=new Thickness(2),Background=Paint("#3987EB00"),
            IsHitTestVisible=false,Visibility=Visibility.Collapsed};
        slotGrid.Children.Add(targetMark);
    }
    void ApplyWidgets(int[] next) {
        if(s.Widgets.SequenceEqual(next)) return;
        preview.ResetDates();
        if(output.View!=null) output.View.ResetDates();
        s.Widgets=next;
        Changed();
        RefreshOptions();
    }
    void StartWidgetDrag(MouseButtonEventArgs e,int type,int source) {
        if(!CaptureMouse()) return;
        drag=new WidgetDrag {Type=type,Source=source,Origin=e.GetPosition(dragCanvas)};
        e.Handled=true;
    }
    void MoveWidget(object sender,MouseEventArgs e) {
        if(drag==null) return;
        if(e.LeftButton!=MouseButtonState.Pressed) {CancelWidgetDrag();return;}
        UpdateWidgetDrag(e.GetPosition(dragCanvas),e.GetPosition(slotGrid));
    }
    void UpdateWidgetDrag(Point pointer,Point position) {
        if(drag.Ghost==null) {
            var delta=pointer-drag.Origin;
            if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance &&
               Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance) return;
            drag.Ghost=new Border{Child=Label(WidgetNames[drag.Type],15,Brushes.White),
                Background=Paint("#F5202425"),BorderBrush=green,BorderThickness=new Thickness(1),
                Padding=new Thickness(14,7,14,7),CornerRadius=new CornerRadius(4)};
            dragCanvas.Children.Add(drag.Ghost);
        }
        Canvas.SetLeft(drag.Ghost,pointer.X+12);
        Canvas.SetTop(drag.Ghost,pointer.Y+12);
        int target=-1,width=1;
        if(position.X>=0 && position.X<slotGrid.ActualWidth && position.Y>=0 && position.Y<slotGrid.ActualHeight) {
            int cell=(int)(position.X*4/slotGrid.ActualWidth);
            if(drag.Source<0) {
                width=drag.Type==WidgetLayout.Music?2:1;
                target=Math.Min(cell,4-width);
            } else {
                target=WidgetLayout.SplitsMusic(s.Widgets,drag.Source,cell)?cell:WidgetLayout.Start(s.Widgets,cell);
                width=WidgetLayout.Width(s.Widgets,drag.Source);
                if(target==drag.Source) target=-1;
            }
        }
        if(target==drag.Target) return;
        drag.Target=target;
        targetMark.Visibility=target<0?Visibility.Collapsed:Visibility.Visible;
        if(target>=0) {
            int start=target;
            if(drag.Source>=0 && drag.Source<target && !WidgetLayout.SplitsMusic(s.Widgets,drag.Source,target)) {
                bool freePair=width==2 && target<3 && s.Widgets[target]==0 && s.Widgets[target+1]==0;
                if(!freePair) start+=WidgetLayout.Width(s.Widgets,target)-width;
            }
            Grid.SetColumn(targetMark,start);
            Grid.SetColumnSpan(targetMark,width);
        }
    }
    void DropWidget(object sender,MouseButtonEventArgs e) {
        if(drag==null) return;
        UpdateWidgetDrag(e.GetPosition(dragCanvas),e.GetPosition(slotGrid));
        e.Handled=true;
        FinishWidgetDrag(e.GetPosition(preview));
    }
    void FinishWidgetDrag(Point point) {
        var item=drag;
        CancelWidgetDrag();
        if(item.Ghost==null) {
            if(item.Source>=0 && item.Type==2) preview.BrowseDate(item.Source,0);
            // Clicks still operate the player. Dragging over a transport button never plays a track.
            if(item.Source>=0 && item.Type==WidgetLayout.Music) {
                int button=preview.Buttons.FindIndex(rect=>rect.Contains(point));
                if(button>=0) MusicWidget.Click(button%MusicWidget.Controls);
            }
            return;
        }
        if(item.Target<0) return;
        if(item.Source>=0) ApplyWidgets(WidgetLayout.Swap(s.Widgets,item.Source,item.Target));
        else {
            var layout=s.Widgets;
            int existing=Array.IndexOf(layout,WidgetLayout.Pet);
            if(item.Type==WidgetLayout.Pet && existing>=0)
                layout=WidgetLayout.Place(layout,existing,0,WidgetLayout.Width(layout,existing));
            ApplyWidgets(WidgetLayout.Place(layout,item.Target,item.Type,item.Type==WidgetLayout.Music?2:1));
        }
    }
    void CancelWidgetDrag() {
        if(drag==null) return;
        drag=null;
        dragCanvas.Children.Clear();
        targetMark.Visibility=Visibility.Collapsed;
        if(IsMouseCaptured) ReleaseMouseCapture();
    }
}
