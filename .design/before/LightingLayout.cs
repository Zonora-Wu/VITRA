using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

sealed class LightingKey {
    public readonly int Physical,Virtual;
    public readonly string Label,Zone;
    public readonly Rect Bounds;
    public Point Center {get {return new Point(Bounds.X+Bounds.Width/2,Bounds.Y+Bounds.Height/2);}}
    public LightingKey(int physical,int code,string label,string zone,Rect bounds) {
        Physical=physical;Virtual=code;Label=label;Zone=zone;Bounds=bounds;
    }
}
sealed class KeyboardLayout {
    public static readonly string[] Names={"60%","65%","75%","80%","96%","100%"};
    public static readonly KeyboardLayout[] All=Enumerable.Range(0,6).Select(i=>new KeyboardLayout(i)).ToArray();
    public readonly List<LightingKey> Keys=new List<LightingKey>();
    readonly Dictionary<int,LightingKey> byVirtual=new Dictionary<int,LightingKey>();
    public LightingKey Find(int code) {LightingKey key;return byVirtual.TryGetValue(code,out key)?key:null;}
    public double Width,Height;
    void Add(string zone,double x,double y,double w,double h,int code,string name) {
        var key=new LightingKey(Keys.Count,code,name,zone,new Rect(x,y,w,h));
        Keys.Add(key);
        if(code!=0 && !byVirtual.ContainsKey(code)) byVirtual.Add(code,key);
        Width=Math.Max(Width,x+w);Height=Math.Max(Height,y+h);
    }
    void Row(double y,string labels,int[] codes,params double[] widths) {
        var names=labels.Split(' ');
        double x=0;
        for(int i=0;i<codes.Length;i++) {
            double w=i<widths.Length?widths[i]:1;
            Add("主键区",x,y,w,1,codes[i],names[i]);x+=w;
        }
    }
    KeyboardLayout(int layout) {
        bool function=layout>=2, separated=layout==3 || layout==5;
        double y=layout==2?1:function?1.35:0;
        Row(y,(function?"~":"Esc")+" 1 2 3 4 5 6 7 8 9 0 - = Back",new[]{function?192:27,49,50,51,52,53,54,55,56,57,48,189,187,8},1,1,1,1,1,1,1,1,1,1,1,1,1,2);
        Row(y+1,@"Tab Q W E R T Y U I O P [ ] \",new[]{9,81,87,69,82,84,89,85,73,79,80,219,221,220},1.5,1,1,1,1,1,1,1,1,1,1,1,1,1.5);
        Row(y+2,"Caps A S D F G H J K L ; '",new[]{20,65,83,68,70,71,72,74,75,76,186,222},1.75);
        bool compact=layout==1 || layout==2 || layout==4;
        Row(y+3,"Shift Z X C V B N M , . / Shift",new[]{160,90,88,67,86,66,78,77,188,190,191,161},2.25,1,1,1,1,1,1,1,1,1,1,compact?1.75:2.75);
        if(compact) {
            Row(y+4,"Ctrl Win Alt Space Alt Fn Ctrl",new[]{162,91,164,32,165,255,163},1.25,1.25,1.25,6.25,1,1,1);
            Add("导航区",14,y+3,1,1,38,"↑");
            for(int i=0;i<3;i++) Add("导航区",13+i,y+4,1,1,new[]{37,40,39}[i],new[]{"←","↓","→"}[i]);
            if(layout==2) {
                Add("导航区",14,0,1,1,46,"Del");
                Add("导航区",15,1,1,1,33,"PgUp");
                Add("导航区",15,2,1,1,34,"PgDn");
                Add("导航区",15,3,1,1,35,"End");
            } else {
                for(int i=0;i<3;i++) Add("导航区",15,y+i,1,1,new[]{46,33,34}[i],new[]{"Del","PgUp","PgDn"}[i]);
                if(layout!=4) Add("导航区",15,y+3,1,1,35,"End");
            }
        } else Row(y+4,"Ctrl Win Alt Space Alt Win Menu Ctrl",new[]{162,91,164,32,165,92,93,163},1.25,1.25,1.25,6.25,1.25,1.25,1.25,1.25);
        if(function) Add("功能区",0,0,1,1,27,"Esc");
        if(function) for(int i=0;i<12;i++)
            Add("功能区",(layout==2?1:1.5)+i+(separated?i/4*.4:0),0,1,1,112+i,"F"+(i+1));
        if(separated) {
            string[] labels={"Ins","Home","PgUp","Del","End","PgDn","Prt","Scr","Pause"};
            int[] codes={45,36,33,46,35,34,44,145,19};
            for(int i=0;i<9;i++) Add("导航区",15.4+i%3,i>=6?0:y+i/3,1,1,codes[i],labels[i]);
            Add("导航区",16.4,y+3,1,1,38,"↑");
            for(int i=0;i<3;i++) Add("导航区",15.4+i,y+4,1,1,new[]{37,40,39}[i],new[]{"←","↓","→"}[i]);
        }
        if(layout>=4) {
            double x=separated?18.8:16.25;
            int[] codes={144,111,106,109,103,104,105,107,100,101,102,97,98,99,Desktop.NumpadEnter,96,110};
            string[] labels={"Num","/","*","-","7","8","9","+","4","5","6","1","2","3","Enter","0","."};
            for(int i=0;i<codes.Length;i++) {
                int col=i<11?i%4:i<15?i-11:i==15?0:2;
                int row=i<11?i/4:i<15?3:4;
                Add("数字区",x+col,y+row,i==15?2:1,i==7 || i==14?2:1,codes[i],labels[i]);
            }
        }
        // Append missing switches to preserve physical IDs in existing masks and presets.
        Add("主键区",12.75,y+2,2.25,1,13,"Enter");
        if(layout==2) {
            Add("功能区",13,0,1,1,44,"Prt");
            Add("导航区",15,0,1,1,36,"Home");
            Add("导航区",15,4,1,1,45,"Ins");
        }
    }
}

