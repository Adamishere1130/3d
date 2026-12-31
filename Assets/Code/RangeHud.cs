// 游戏中的信息显示层。它读取分数、时间、弹药和瞄准状态，只负责把它们画在屏幕上。

using UnityEngine;

internal static class RangeHud
{
    // confirmed 表示命中提示是否还在显示时间内，由 RoundRules.ShowHit 给出。
    public static void Draw(int score, int goal, float timeLeft, RangeWeapon weapon, bool confirmed, DroneDrill drill, DuelMatch duel = null)
    {
        // 屏幕宽高各取一半就是中心，对应 RangeWeapon 检测射击时的视口中心。
        float x=Screen.width*.5f,y=Screen.height*.5f;
        var cyan=new Color(.22f,1,.91f);
        // Label 是重复使用的文字绘制方法。GUIStyle 控制字号、粗细、颜色和对齐方式。
        void Label(float a,float b,float w,string msg,int size,Color color){
            var style=GameUI.Bold(size, TextAnchor.MiddleCenter);
            style.normal.textColor=color;
            GUI.Label(new Rect(a,b,w,40),msg,style);
        }
        var bg=new Color(.02f,.06f,.1f,.88f);
        if (duel != null) duel.Draw();
        else
        {
            // 顶部显示成绩和倒计时。00 让一位数前补零，00.0 让秒数保留一位小数。
            GameUI.Bar(x-145,18,290,44,bg);
            Label(x-145,19,290,$"DOCK 07     {score:00} / {goal}      {timeLeft:00.0}s",19,cyan);
            // 已命中数除以目标数得到进度。下一块在右下角显示弹药或换弹提示。
            GameUI.Bar(x-145,60,290*score/goal,3,cyan);
            // 连中只作个人挑战，不加分、不延长时间。
            GameUI.Bar(x-111,63,222,27,bg);
            Label(x-111,56,222,$"{drill.Label}     /     STREAK  {drill.Chain:00}",14,Color.white);
        }
        GameUI.Bar(2*x-200,2*y-80,176,54,bg);
        Label(2*x-200,2*y-74,176,weapon.Reloading?"RELOADING":$"{weapon.Ammo:00}  /  {weapon.Capacity}   AUTO",19,Color.white);
        if(weapon.Aim<.2f)
            Label(12,2*y-66,220,"[ T ]   "+weapon.Optics.Active.title,14,cyan);
        // 与 RangeWeapon.Pose 的对齐阈值一致，开镜到 92% 后才绘制瞄具图案。
        if(weapon.Aim>=RangeWeapon.SightAligned)
        {
            // Draw concentric discs at the exact ray origin in screen space.
            float radius=Mathf.Clamp(Screen.height/450f,1.5f,4);
            // 没有直接画圆的按钮，这里把很多条一像素高的横线拼成实心圆。
            void Disc(float r,Color tint)
            {
                int rows=Mathf.CeilToInt(r);
                for(int i=-rows;i<rows;i++)
                {
                    // 根据圆的半径和这一行离圆心的距离，用勾股定理算横线的一半宽度。
                    float width=Mathf.Sqrt(Mathf.Max(0,r*r-(i+.5f)*(i+.5f)));
                    if(width>0) GameUI.Bar(x-width,y+i,2*width,1,tint);
                }
            }
            var red=new Color(1,.09f,.015f);
            float size=radius*7;
            // 从已装备瞄具读取准星类型。每个 case 画一种图案，break 结束该分支。
            switch(weapon.Optics.Active.pattern)
            {
                case WeaponAttachment.Reticle.Iron:
                    Disc(radius*1.4f,new Color(0,0,0,.8f));
                    Disc(radius*.86f,new Color(1,.32f,.08f));
                    break;
                case WeaponAttachment.Reticle.Circle:
                    // 在圆周等间隔取 64 个位置，每个位置画一个小方块，合起来形成圆环。
                    for(int i=0;i<64;i++)
                    {
                        float a=i*Mathf.PI/32;
                        GameUI.Bar(x+Mathf.Cos(a)*size-radius*.4f,y+Mathf.Sin(a)*size-radius*.4f,radius*.8f,radius*.8f,red);
                    }
                    Disc(radius*.85f,red);
                    break;
                case WeaponAttachment.Reticle.Dot:
                    Disc(radius*2.1f,new Color(1,.03f,0,.19f));
                    Disc(radius,red);
                    break;
                case WeaponAttachment.Reticle.Chevron:
                    // 每层画左右对称的两点，逐行向外张开，组成尖角。
                    for(int i=0;i<6;i++)
                    {
                        GameUI.Bar(x+i*radius*.55f-radius*.5f,y+i*radius*.45f,radius,radius,red);
                        GameUI.Bar(x-i*radius*.55f-radius*.5f,y+i*radius*.45f,radius,radius,red);
                    }
                    break;
                case WeaponAttachment.Reticle.Cross:
                    GameUI.Bar(x-size*2,y-1,size*4,2,Color.black);
                    GameUI.Bar(x-1,y-size*2,2,size*4,Color.black);
                    Disc(radius,red);
                    break;
            }
            // 瞄准时如果没有命中提示，画完镜内图案就返回，避免再叠加腰射准星。
            if(!confirmed) return;
        }
        // 保存绘图变换，每次绕中心旋转后都恢复。命中时用黄色斜叉，普通腰射用白色十字。
        var original = GUI.matrix;
            var c=confirmed?Color.yellow:Color.white;
            for(int i=0;i<4;i++){
                GUIUtility.RotateAroundPivot(confirmed?45+i*90:i*90,new(x,y));
                GameUI.Bar(x+4+weapon.Kick*4,y-1,7,2,c);GUI.matrix=original;
            }
    }
}
