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
        var title=Label(name,16);
        title.FontWeight=FontWeights.SemiBold;
        title.Margin=new Thickness(0,21,0,10);
        options.Children.Add(title);
    }
    static readonly ImageSource product=LoadProduct();
    static ImageSource LoadProduct() {
        using(var stream=typeof(ControlCenter).Assembly.GetManifestResourceStream("VITRA.Keyboard.png")) {
            if(stream==null) return null;
            var bitmap=new System.Windows.Media.Imaging.BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmap.StreamSource=stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
    }
    void DisplayPicker() {
        var screens=Output.Screens();
        var hero=new Grid{Height=304,Background=Paint("#10151B")};
        hero.SizeChanged+=(o,e)=>{
            hero.Clip=new RectangleGeometry(new Rect(e.NewSize),18,18);
            ((Image)hero.Children[0]).Width=Math.Min(444,e.NewSize.Width*.59);
        };
        hero.Children.Add(new Image{Source=product,Width=444,OpacityMask=new LinearGradientBrush(new GradientStopCollection{new GradientStop(Colors.Transparent,0),new GradientStop(Colors.Black,.12)},0),Stretch=Stretch.UniformToFill,HorizontalAlignment=HorizontalAlignment.Right});
        hero.Children.Add(new Border{Background=new LinearGradientBrush(new GradientStopCollection{
            new GradientStop(Tint("#FF1C293B"),0),new GradientStop(Tint("#FF10151B"),.38),
            new GradientStop(Tint("#0010151B"),.59)},0)});
        var caption=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(32,0,0,0)};
        var name=Label("VITRA One",35,Brushes.White);
        name.FontWeight=FontWeights.SemiBold;
        caption.Children.Add(name);
        var description=Label("84 键   /   "+themes[s.Theme],15,Paint("#C5D3E5"));
        description.Margin=new Thickness(1,4,0,25);
        caption.Children.Add(description);
        var edit=ActionButton("",()=>Navigate(1));
        edit.Background=Paint("#24FFFFFF");edit.MouseLeave+=(o,e)=>edit.Background=Paint("#24FFFFFF");
        edit.Content=IconText("paintbrush","更改外观",Brushes.White);
        edit.HorizontalAlignment=HorizontalAlignment.Left;
        caption.Children.Add(edit);
        hero.Children.Add(caption);
        options.Children.Add(hero);
        Section("输出显示器");
        if(screens.Length==0) {
            var note=Label("连接副屏后，在 Windows 显示设置中选择「扩展这些显示器」。",14,muted);
            options.Children.Add(new Border{Child=note,Padding=new Thickness(17),Background=panel,CornerRadius=new CornerRadius(11),Margin=new Thickness(0,0,0,5)});
            return;
        }
        var grid=new UniformGrid{Columns=Math.Min(2,screens.Length),Margin=new Thickness(-3,0,-3,3)};
        options.Children.Add(grid);
        foreach(var screen in screens) {
            var target=screen;
            bool selected=s.Target==target.DeviceName;
            string id=target.DeviceName.Substring(4).Replace("DISPLAY","");
            var row=new DockPanel{Margin=new Thickness(16,13,16,13)};
            var display=new Border{Width=52,Height=34,Background=StudioSurface(s.Theme,true),CornerRadius=new CornerRadius(5),Margin=new Thickness(0,0,16,0)};
            var number=Label(id,16,Brushes.White);
            number.HorizontalAlignment=HorizontalAlignment.Center;
            display.Child=number;
            row.Children.Add(display);
            var info=new StackPanel();
            info.Children.Add(Label("显示器 "+id,15));
            info.Children.Add(Label(target.Bounds.Width+" × "+target.Bounds.Height,12,muted));
            row.Children.Add(info);
            var state=Label(selected?"✓  已选用":"选择",14,selected?accentText:muted);
            state.HorizontalAlignment=HorizontalAlignment.Right;
            row.Children.Add(state);
            var card=new Border{CornerRadius=new CornerRadius(12),Background=panel,Child=row,Margin=new Thickness(3,0,3,3),
                BorderBrush=selected?green:Brushes.Transparent,BorderThickness=new Thickness(2)};
            grid.Children.Add(PictureButton(card,()=>{
                if(s.Target==target.DeviceName) return;
                s.Target=target.DeviceName;
                SyncOutput();
                Changed();
                RefreshOptions();
            },selected,"显示器 "+id));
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
                var tick=Label("✓",17,Brushes.White);
                tick.HorizontalAlignment=HorizontalAlignment.Center;
                row.Children.Add(new Border{Width=23,Height=23,CornerRadius=new CornerRadius(12),Child=tick,Background=green,
                    HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center});
            }
            var card=new Border{Background=panel,Child=row,CornerRadius=new CornerRadius(12),Margin=new Thickness(5,0,5,0),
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
