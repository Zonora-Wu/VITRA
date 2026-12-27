using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Globalization;
using System.Diagnostics;

partial class Board : FrameworkElement {
    public static Settings Config;
    public static Player Music=new Player();
    public static bool Photoshop;
    public static Stopwatch Clock=Stopwatch.StartNew();
    public static int Selected=-1;
    public bool OnlyWidgets;
    public bool OnlyKeys;
    public int Sample;
    public const int TypeSample=-1;
    public int SampleTheme;
    public bool Preview;
    public Action<int> Pick;
    public Action LayoutReady;
    public bool OriginalPet;
    public readonly List<Rect> PetAreas=new List<Rect>();
    readonly List<Rect> previousPets=new List<Rect>();
    public List<Rect> Buttons=new List<Rect>();
    public static readonly FontFamily DefaultFont=new FontFamily(
        new Uri(AppDomain.CurrentDomain.BaseDirectory),
        "./smiley-sans-v2.0.1/SmileySans-Oblique.ttf#Smiley Sans");
    static readonly FontFamily[] Fonts={DefaultFont,new FontFamily("Arial"),new FontFamily("Consolas")};
    static readonly Brush white=Brushes.White;
    static readonly Dictionary<string,Geometry>[] glyphs=new Dictionary<string,Geometry>[Fonts.Length];
    static int glyphCount;
    // Keep the expensive text geometry on the WPF visual tree during animation.
    readonly DrawingVisual widgets=new DrawingVisual();
    readonly DrawingVisual clockLayer=new DrawingVisual();
    readonly DrawingVisual effects=new DrawingVisual();
    readonly DrawingVisual legends=new DrawingVisual();
    readonly VisualCollection layers;
    protected override int VisualChildrenCount { get { return layers.Count; } }
    protected override Visual GetVisualChild(int index) { return layers[index]; }
    readonly SolidColorBrush[] keyColors=new SolidColorBrush[Keycap.All.Count];
    readonly Point[] positions=new Point[Keycap.All.Count];
    readonly PressTransforms motion=new PressTransforms();
    public void UpdatePress(double now) {motion.Update(now);}
    readonly List<Rect> previousButtons=new List<Rect>();
    DrawingContext dc;
    SolidColorBrush accent;
    bool shift,ctrl,alt,caps,photoshop;
    double unit;
    public Board() {
        layers=new VisualCollection(this){waves,widgets,musicLayer,clockLayer,performanceLayer,effects,legends};
        ClipToBounds=true;
        BindMusicInput(this);
        MouseLeftButtonDown+=(s,e)=>{
            var point=e.GetPosition(this);
            if(!OnlyWidgets && Pick!=null) for(int i=0;i<positions.Length;i++) if((positions[i]-point).Length<unit*.5) { Pick(i); break; }
        };
    }
    public static double Now { get { return Clock.Elapsed.TotalMilliseconds; } }
    public static void ReadInput() {
        foreach(var key in Keycap.All) key.Down=key.Code!=255 && Desktop.Held(key.Code);
    }
    public static void Spin(double dt) {
        Music.Speed+=( (Music.Playing?38:0)-Music.Speed )*(1-Math.Exp(-dt*4));
        Music.Angle=(Music.Angle+Music.Speed*dt)%360;
    }
    public Point Position(int i) {
        var key=Keycap.All[i];
        if(OnlyKeys) return new Point(key.X*unit,key.Y*unit);
        var s=Config;
        double u=ActualWidth/16*s.Scale;
        double y=ActualHeight+(key.Y-6)*u+s.Y*ActualWidth;
        double shift=s.Current.Shift(y/ActualHeight,s.PanelWidth*ActualHeight/ActualWidth);
        return new Point(ActualWidth*(.5+s.X)+(key.X-8+s.Dx[i])*u,y-shift*ActualHeight+s.Dy[i]*u);
    }
    void Text(string text,double x,double y,double size,Brush brush,double max=0,
        TextAlignment alignment=TextAlignment.Center) {
        if(String.IsNullOrEmpty(text)) return;
        int theme=Sample==TypeSample?SampleTheme:Config.Theme;
        var letters=glyphs[theme] ?? (glyphs[theme]=new Dictionary<string,Geometry>());
        Geometry shape;
        if(!letters.TryGetValue(text,out shape)) {
            var face=new Typeface(Fonts[theme],FontStyles.Normal,
                theme==0?FontWeights.Normal:FontWeights.Bold,FontStretches.Normal);
            var label=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,face,100,white,1);
            shape=label.BuildGeometry(new Point());
            if(shape.Bounds.IsEmpty) return;
            if(theme==2 && text.Length<12) shape=Pixelate(shape);
            shape.Freeze();
            if(glyphCount>=640) {
                foreach(var cache in glyphs) if(cache!=null) cache.Clear();
                glyphCount=0;
            }
            letters[text]=shape;
            glyphCount++;
        }
        var bounds=shape.Bounds;
        double scale=size/100;
        if(max>0) scale=Math.Min(scale,max/bounds.Width);
        double anchor=alignment==TextAlignment.Left?bounds.Left:
            alignment==TextAlignment.Right?bounds.Right:bounds.Left+bounds.Width/2;
        var transform=new MatrixTransform(scale,0,0,scale,
            x-anchor*scale,y-(bounds.Y+bounds.Height/2)*scale);
        transform.Freeze();
        dc.PushTransform(transform);
        dc.DrawGeometry(brush,null,shape);
        dc.Pop();
    }
    static Geometry Pixelate(Geometry source) {
        var bounds=source.Bounds;
        var pixels=new StreamGeometry();
        const double step=6;
        using(var grid=pixels.Open()) {
            for(double y=bounds.Top;y<bounds.Bottom;y+=step) {
                for(double x=bounds.Left;x<bounds.Right;x+=step) {
                    if(!source.FillContains(new Point(x+3,y+3))) continue;
                    grid.BeginFigure(new Point(x,y),true,true);
                    grid.LineTo(new Point(x+step,y),true,false);
                    grid.LineTo(new Point(x+step,y+step),true,false);
                    grid.LineTo(new Point(x,y+step),true,false);
                }
            }
        }
        return pixels.Bounds.IsEmpty?source:pixels;
    }
    protected override void OnRender(DrawingContext context) {
        if(ActualHeight<1 || ActualWidth<1) return;
        var s=Config;
        unit=ActualWidth/16*(OnlyKeys?1:s.Scale);
        accent=(SolidColorBrush)ClockFace.Paint(s.Accent,Brushes.White);
        if(Preview) context.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        widgets.Opacity=OnlyKeys?0:1;
        musicLayer.Opacity=performanceLayer.Opacity=clockLayer.Opacity=widgets.Opacity;
        if(OnlyKeys) {Array.Clear(DateAreas,0,4);Buttons.Clear();PetAreas.Clear();}
        else RefreshWidgets();
        if(LayoutReady!=null && (!System.Linq.Enumerable.SequenceEqual(oldDates,DateAreas) || !System.Linq.Enumerable.SequenceEqual(previousButtons,Buttons) || !System.Linq.Enumerable.SequenceEqual(previousPets,PetAreas))) {
            previousPets.Clear();
            previousPets.AddRange(PetAreas);
            DateAreas.CopyTo(oldDates,0);
            previousButtons.Clear();
            previousButtons.AddRange(Buttons);
            LayoutReady();
        }
        if(OnlyWidgets) {
            waves.Opacity=effects.Opacity=legends.Opacity=0;
            return;
        }
        if(keyColors[0]==null)
            for(int i=0;i<keyColors.Length;i++) keyColors[i]=new SolidColorBrush(Colors.White);
        waves.Opacity=effects.Opacity=legends.Opacity=1;
        for(int i=0;i<positions.Length;i++) positions[i]=Position(i);
        RefreshKeys(true);
        RefreshEffects();
    }
    public void RefreshWidgets() {
        if(accent==null || ActualWidth<1 || ActualHeight<1) return;
        Buttons.Clear();
        PetAreas.Clear();
        Array.Clear(DateAreas,0,4);
        musicAreas.Clear();
        performanceCount=clockCount=0;
        using(var context=widgets.RenderOpen()) {
            dc=context;
            Widgets();
        }
        dc=null;
        if(musicAreas.Count==0) {using(musicLayer.RenderOpen()) {}}
        else RefreshMusic();
        RefreshClocks(DateTime.Now);
        RefreshPerformance(true);
    }
    public void RefreshKeys(bool force=false) {
        if(OnlyWidgets || keyColors[0]==null) return;
        bool newShift=Desktop.Held(160)||Desktop.Held(161);
        bool newCtrl=Desktop.Held(162)||Desktop.Held(163);
        bool newAlt=Desktop.Held(164)||Desktop.Held(165);
        bool newCaps=(Desktop.GetKeyState(20)&1)!=0;
        bool newPhotoshop=Photoshop && Config.Adapt;
        if(force || Config.KeyHighlight) {
            for(int i=0;i<Keycap.All.Count;i++) {
                var key=Keycap.All[i];
                Color color=Config.KeyHighlight && (key.Down || (key.Code==20 && newCaps))?accent.Color:Colors.White;
                if(keyColors[i].Color!=color) keyColors[i].Color=color;
            }
        }
        if(!force && shift==newShift && ctrl==newCtrl && alt==newAlt && caps==newCaps && photoshop==newPhotoshop) return;
        shift=newShift;
        ctrl=newCtrl;
        alt=newAlt;
        caps=newCaps;
        photoshop=newPhotoshop;
        using(var context=legends.RenderOpen()) {
            dc=context;
            DrawLegends();
        }
        dc=null;
    }
    public void RefreshEffects() {
        if(OnlyWidgets || keyColors[0]==null) return;
        using(var context=effects.RenderOpen()) DrawEffects(context);
    }
    readonly WaterField water=new WaterField();
    readonly DrawingVisual waves=new DrawingVisual();
    bool wavesVisible;
    void DrawEffects(DrawingContext context) {
        var s=Config;
        if(!s.LightingEnabled) {
            if(wavesVisible) using(waves.RenderOpen()) {}
            wavesVisible=false;
            return;
        }
        var profile=s.LightingProfiles[s.LightingIndex];
        var layout=KeyboardLayout.All[profile.Layout];
        bool hasWater=WaterHistory.Enabled(profile);
        double top=OnlyKeys?0:ActualHeight*s.Header;
        double first=double.MaxValue,last=double.MinValue;
        foreach(var p in positions){first=Math.Min(first,p.Y);last=Math.Max(last,p.Y);}
        top=Math.Max(top,first-unit*.5);
        double bottom=Math.Min(ActualHeight,last+unit*.5);
        var area=new Rect(0,top,ActualWidth,Math.Max(0,bottom-top));
        if(hasWater || wavesVisible) using(var background=waves.RenderOpen()) {
            if(hasWater) water.Draw(background,profile,area,unit,positions,LightingEngine.Shared,new Rect(RenderSize));
        }
        wavesVisible=hasWater;
        if(bottom<=top) return;
        context.PushClip(new RectangleGeometry(area));
        for(int i=0;i<Keycap.All.Count;i++) {
            var key=layout.Find(Keycap.All[i].Code);
            if(key==null) continue;
            Point center=positions[i];
            double width=unit*(Keycap.All[i].Width-.1);
            var bounds=new Rect(center.X-width/2,center.Y-unit*.44,width,unit*.88);
            SwitchLight.For(key.Physical).Draw(context,bounds,unit);
            if(hasWater && !(s.KeyHighlight && (Keycap.All[i].Down || (Keycap.All[i].Code==20 && caps)))) {
                var tint=(SolidColorBrush)water.Label(key.Physical,Brushes.White);
                if(keyColors[i].Color!=tint.Color) keyColors[i].Color=tint.Color;
            }
        }
        context.Pop();
    }
    void DrawLegends() {
        motion.Clear();
        for(int i=0;i<Keycap.All.Count;i++) {
            var key=Keycap.All[i];
            Point p=positions[i];
            if(Preview && i==Selected) dc.DrawEllipse(null,new Pen(accent,1.5),p,unit*.46,unit*.46);
            string icon=photoshop?key.Icon(ctrl,shift,alt):"";
            var color=keyColors[i];
            string name=key.Legend(shift,caps);
            if(Config.PressAnimation) dc.PushTransform(motion.Bind(key.Code,p,unit,.105));
            if(icon.Length>0) {
                Text(name,p.X-unit*.23,p.Y-unit*.22,unit*.24,color);
                MorphIcons.Draw(dc,icon,p.X+unit*.06,p.Y+unit*.06,unit*.39,ctrl||alt||shift?accent:white);
            } else Text(name,p.X,p.Y,unit*(name.Length>1?.275:.44),color,unit*.89);
            if(Config.PressAnimation) dc.Pop();
        }
    }
}

