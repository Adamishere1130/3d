using UnityEngine;

internal static class RangeHud
{
    public static void Draw(int score, int goal, float timeLeft, RangeWeapon weapon, bool confirmed)
    {
        float x=Screen.width*.5f,y=Screen.height*.5f;
        var cyan=new Color(.22f,1,.91f);
        void Bar(float a,float b,float w,float h,Color c){
            GUI.color=c; GUI.DrawTexture(new Rect(a,b,w,h),Texture2D.whiteTexture); GUI.color=Color.white;
        }
        void Label(float a,float b,float w,string msg,int size,Color color){
            var style=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=size,fontStyle=FontStyle.Bold};
            style.normal.textColor=color;
            GUI.Label(new Rect(a,b,w,40),msg,style);
        }
        var bg=new Color(.02f,.06f,.1f,.88f);
        Bar(x-145,18,290,44,bg);
        Label(x-145,19,290,$"DOCK 07     {score:00} / {goal}      {timeLeft:00.0}s",19,cyan);
        Bar(x-145,60,290*score/goal,3,cyan);
        Bar(2*x-200,2*y-80,176,54,bg);
        Label(2*x-200,2*y-74,176,weapon.Reloading?"RELOADING":$"{weapon.Ammo:00}  /  {RangeWeapon.Capacity}   AUTO",19,Color.white);
        if(weapon.Aim<.2f)
            Label(12,2*y-66,220,"[ T ]   "+weapon.Optics.Active.title,14,cyan);
        if(weapon.Aim>.8f)
        {
            // Draw concentric discs at the exact ray origin in screen space.
            float radius=Mathf.Clamp(Screen.height/450f,1.5f,4);
            void Disc(float r,Color tint)
            {
                int rows=Mathf.CeilToInt(r);
                for(int i=-rows;i<rows;i++)
                {
                    float width=Mathf.Sqrt(Mathf.Max(0,r*r-(i+.5f)*(i+.5f)));
                    if(width>0) Bar(x-width,y+i,2*width,1,tint);
                }
            }
            var red=new Color(1,.09f,.015f);
            float size=radius*7;
            switch(weapon.Optics.Active.pattern)
            {
                case WeaponAttachment.Reticle.Circle:
                    for(int i=0;i<64;i++)
                    {
                        float a=i*Mathf.PI/32;
                        Bar(x+Mathf.Cos(a)*size-radius*.4f,y+Mathf.Sin(a)*size-radius*.4f,radius*.8f,radius*.8f,red);
                    }
                    Disc(radius*.85f,red);
                    break;
                case WeaponAttachment.Reticle.Dot:
                    Disc(radius*2.1f,new Color(1,.03f,0,.19f));
                    Disc(radius,red);
                    break;
                case WeaponAttachment.Reticle.Chevron:
                    for(int i=0;i<6;i++)
                    {
                        Bar(x+i*radius*.55f-radius*.5f,y+i*radius*.45f,radius,radius,red);
                        Bar(x-i*radius*.55f-radius*.5f,y+i*radius*.45f,radius,radius,red);
                    }
                    break;
                case WeaponAttachment.Reticle.Cross:
                    Bar(x-size*2,y-1,size*4,2,Color.black);
                    Bar(x-1,y-size*2,2,size*4,Color.black);
                    Disc(radius,red);
                    break;
            }
            if(!confirmed) return;
        }
        var original = GUI.matrix;
            var c=confirmed?Color.yellow:Color.white;
            for(int i=0;i<4;i++){
                GUIUtility.RotateAroundPivot(confirmed?45+i*90:i*90,new(x,y));
                Bar(x+4+weapon.Kick*4,y-1,7,2,c);GUI.matrix=original;
            }
    }
}




