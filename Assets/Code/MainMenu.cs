using UnityEngine;

// 主菜单只有两个比赛入口。结算的胜负和血量均从第一人称一方读取。
internal static class MainMenu
{
    public static void Draw(FPSRange game)
    {
        var state=game.Current;
        bool home=state==FPSRange.State.Menu;
        bool paused=state==FPSRange.State.Paused;
        bool won=state==FPSRange.State.Won;
        bool bots=game.SelfPlay;
        var previous=GUI.matrix;
        var tint=GUI.backgroundColor;
        float scale=Mathf.Min(1.4f,Screen.width/510f,Screen.height/340f);
        GameUI.SetOrigin(Screen.width*.5f,Screen.height*.5f,scale);
        var mint=new Color(.27f,1,.84f);
        GameUI.Bar(-232,-150,464,300,new Color(.02f,.055f,.08f,.95f));
        GameUI.Bar(-232,-150,464,3,mint);
        void Text(float y,string label,int size,Color color)
        {
            var style=GameUI.Bold(size,TextAnchor.MiddleCenter);
            style.normal.textColor=color;
            GUI.Label(new Rect(-226,y,452,34),label,style);
        }
        Text(-137,"D O C K   0 7     /     D U E L",13,mint);
        string title=home?"SELECT MODE":paused?"PAUSED":bots?(won?"BOT A WINS":"BOT B WINS"):(won?"VICTORY":"DEFEAT");
        Text(-105,title,26,Color.white);
        if(home)
        {
            GUI.backgroundColor=mint;
            if(GUI.Button(new Rect(-164,-47,328,46),"01     PLAYER   VS   BOT      /      1v1")) game.BeginDuel();
            GUI.backgroundColor=tint;
            if(GUI.Button(new Rect(-164,9,328,46),Application.isEditor?"02     BOT   VS   BOT      /      AUTO TRAIN":"02     BOT   VS   BOT      /      WATCH")) game.BeginSelfPlay();
            Text(67,"T   LOADOUT       /       ENTER   PLAYER VS BOT",13,mint);
            Text(98,"WASD    SHIFT    CTRL    SPACE    Q/E    LMB    RMB    R",12,Color.white);
        }
        else
        {
            Text(-68,$"{(bots?"BOT A":"YOU")}    {game.Duel.Health} HP      /      {(bots?"BOT B":"BOT")}    {game.Duel.Enemy} HP",15,mint);
            if(GUI.Button(new Rect(-140,-17,280,41),paused?"RESUME":"REMATCH"))
            {
                if(paused) game.ResumeRound(); else game.RestartRound();
            }
            if(GUI.Button(new Rect(-140,34,280,41),"MAIN MENU")) game.ResetRound();
            Text(88,bots?"BOT A POV     /     MAIN MENU TO STOP":"T   LOADOUT     /     ENTER  REMATCH",13,Color.white);
        }
        GUI.backgroundColor=tint;
        GUI.matrix=previous;
    }
}
