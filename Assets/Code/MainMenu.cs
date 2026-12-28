using UnityEngine;

internal static class MainMenu
{
    public enum Action { None, Play, Restart, Home, Optics }

    public static Action Draw(FPSRange.State state, int score, int shots, float seconds)
    {
        bool paused = state == FPSRange.State.Paused;
        bool home = state == FPSRange.State.Menu;
        string title = state switch {
            FPSRange.State.Menu => "DOCK 07   /   TARGET DRILL",
            FPSRange.State.Paused => "PAUSED",
            FPSRange.State.Won => "RANGE CLEAR",
            _ => "TIME UP"
        };
        float scale = Mathf.Min(1.25f, Screen.width/500f, Screen.height/310f);
        var matrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width/2f,Screen.height/2f,0),Quaternion.identity,Vector3.one*scale);
        GUI.color = new Color(.02f,.06f,.1f,.91f);
        GUI.DrawTexture(new Rect(-232,-140,464,280),Texture2D.whiteTexture);
        GUI.color = Color.white;
        var style = new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=25,fontStyle=FontStyle.Bold};
        style.normal.textColor = new Color(.22f,1,.91f);
        GUI.Label(new Rect(-220,-121,440,38),title,style);
        style.fontSize = 15;
        style.normal.textColor = Color.white;
        GUI.Label(new Rect(-220,-80,440,30),home ? $"{FPSRange.Goal} DRONES   /   {seconds:0} SECONDS" : $"{score} HITS    /    {shots} SHOTS",style);
        var result = Action.None;
        if(GUI.Button(new Rect(-130,-40,260,38),home ? "START" : paused ? "RESUME" : "TRY AGAIN"))
            result = paused ? Action.Play : Action.Restart;
        if(home && GUI.Button(new Rect(-130,5,260,34),"OPTICS    [ T ]")) result=Action.Optics;
        if(!home && GUI.Button(new Rect(-130,5,260,34),"MAIN MENU")) result = Action.Home;
        style.fontSize = 13;
        GUI.Label(new Rect(-224,54,448,28),"WASD MOVE   Q/E LEAN   SHIFT RUN   SPACE JUMP   ESC PAUSE",style);
        GUI.Label(new Rect(-224,82,448,28),"LMB  FIRE     RMB  AIM     R  RELOAD     ENTER  RESTART",style);
        GUI.matrix = matrix;
        return result;
    }
}




