// 游戏启动时 FPSRange.Start 进入 Menu 状态。首页、暂停页和结算页共用同一个面板。
// 改标题看 DrawHeader，改按钮看 DrawButtons，改底部操作说明看 DrawHelp。
using UnityEngine;

internal static class MainMenu
{
    // Unity 在绘制界面时可能一帧调用多次。这里只画菜单，不推进比赛时间。
    public static void Draw(FPSRange game, int shots)
    {
        var state = game.Current;
        var previous = GUI.matrix;
        float scale = Mathf.Min(1.25f, Screen.width / 500f, Screen.height / 310f);
        GameUI.SetOrigin(Screen.width / 2f, Screen.height / 2f, scale);
        GameUI.Bar(-232, -140, 464, 280, new Color(.02f, .06f, .1f, .91f));

        // 三块内容共用一个文字样式。根据屏幕中心定位，负坐标表示向左或向上。
        var style = GameUI.Bold(25, TextAnchor.MiddleCenter);
        DrawHeader(game, shots, style);
        DrawButtons(game, state);
        DrawHelp(style);
        GUI.matrix = previous;
    }

    // switch 按状态选标题。首页显示任务，暂停和结算显示本局战绩。
    static void DrawHeader(FPSRange game, int shots, GUIStyle style)
    {
        string title = game.Current switch
        {
            FPSRange.State.Menu => "DOCK 07   /   ARENA",
            FPSRange.State.Paused => "PAUSED",
            FPSRange.State.Won => "RANGE CLEAR",
            _ => "TIME UP"
        };
        if (game.Versus) title = game.Current == FPSRange.State.Paused ? "DUEL PAUSED" :
            game.Current == FPSRange.State.Won ? "DUEL WON" : "DUEL LOST";
        if (game.AutoPlay) title = (game.LoopBot ? "LOOP   /   " : "BOT   /   ") + title;
        style.normal.textColor = new Color(.22f, 1, .91f);
        GUI.Label(new Rect(-220, -121, 440, 38), title, style);

        // $ 允许在字符串中放变量，冒号后的 0 指定显示为整数。
        string subtitle = game.Current == FPSRange.State.Menu
            ? $"DUEL   100 HP      /      DRILL   {FPSRange.Goal} IN {game.roundSeconds:0}s"
            : $"{game.Score} HITS    /    {shots} SHOTS    /    BEST STREAK  {game.BestChain}";
        if (game.Versus) subtitle = $"YOU  {game.Duel.Health} HP    /    SENTRY  {game.Duel.Enemy} HP    /    {game.Duel.Hits} HITS";
        style.fontSize = 15;
        style.normal.textColor = Color.white;
        GUI.Label(new Rect(-220, -80, 440, 30), subtitle, style);
    }

    // 使用绘制开始时的状态，避免点第一个按钮后第二个按钮在同一帧突然改变。
    static void DrawButtons(FPSRange game, FPSRange.State state)
    {
        bool home = state == FPSRange.State.Menu;
        bool paused = state == FPSRange.State.Paused;
        // 首页左侧手动开局，右侧自动演示。中途可按 Esc 返回主菜单换模式。
        if (home)
        {
            if (GUI.Button(new Rect(-130, -40, 126, 38), "DRONE DRILL")) game.BeginRound();
            if (GUI.Button(new Rect(4, -40, 126, 38), "BOT   /   1 ROUND")) game.BeginAutoRound();
            if (GUI.Button(new Rect(-130, 5, 126, 34), "LOADOUT   [ T ]")) game.ToggleLoadout();
            if (GUI.Button(new Rect(4, 5, 126, 34), "BOT LOOP")) game.BeginBotLoop();
            var tint = GUI.backgroundColor;
            GUI.backgroundColor = new Color(.2f,1,.82f);
            if (GUI.Button(new Rect(-130,44,260,32),"1v1   /   PLAYER VS SENTRY")) game.BeginDuel();
            GUI.backgroundColor = tint;
            return;
        }
        string primary = paused ? "RESUME" : game.WaitingForPolicy ? "LEARNING..." : game.LoopBot
            ? $"NEXT ROUND   /   {Mathf.CeilToInt(game.NextRoundIn)}s" : "TRY AGAIN";
        if (GUI.Button(new Rect(-130, -40, 260, 38), primary))
        {
            // 继续游戏保留分数和弹药，开始或重试则重新初始化。
            if (paused) game.ResumeRound();
            else game.RestartRound();
        }
        if (GUI.Button(new Rect(-130, 5, 260, 34), game.AutoPlay ? "STOP BOT   /   MAIN MENU" : "MAIN MENU")) game.ResetRound();
    }

    // 这里的文字只是提示，真正的按键读取在 PlayerControls.cs。
    static void DrawHelp(GUIStyle style)
    {
        style.fontSize = 13;
        GUI.Label(new Rect(-224, 77, 448, 28), "WASD MOVE   Q/E LEAN   SHIFT RUN   SPACE JUMP   ESC PAUSE", style);
        GUI.Label(new Rect(-224, 100, 448, 28), "LMB  FIRE     RMB  AIM     R  RELOAD     ENTER  RESTART", style);
    }
}
