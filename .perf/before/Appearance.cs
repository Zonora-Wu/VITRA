using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

partial class ControlCenter {
    static readonly ImageSource AppLogo=LoadLogo();
    static ImageSource LoadLogo() {
        using(var stream=typeof(ControlCenter).Assembly.GetManifestResourceStream("VITRA.Logo.png")) {
            var bitmap=new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth=144;
            bitmap.StreamSource=stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
    }
    static readonly DrawingBrush[,] surfaces=new DrawingBrush[3,2];
    static Color Tint(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }

    // Reuse one resolution-independent background for each theme and brightness.
    static Brush StudioSurface(int theme,bool dark) {
        int index=dark?1:0;
        if(surfaces[theme,index]!=null) return surfaces[theme,index];
        string[] palettes={"#8FA8A4","#868A97","#7597B6"};
        var top=Tint(palettes[theme]);
        var baseTone=Tint(dark?"#11151B":"#252F36");
        var drawing=new DrawingGroup();
        using(var ctx=drawing.Open()) {
            ctx.DrawRectangle(new LinearGradientBrush(baseTone,top,325),null,new Rect(0,0,1000,320));
            var folds=new[]{
                "M0,50 C210,250 538,221 790,0 H1000 V320 H0 Z",
                "M0,119 C327,334 587,46 1000,67 V320 H0 Z",
                "M0,257 C226,105 600,370 1000,29 V320 H0 Z",
                "M0,295 C282,114 608,420 1000,99 V320 H0 Z"
            };
            for(int i=0;i<folds.Length;i++) {
                var brush=new LinearGradientBrush(new GradientStopCollection {
                    new GradientStop(Color.FromArgb(168,top.R,top.G,top.B),0),
                    new GradientStop(Color.FromArgb(170,baseTone.R,baseTone.G,baseTone.B),.56),
                    new GradientStop(Color.FromArgb(58,5,10,15),1)
                },i%2==0?25:155);
                ctx.DrawGeometry(brush,new Pen(Paint("#20FFFFFF"),1),Geometry.Parse(folds[i]));
            }
            ctx.DrawRectangle(Paint(dark?"#80091018":"#52091018"),null,new Rect(0,0,1000,320));
        }
        var background=new DrawingBrush(drawing){Stretch=Stretch.Fill};
        background.Freeze();
        surfaces[theme,index]=background;
        return background;
    }
    void Section(string name) {
        var title=Label(name,18);
        title.Margin=new Thickness(0,21,0,10);
        options.Children.Add(title);
    }
    void DisplayPicker() {
        var screens=Output.Screens();
        var grid=new UniformGrid {Columns=screens.Length>1?2:1,Margin=new Thickness(-5,0,-5,14)};
        options.Children.Add(grid);
        if(screens.Length==0) {
            var note=Label("连接显示器后，在 Windows 显示设置中选择「扩展这些显示器」。",16,Brushes.White);
            note.Margin=new Thickness(25);
            grid.Children.Add(new Border {Background=StudioSurface(0,true),CornerRadius=new CornerRadius(6),
                Height=146,Child=note,Margin=new Thickness(5,0,5,0)});
            return;
        }
        foreach(var screen in screens) {
            var target=screen;
            bool selected=s.Target==target.DeviceName;
            string id=target.DeviceName.Substring(4).Replace("DISPLAY","");
            var card=new Border{CornerRadius=new CornerRadius(6),Background=StudioSurface(s.Theme,night),
                BorderBrush=selected?green:Brushes.Transparent,BorderThickness=new Thickness(2),
                Height=screens.Length==1?198:156,Margin=new Thickness(5,0,5,7)};
            var inside=new DockPanel{Margin=new Thickness(screens.Length==1?34:18,0,18,0)};
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            info.Children.Add(Label("显示器 "+id,27,Brushes.White));
            var resolution=Label(target.Bounds.Width+" × "+target.Bounds.Height,16,Paint("#D8FFFFFF"));
            resolution.Margin=new Thickness(0,5,0,16);
            info.Children.Add(resolution);
            var state=Label(selected?"✓  已选用":"选择此屏幕",14,selected?Brushes.Black:Brushes.White);
            info.Children.Add(new Border{HorizontalAlignment=HorizontalAlignment.Left,
                Background=selected?green:Paint("#530B1017"),Padding=new Thickness(13,6,13,6),
                CornerRadius=new CornerRadius(5),Child=state});
            inside.Children.Add(info);
            var artwork=new Grid {Width=320,Height=156};
            artwork.Children.Add(new Border{Background=Paint("#20FFFFFF"),BorderBrush=Paint("#80FFFFFF"),
                CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),Margin=new Thickness(4,2,108,31)});
            var face=new Border{Background=StudioSurface(s.Theme,true),BorderBrush=Paint("#BBFFFFFF"),
                CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(1),Margin=new Thickness(72,20,14,5)};
            var number=Label(id,54,Brushes.White);
            number.HorizontalAlignment=HorizontalAlignment.Center;
            face.Child=number;
            artwork.Children.Add(face);
            inside.Children.Add(new Viewbox {Child=artwork,HorizontalAlignment=HorizontalAlignment.Right,
                Margin=new Thickness(15,18,8,18),Stretch=Stretch.Uniform});
            card.Child=inside;
            var button=PictureButton(card,()=>{
                if(s.Target==target.DeviceName) return;
                s.Target=target.DeviceName;
                SyncOutput();
                Changed();
                RefreshOptions();
            },selected,"显示器 "+id);
            grid.Children.Add(button);
        }
    }
    Button PictureButton(Border card,Action action,bool selected,string name) {
        var button=new Button{Content=card,Cursor=Cursors.Hand,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        button.Template=new ControlTemplate(typeof(Button)){VisualTree=presenter};
        var edge=card.BorderBrush;
        button.MouseEnter+=(o,e)=>card.BorderBrush=green;
        button.MouseLeave+=(o,e)=>card.BorderBrush=selected?green:edge;
        button.Click+=(o,e)=>action();
        System.Windows.Automation.AutomationProperties.SetName(button,name);
        return button;
    }
    void ThemePicker() {
        var choices=new UniformGrid{Rows=1,Columns=3,Margin=new Thickness(-5,0,-5,0)};
        options.Children.Add(choices);
        for(int i=0;i<themes.Length;i++) {
            int index=i;
            bool selected=s.Theme==index;
            var row=new DockPanel {Margin=new Thickness(16,14,16,14)};
            var specimen=new Board {OnlyWidgets=true,Sample=Board.TypeSample,SampleTheme=index,IsHitTestVisible=false};
            row.Children.Add(new Border {Width=74,Height=54,CornerRadius=new CornerRadius(4),Background=StudioSurface(index,true),Child=specimen});
            var name=Label(themes[i],19);
            name.Margin=new Thickness(15,0,0,0);
            row.Children.Add(name);
            if(selected) {
                var tick=Label("✓",17,Brushes.Black);
                tick.HorizontalAlignment=HorizontalAlignment.Center;
                row.Children.Add(new Border{Width=23,Height=23,CornerRadius=new CornerRadius(12),Child=tick,Background=green,
                    HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center});
            }
            var card=new Border{Background=panel,Child=row,CornerRadius=new CornerRadius(6),Margin=new Thickness(5,0,5,0),
                BorderThickness=new Thickness(2),BorderBrush=selected?green:Brushes.Transparent};
            choices.Children.Add(PictureButton(card,()=>{
                if(s.Theme==index) return;
                s.Theme=index;
                Changed();
                RefreshOptions();
            },selected,themes[index]));
        }
    }
}
