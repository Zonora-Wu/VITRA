using System;
using System.Windows.Controls;

partial class ControlCenter {
    void LightingParameters(LightingLayer layer) {
        var e=layer.Effect;
        bool motion=e==LightingEffect.Rainbow || e==LightingEffect.Flow || e==LightingEffect.Meteor || e==LightingEffect.Aurora;
        bool particles=e==LightingEffect.Meteor || e==LightingEffect.Rain || e==LightingEffect.Matrix;
        if(e!=LightingEffect.Static && e!=LightingEffect.Custom && e!=LightingEffect.Heatmap &&
            e!=LightingEffect.Reactive && e!=LightingEffect.Spectrum && e!=LightingEffect.Starlight)
            Range("速度",5,1000,layer.Speed*100,v=>layer.Speed=v/100,"%");
        if(motion) {
            string[] names={"水平","垂直","对角线","径向"};
            if(e==LightingEffect.Meteor) names=new[]{"水平","垂直","对角线"};
            LightingList("方向",names,Math.Min(layer.Direction,names.Length-1),i=>{layer.Direction=i;LightingEdited();});
        }
        if(e!=LightingEffect.Rainbow) {
            var row=Line("颜色列表");
            var colors=new TextBox{Text=layer.Colors,Width=320,Height=30,ToolTip="#FFFFFF,#87EB00"};
            row.Children.Add(colors);
            row.Children.Add(ActionButton("应用",()=>{
                RememberLighting();layer.Colors=colors.Text.Trim();LightingEdited();
            }));
            if(e!=LightingEffect.Custom)
                LightingList("颜色模式",new[]{"单色／默认色板","多色","渐变","彩虹"},layer.Palette,i=>{layer.Palette=i;LightingEdited();});
        }
        if(e!=LightingEffect.Static && e!=LightingEffect.Rainbow) {
            var row=Line("背景颜色");
            row.Children.Add(ActionButton(layer.Background,()=>{
                string color=PickLightingColor(layer.Background);
                if(color!=null) {RememberLighting();layer.Background=color;LightingEdited();}
            }));
        }
        if(e==LightingEffect.Rainbow || layer.Palette==3 || e==LightingEffect.Rain || e==LightingEffect.Matrix)
            Range("饱和度",0,100,layer.Saturation*100,v=>layer.Saturation=v/100,"%");
        if(e==LightingEffect.Flow || e==LightingEffect.Starlight || e==LightingEffect.Meteor || e==LightingEffect.Rain)
            Range("密度／数量",1,100,layer.Density*100,v=>layer.Density=v/100,"%");
        if(e==LightingEffect.Flow || e==LightingEffect.Rainbow || e==LightingEffect.Ripple || e==LightingEffect.Crossfire || e==LightingEffect.Aurora)
            Range(e==LightingEffect.Rainbow?"波长":"宽度",10,1000,layer.Width*100,v=>layer.Width=v/100,"% 键距");
        if(particles || e==LightingEffect.Aurora)
            Range(e==LightingEffect.Aurora?"波动幅度":"拖尾长度",10,2000,layer.Trail*100,v=>layer.Trail=v/100,"% 键距");
        if(e==LightingEffect.Reactive || e==LightingEffect.Crossfire || e==LightingEffect.Starlight || e==LightingEffect.Heatmap)
            Range("渐隐／持续时间",80,20000,layer.Fade*1000,v=>layer.Fade=v/1000,"ms");
        if(e==LightingEffect.Ripple || e==LightingEffect.Starlight)
            Range("触发频率",3,600,layer.Frequency*60,v=>layer.Frequency=v/60,"次/分");
        if(e==LightingEffect.Breathing) {
            Range("呼吸周期",100,20000,1000/layer.Frequency,v=>layer.Frequency=1000/v,"ms");
            Range("最低亮度",0,100,layer.Minimum*100,v=>layer.Minimum=Math.Min(v/100,layer.Maximum),"%");
            Range("最高亮度",0,100,layer.Maximum*100,v=>layer.Maximum=Math.Max(v/100,layer.Minimum),"%");
        }
        if(e==LightingEffect.Ripple || e==LightingEffect.Crossfire)
            Range("传播半径",50,4000,layer.Radius*100,v=>layer.Radius=v/100,"% 键距");
        if(e==LightingEffect.Ripple || (motion && layer.Direction==3)) {
            Range("中心 X",0,100,layer.OriginX*100,v=>layer.OriginX=v/100,"%");
            Range("中心 Y",0,100,layer.OriginY*100,v=>layer.OriginY=v/100,"%");
        }
        string[] modes=null;
        if(e==LightingEffect.Ripple) modes=new[]{"周期","按键","周期与按键"};
        if(e==LightingEffect.Reactive) modes=new[]{"按下触发","释放触发","按住持续"};
        if(e==LightingEffect.Crossfire) modes=new[]{"即时","逐步传播"};
        if(e==LightingEffect.Heatmap) modes=new[]{"实时","累计","时间衰减"};
        if(e==LightingEffect.Fire) modes=new[]{"经典火焰","蓝色火焰","紫色火焰","自定义色板"};
        if(e==LightingEffect.Rain || e==LightingEffect.Matrix) modes=new[]{"单色","彩色","矩阵绿"};
        if(e==LightingEffect.Spectrum) modes=new[]{"柱状","镜像","中心扩散"};
        if(modes!=null) LightingList("模式",modes,Math.Min(layer.Mode,modes.Length-1),i=>{layer.Mode=i;LightingEdited();});
        if(e==LightingEffect.Flow || e==LightingEffect.Spectrum)
            LightingButtons(e==LightingEffect.Flow?"运动方式":"峰值",new[]{e==LightingEffect.Flow?(layer.Alternate?"往返":"循环"):(layer.Alternate?"保持":"关闭")},i=>{layer.Alternate=!layer.Alternate;LightingEdited();});
        if(e==LightingEffect.Spectrum) {
            Range("灵敏度",10,400,layer.Sensitivity*100,v=>layer.Sensitivity=v/100,"%");
            Range("平滑程度",0,98,layer.Smooth*100,v=>layer.Smooth=v/100,"%");
            if(AudioAnalyzer.Shared.RecentBlock==null) Line("音频输入").Children.Add(Label("等待默认输出设备的音频",14,muted));
        }
        if(e==LightingEffect.Heatmap)
            LightingButtons("匿名键位计数",new[]{"重置热力图"},i=>LightingEngine.Shared.ClearHeat());
    }
}
