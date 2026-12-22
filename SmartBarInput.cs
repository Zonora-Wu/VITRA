using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

sealed partial class SmartBar {
    // Only these rectangles have nonzero alpha in the input window. The separate
    // display window passes through even over text, animation and frosted glass.
    public Canvas InputSurface {get;private set;}
    bool inputQueued;
    void InitializeInput() {
        InputSurface=new Canvas();
        SizeChanged+=(o,e)=>QueueInput();
        Loaded+=(o,e)=>QueueInput();
        InputSurface.LostMouseCapture+=(o,e)=>QueueInput();
    }
    void QueueInput() {
        if(inputQueued) return;
        inputQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            inputQueued=false;
            if(!IsLoaded || InputSurface.IsMouseCaptureWithin) return;
            InputSurface.Children.Clear();
            for(int index=0;index<rows.Length;index++) {
                var row=rows[index];
                var cell=cells[index];
                var clip=new Rect(cell.TranslatePoint(new Point(),this),cell.RenderSize);
                foreach(FrameworkElement item in row.Children) {
                    var click=item.Tag as Action;
                    bool sliderControl=item is Slider;
                    if(click==null && !sliderControl) continue;
                    var button=item as Border;
                    var icon=button==null?item:(FrameworkElement)button.Child;
                    // Use the unanimated layout box, so entry and hover never move a target.
                    Vector offset=VisualTreeHelper.GetOffset(row)+VisualTreeHelper.GetOffset(item);
                    if(button!=null) offset+=VisualTreeHelper.GetOffset(icon);
                    Point origin=clip.TopLeft+offset;
                    var area=new Rect(origin,icon.RenderSize);
                    if(!sliderControl) area.Inflate(1,1);
                    area.Intersect(clip);
                    if(!area.IsEmpty && area.Width>0 && area.Height>0)
                        AddInput(index,area,icon,click,item.ToolTip);
                }
            }
        }));
    }
    void AddInput(int index,Rect area,FrameworkElement icon,Action click,object hint) {
        var hit=new Border {
            Width=area.Width,Height=area.Height,ToolTip=hint,Cursor=Cursors.Hand,
            Background=new SolidColorBrush(Color.FromArgb(1,0,0,0))
        };
        Canvas.SetLeft(hit,area.Left);Canvas.SetTop(hit,area.Top);
        InputSurface.Children.Add(hit);
        var wheel=icon.Tag as Action<MouseWheelEventArgs>;
        hit.MouseWheel+=(o,e)=>{if(wheel!=null) wheel(e);else Wheel(index,e);};
        hit.MouseRightButtonUp+=(o,e)=>RequestEdit(index);
        var scale=icon as Slider;
        if(scale!=null) {
            Action<MouseEventArgs> adjust=e=>{
                double fraction=Math.Min(1,Math.Max(0,e.GetPosition(hit).X/hit.ActualWidth));
                scale.Value=Math.Round(scale.Minimum+fraction*(scale.Maximum-scale.Minimum));
            };
            hit.MouseLeftButtonDown+=(o,e)=>{hit.CaptureMouse();adjust(e);};
            hit.MouseMove+=(o,e)=>{if(hit.IsMouseCaptured) adjust(e);};
            hit.MouseLeftButtonUp+=(o,e)=>{
                if(hit.IsMouseCaptured) {adjust(e);hit.ReleaseMouseCapture();}
            };
            return;
        }
        hit.MouseEnter+=(o,e)=>Hover(icon,true);
        hit.MouseLeave+=(o,e)=>Hover(icon,false);
        hit.MouseLeftButtonDown+=(o,e)=>{
            if(index==1 && Takeover && e.ClickCount>=2) {
                detail.IsOpen=false;FocusAgent(icon.Uid);
            } else click();
            e.Handled=true;
        };
        hit.TouchDown+=(o,e)=>{
            touch=e.GetTouchPoint(InputSurface).Position;
            touchTime=Board.Now;
            hit.CaptureTouch(e.TouchDevice);
            e.Handled=true;
        };
        hit.TouchUp+=(o,e)=>{
            double dx=e.GetTouchPoint(InputSurface).Position.X-touch.X;
            hit.ReleaseTouchCapture(e.TouchDevice);
            if(Math.Abs(dx)>30) Cycle(index,dx<0?1:-1);
            else if(Board.Now-touchTime>550) RequestEdit(index);
            else click();
            e.Handled=true;
        };
    }
}

