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
        var original = GUI.matrix;
            var c=confirmed?Color.yellow:Color.white;
            for(int i=0;i<4;i++){
                GUIUtility.RotateAroundPivot(confirmed?45+i*90:i*90,new(x,y));
                Bar(x+4+weapon.Kick*4,y-1,7,2,c);GUI.matrix=original;
            }
    }
}
