using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

sealed class BarClock : FrameworkElement {
    readonly string value;
    public BarClock(DateTime time) {
        value=time.ToString("HH:mm",CultureInfo.InvariantCulture);
        System.Windows.Automation.AutomationProperties.SetName(this,value);
    }
    protected override void OnRender(DrawingContext dc) {
        if(ActualWidth<=0 || ActualHeight<=0) return;
        var text=new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
            new Typeface(Board.DefaultFont,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),
            ActualHeight,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double width=text.Width+text.OverhangLeading+text.OverhangTrailing;
        double scale=Math.Min(1,ActualWidth/width);
        dc.PushTransform(new ScaleTransform(scale,scale,ActualWidth/2,ActualHeight/2));
        dc.DrawText(text,new Point((ActualWidth-width)/2+text.OverhangLeading,
            (ActualHeight+text.Extent)/2-text.Height-text.OverhangAfter));
        dc.Pop();
    }
}
