// 每局一个本地 CSV。这里只观察游戏结果，不读系统键盘、不上传数据，也不参与命中判断。
using System;
using System.IO;
using System.Text;
using UnityEngine;

internal sealed class RoundRecorder
{
    // 第二版每个游戏帧一行。操作前的观测与操作后的结果分开，适合学习下一步动作。
    const string Header = "time_s,event,x,y,z,yaw_deg,pitch_up_deg,move_x,move_z,sprint,jump,grounded,lean," +
        "mouse_dx,mouse_dy,aim,zoom,trigger,reload_key,reloading,ammo,shots,hits,accuracy_pct,target_id," +
        "schema,step,focus_id,"; 
    int botStyle, botGoal;
    DuelMatch duel;
    public string FileName { get; private set; }
    readonly float[] observation = new float[PlayerObservation.Count];
    readonly StringBuilder line = new(640);
    StreamWriter file;
    double time, nextFlush;
    int shots, step, focus;
    bool reloading;
    string lastPose, lastTotals;

    public void Begin(CharacterController body, Transform eyes, RangeWeapon weapon, bool automatic, int style, int goal, DuelMatch match = null)
    {
        try
        {
            // 三类数据从创建时就分开。旧文件名不变，Python 默认只读取玩家目录。
            duel = match;
            string folder = Path.Combine(Application.persistentDataPath, duel != null ? "DuelRounds" : automatic ? "AutoRounds" : "Rounds");
            Directory.CreateDirectory(folder);
            // 时间方便查找，随机编号防止快速重开时覆盖旧文件。
            string name = $"round_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}.csv";
            string path = Path.Combine(folder, name);
            file = new StreamWriter(path, false, new UTF8Encoding(true));
            FileName = name;
            botGoal = automatic ? goal : 0;
            botStyle = style;
            // 仅在机器人文件里记录策略，最后的观测列和玩家格式不变。
            // 仅单挑写入机器人的战术和装备，保留玩家输入特征的列顺序。
            file.WriteLine(Header + (duel != null ? "duel_style,duel_rules,sentry_parts,player_hp,sentry_hp,sentry_shots," : automatic ? "bot_style,bot_goal," : "") + PlayerObservation.Columns);
            time = 0;
            step = 0;
            nextFlush = 1;
            focus = -1;
            shots = weapon.Shots;
            reloading = weapon.Reloading;
            Snapshot("start", body, eyes, new ActionInput(), weapon, 0, -1);
            file.Flush();
            Debug.Log("本局记录已创建 " + path);
        }
        catch (Exception error) { Failed(error); }
    }

    // 获取玩家按下本帧按键之前的状态，菜单和暂停都不会走到这里。
    public void Observe(CharacterController body, Camera camera, RangeWeapon weapon,
        System.Collections.Generic.List<Transform> targets, float dt, float sensitivity)
    {
        if (file == null) return;
        try { focus = PlayerObservation.Capture(observation, body, camera, weapon, targets, dt, sensitivity); }
        catch (Exception error) { Failed(error); }
    }

    // 与 Observe 配对。这里的分数和弹药已经包含本帧开火结果。
    public void Tick(float dt, CharacterController body, Transform eyes, ActionInput input,
        RangeWeapon weapon, int hits, int targetIndex)
    {
        if (file == null) return;
        time += dt;
        step++;
        string kind = weapon.Shots > shots ? (targetIndex >= 0 ? "hit" : "miss")
            : reloading != weapon.Reloading ? (weapon.Reloading ? "reload_start" : "reload_end") : "sample";
        shots = weapon.Shots;
        reloading = weapon.Reloading;
        try
        {
            Snapshot(kind, body, eyes, input, weapon, hits, targetIndex);
            if (time >= nextFlush)
            {
                file.Flush();
                nextFlush = time + 1;
            }
        }
        catch (Exception error) { Failed(error); }
    }

    // x/y/z 是实际位置，move_x/z 是玩家想走的方向。撞墙时可以看出两者的区别。
    void Snapshot(string kind, CharacterController body, Transform eyes, ActionInput input,
        RangeWeapon weapon, int hits, int targetIndex)
    {
        var p = body.transform.position;
        float yaw = body.transform.eulerAngles.y;
        float pitch = Mathf.DeltaAngle(eyes.localEulerAngles.x, 0);
        float accuracy = shots == 0 ? 0 : 100f * hits / shots;
        // Invariant 保证用小数点，防止不同电脑的数字格式把 CSV 拆成多列。
        lastPose = FormattableString.Invariant($"{p.x:F5},{p.y:F5},{p.z:F5},{yaw:F4},{pitch:F4}");
        string movement = FormattableString.Invariant($"{input.Move.x:F4},{input.Move.z:F4},{input.Sprint},{input.Jump},{body.isGrounded},{input.Lean},{input.Look.x},{input.Look.y}");
        string actions = FormattableString.Invariant($"{input.Aim},{weapon.Aim:F4},{input.Fire},{input.Reload},{weapon.Reloading}");
        lastTotals = FormattableString.Invariant($"{weapon.Ammo},{shots},{hits},{accuracy:F2}");
        Write(kind, movement, actions, targetIndex, step > 0);
    }

    void Write(string kind, string movement, string actions, int targetIndex, bool frame = false)
    {
        line.Clear();
        line.Append(FormattableString.Invariant($"{time:F6},{kind},{lastPose},{movement},{actions},{lastTotals},{targetIndex},2,{step},{(frame ? focus : -1)}"));
        if (duel != null)
        {
            line.Append(',').Append(duel.Plan.style).Append(",3,").Append(duel.Equipped)
                .Append(',').Append(duel.Health).Append(',').Append(duel.Enemy).Append(',').Append(duel.Shots);
        }
        if (botGoal > 0) line.Append(',').Append(botStyle).Append(',').Append(botGoal);
        // 控制事件没有本帧输入，用空列保持每行宽度相同。
        if (frame)
        {
            foreach (float value in observation)
                line.Append(',').Append(value.ToString("G9", System.Globalization.CultureInfo.InvariantCulture));
        }
        else line.Append(',', observation.Length);
        file.WriteLine(line.ToString());
    }

    // 暂停、继续和结束只写时间与统计，不重复上一发或跳跃的输入。
    public void Mark(string kind, bool end = false, float finalSeconds = -1)
    {
        if (file == null) return;
        try
        {
            if (finalSeconds >= 0) time = finalSeconds;
            // 留空 8 个移动字段和 5 个操作字段。-1 表示这一行没有命中靶子。
            Write(kind, ",,,,,,,", ",,,,", -1);
            file.Flush();
            if (end)
            {
                Close();
#if UNITY_EDITOR
                // 必须先关闭 CSV，Python 才能读到最后一行。发布版只保留本地记录。
                TrainingBridge.Request();
#endif
            }
        }
        catch (Exception error) { Failed(error); }
    }

    void Close()
    {
        var open = file;
        file = null;
        open?.Dispose();
    }

    // 磁盘写入失败只停止记录，不能因此中断游戏。下一局会重新尝试。
    void Failed(Exception error)
    {
        FileName = null;
        Debug.LogWarning("本局记录中断 " + error.Message);
        try { Close(); }
        catch (IOException e) { Debug.LogWarning(e.Message); }
    }
}
