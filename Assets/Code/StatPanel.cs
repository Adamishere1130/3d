// 改枪界面右侧的数值条。只比较和显示两组结果，不会真的给枪换配件。

using UnityEngine;

internal static class StatPanel
{
    // baseline 是比较起点，result 是比较终点。option 非空时表示正在预览候选配件。
    public static void Draw(WeaponStats baseline,WeaponStats result,string option)
    {
        // OnGUI 也会处理键盘、鼠标等事件。这里只在 Unity 要重画画面时绘制。
        if(Event.current.type!=EventType.Repaint) return;
        var good=new Color(.29f,1,.82f);
        var bad=new Color(1,.46f,.36f);
        var muted=new Color(.68f,.76f,.81f);
        var text=GameUI.Bold(14);
        // 写在 Draw 内部的局部方法可以复用外面的文字样式。right 控制是否靠右对齐。
        void Label(float x,float y,float width,string value,Color color,bool right=false)
        {
            text.alignment=right?TextAnchor.MiddleRight:TextAnchor.MiddleLeft;
            text.normal.textColor=color;
            GUI.Label(new Rect(x,y,width,22),value,text);
        }
        // 标题根据是否正在预览切换，保证能看出哪一列是更换前，哪一列是更换后。
        GameUI.Bar(0,0,570,248,new Color(.024f,.046f,.065f,.97f));
        Label(16,7,300,option==null?"M4A1    /    PERFORMANCE":"PREVIEW    /    "+option,good);
        Label(312,7,72,option==null?"BASE":"NOW",muted,true);
        Label(388,7,82,option==null?"EQUIPPED":"PREVIEW",Color.white,true);
        Label(474,7,80,"CHANGE",muted,true);
        GameUI.Bar(18,34,534,1,new Color(.18f,.26f,.3f));
        int row=0;
        // 每次调用绘制一行。max 决定条的显示刻度，lower 为真表示数值越小越好。
        void Stat(string title,float from,float to,float max,string format,bool lower=false)
        {
            // row++ 先用当前行号计算高度，再为下一行加一。
            float y=40+row++*22.5f;
            float delta=to-from;
            // 小数运算可能留下很小的误差，差距足够大才当作变化。
            bool changed=Mathf.Abs(delta)>.0001f;
            // 例如换弹时间减少属于改善，而移速减少属于变差，所以颜色还取决于 lower。
            Color color=!changed?muted:(delta<0)==lower?good:bad;
            // 把数值除以刻度上限得到比例，再换算到 173 像素宽的条上。这不会限制实战数值。
            float a=173*Mathf.Clamp01(from/max),b=173*Mathf.Clamp01(to/max);
            Label(16,y,128,title,Color.white);
            GameUI.Bar(144,y+8,173,7,new Color(.15f,.21f,.25f));
            // 共同部分画灰色，差额单独着色，白色竖线标出原来的数值。
            GameUI.Bar(144,y+8,Mathf.Min(a,b),7,new Color(.54f,.67f,.72f));
            if(changed) GameUI.Bar(144+Mathf.Min(a,b),y+8,Mathf.Max(2,Mathf.Abs(a-b)),7,color);
            GameUI.Bar(143+a,y+5,2,13,Color.white);
            // ToString(format) 按指定小数位数显示。正变化前额外补一个加号。
            Label(320,y,64,from.ToString(format),muted,true);
            Label(388,y,82,to.ToString(format),Color.white,true);
            Label(474,y,80,changed?(delta>0?"+":"")+delta.ToString(format):"-",color,true);
        }
        // 每行都复用上方的 Stat。最后传 true 的项目如开镜时间、后坐力，降低才是提升。
        Stat("ADS   ms",baseline.AdsMs,result.AdsMs,330,"0",true);
        Stat("VERTICAL   %",baseline.Recoil,result.Recoil,140,"0",true);
        Stat("HORIZONTAL %",baseline.Horizontal,result.Horizontal,140,"0",true);
        Stat("MOVE   %",baseline.Mobility,result.Mobility,110,"0");
        Stat("ZOOM   x",baseline.Zoom,result.Zoom,6,"0.0");
        Stat("MAG   rds",baseline.Capacity,result.Capacity,50,"0");
        Stat("RELOAD   s",baseline.Reload,result.Reload,3,"0.00",true);
        Stat("VOLUME   %",baseline.Volume,result.Volume,100,"0",true);
        Stat("RATE   rpm",baseline.Rpm,result.Rpm,800,"0");
    }
}
