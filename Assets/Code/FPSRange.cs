// 游戏入口。先读 Start 看游戏怎样搭起来，再读 Update 看每一帧发生什么，最后读 Step 看一局如何推进。

// using 让下面可以直接写 Camera 等类型名，省去前面的 UnityEngine.。
using UnityEngine;

// 方括号里的特性告诉 Unity，挂这个脚本的物体还需要一个角色碰撞控制器。
[RequireComponent(typeof(CharacterController))]
// 冒号表示继承。继承 MonoBehaviour 后，Unity 会在合适的时机调用 Start、Update 等方法。
public class FPSRange : MonoBehaviour
{
    // enum 把几种互斥的状态起名。比如 Running 是正在玩，Paused 是暂停。
    public enum State { Menu, Running, Paused, Won, Lost }
    // const 表示编译时就确定的常量。胜利分数只在 RoundRules 里定义一次。
    public const int Goal = RoundRules.Goal;
    // float 可以保存小数，.09f 就是 0.09。场景里已保存的 Inspector 数值可能覆盖这里的初始值。
    public float speed = 5, sensitivity = .09f, roundSeconds = 45;
    // view 是玩家眼睛对应的摄像机，需要在场景中关联。
    public Camera view;
    // get 允许外部读取，private set 只允许这个类自己改写当前状态。
    public State Current { get; private set; }
    // new() 创建对象。readonly 固定的是引用，里面的分数和倒计时仍会变。
    readonly RoundRules round = new();
    // => 表示每次读取 Score 时直接取 round.Score，这样不会出现两份分数。
    public int Score => round.Score;
    // 这些字段让各帧共用同一组对象。输入、场景、角色、武器和声音各有自己的脚本。
    readonly PlayerControls controls = new();
    // 每次开始游戏创建一份文件，暂停和继续仍使用同一份。
    // 模式在开局时固定，避免同一局混合玩家操作和自动操作。
    readonly RangePilot pilot = new();
    public bool AutoPlay { get; private set; }
    public bool LoopBot { get; private set; }
    public float NextRoundIn { get; private set; }
    readonly RoundRecorder recorder = new();
    CharacterController body;
    RangeBuilder range;
    DroneDrill drill;
    internal DuelMatch Duel { get; private set; }
    public bool Versus { get; private set; }
    string pendingDuel;
    public void BeginDuel()
    {
        // 返回主菜单再点单挑，也要确认上一局已被 Python 处理。
        if (!DuelPolicy.Ready(pendingDuel))
        {
            NextRoundIn=0;
            WaitingForPolicy=true;
            return;
        }
        PrepareRound(State.Running,false,false,true);
    }
    public int BestChain => drill?.Best ?? 0;
    ActorActions actor;
    RangeWeapon weapon;
    WeaponAudio audioFx;

    // Unity 在第一次 Update 前调用 Start。void 表示方法完成后不返回数值。
    void Start()
    {
        // 先生成场地和枪，后面的武器对象才有模型可以控制。
        range = new RangeBuilder();
        range.Build(view);
        // GetComponent 从脚本所在的物体上找组件，view.transform 则记录相机的位置和旋转。
        body = GetComponent<CharacterController>();
        drill = new DroneDrill(range.targets, body);
        actor = new ActorActions(body,this,new Loadout(range.Gun));
        Duel = new DuelMatch(range,body,this,actor);
        audioFx = new WeaponAudio(gameObject.AddComponent<AudioSource>());
        weapon = new RangeWeapon(actor,view,range.Gun,range.Flash,audioFx);
        ResetRound();
    }

    // 启动和返回首页共用同一入口，点开始或按回车才进入 Running。
    public void ResetRound() => PrepareRound(State.Menu);
    public void BeginRound() => PrepareRound(State.Running);
    public void BeginAutoRound() => PrepareRound(State.Running, true);
    public void BeginBotLoop() => PrepareRound(State.Running, true, true);
    float waitTime, pollIn;
    public bool WaitingForPolicy { get; private set; }

    internal void RestartRound()
    {
        if (Versus && (Current==State.Won || Current==State.Lost))
        {
            BeginDuel();
            return;
        }
        if (AutoPlay && (Current == State.Won || Current == State.Lost))
        {
            NextRoundIn = 0;
            WaitingForPolicy = true;
            return;
        }
        PrepareRound(State.Running, AutoPlay, LoopBot, Versus);
    }

    // 暂停后只恢复游戏状态，不能重新装弹或重置分数。
    internal void ResumeRound() => Change(State.Running);

    void PrepareRound(State next, bool automatic = false, bool loop = false, bool versus = false)
    {
        // 下局首次请求预测时再加载，避免训练完成后沿用上一局的模型。
        predictor?.Dispose();
        predictor = null;
        recorder.Mark(next == State.Menu ? "menu" : "restart", true);
        // 只参考刚结束的完整机器人局，不用玩家历史，也不把提前退出当作失败。
        bool completed = AutoPlay && (Current == State.Won || Current == State.Lost);
        float previousMissRate = completed && weapon.Shots > 0 ? 1f - (float)Score / weapon.Shots : 0;
        weapon.Kit.SetBotMode(automatic);
        AutoPlay = automatic;
        LoopBot = automatic && loop;
        NextRoundIn = 3;
        WaitingForPolicy = false;
        waitTime = pollIn = 0;
        pilot.Reset();
        actor.Spawn(new Vector3(0,.02f,-3),Quaternion.identity);
        view.transform.SetPositionAndRotation(actor.Eye,actor.View);
        round.Reset(roundSeconds);
        Versus = versus;
        if (versus) pendingDuel=null;
        Duel.Reset(versus);
        if (versus)
        {
            foreach(var drone in range.targets) drone.gameObject.SetActive(false);
            Physics.SyncTransforms();
        }
        else RestoreTargets();
        // 只允许 AI 在开局前改装。确定弹匣后再装填，避免战斗途中凭空补弹。
        if (automatic)
            pilot.Equip(weapon.Kit, range.targets, view.transform.position, Goal, roundSeconds, previousMissRate);
        weapon.Reset();
        Change(next);
        if (next == State.Running) recorder.Begin(body, view.transform, weapon, AutoPlay, pilot.Style, Goal, Versus ? Duel : null);
    }

    // foreach 依次取出列表中的每一个靶子。SetActive(true) 让被击中的靶子重新出现。
    // 可选接口。需要查看模型预测时调用，不会把结果写回键鼠输入。
    PlayerModel predictor;
    readonly float[] modelState = new float[PlayerObservation.Count];
    public float[] PredictActions()
    {
        if (Current != State.Running || weapon == null) return null;
        if (predictor == null)
        {
            var asset = Resources.Load<Unity.InferenceEngine.ModelAsset>("Models/PlayerAI");
            if (!asset) return null;
            predictor = new PlayerModel(asset);
        }
        PlayerObservation.Capture(modelState, body, view, weapon, Versus ? Duel.Targets : range.targets, Time.deltaTime, sensitivity);
        return predictor.Predict(modelState);
    }

    void RestoreTargets()
    {
        drill.BeginWave(Score);
    }

    // 把状态和鼠标操作放在一起，避免菜单弹出后鼠标仍被锁在屏幕中央。
    void Change(State next)
    {
        if (next == State.Won) recorder.Mark("won", true);
        else if (next == State.Lost) recorder.Mark("lost", true, Versus ? -1 : roundSeconds);
        else if (Current == State.Running && next == State.Paused) recorder.Mark("pause");
        else if (Current == State.Paused && next == State.Running) recorder.Mark("resume");
        if (Versus && (next==State.Won || next==State.Lost)) pendingDuel=recorder.FileName;
        Current = next;
        bool playing = next == State.Running;
        // 条件 ? A : B 表示条件成立选 A，否则选 B。
        Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !playing;
        // ! 表示取反。离开游戏状态后必须松开鼠标才能再次开火。
        if(!playing) weapon.HoldFire();
    }

    // 切到其他窗口时 Unity 会通知这里。&& 表示两个条件都成立才暂停。
    void OnApplicationFocus(bool focused)
    {
        if(!focused && Current == State.Running) Change(State.Paused);
    }

    // previous 记住打开改枪面板前的状态，关闭时可以回到原处。
    bool customizing;
    State previous;
    // T 键和菜单按钮都走这个方法，所以两种打开方式遵守同样的规则。
    internal void ToggleLoadout()
    {
        // || 表示或者。换弹过程中不切换配件，避免动画还在引用旧弹匣。
        if(weapon.Reloading && (Current==State.Running || Current==State.Paused)) return;
        if(!customizing)
        {
            previous=Current;
            Change(State.Paused);
        }
        else Change(previous);
        // 给布尔值取反，相当于把开关从开拨到关，或从关拨到开。
        customizing=!customizing;
        weapon.Preview(customizing);
    }

    // Unity 每帧调用一次。return 会立即结束本次 Update，下一帧仍会再进来。
    void Update()
    {
        // 先把键鼠读到 controls，后面各模块看到的是同一帧输入。
        controls.Read();
        // 连续试玩只在用户主动选择后开启。结算页等待三秒，按 Esc 可直接退出。
        if (WaitingForPolicy || (LoopBot && (Current == State.Won || Current == State.Lost)))
        {
            if (controls.Pause) ResetRound();
            else if (controls.Restart) RestartRound();
            else if (Application.isFocused) AdvanceLoop(Time.deltaTime);
            return;
        }
        if(controls.Attachments || (customizing && controls.Pause)) { ToggleLoadout(); return; }
        // 改枪时只更新展示姿势，不推进比赛时间，也不处理移动和射击。
        if(customizing) { weapon.Preview(true); return; }
        if(controls.Restart) { RestartRound(); return; }
        if(Current != State.Running) return;
        // 即使没按 Esc，鼠标意外解锁也会暂停。
        if(controls.Pause || Cursor.lockState != CursorLockMode.Locked)
        {
            Change(State.Paused);
            return;
        }
        // deltaTime 是上一帧到这一帧经过的秒数。60 帧每秒时约为 0.0167 秒。
        Step(controls,Time.deltaTime);
    }

    // 上一局已完成计分和存盘，下一局会重新生成路线、装填弹药并复位靶子。
    void AdvanceLoop(float dt)
    {
        NextRoundIn -= dt;
        if (NextRoundIn > 0) return;
        // 不阻塞主线程。最多额外等十二秒，超时沿用已有策略。
        NextRoundIn = 0;
        WaitingForPolicy = true;
        waitTime += dt;
        pollIn -= dt;
        if (pollIn > 0) return;
        pollIn = .25f;
        bool duelNext=Versus || Current==State.Menu;
        if (duelNext ? !DuelPolicy.Ready(pendingDuel) : !RangePilot.Processed(recorder.FileName))
        {
            if (waitTime < 12) return;
            Debug.LogWarning("本局学习超时，继续使用上一次可用策略。");
        }
        PrepareRound(State.Running, !duelNext, LoopBot, duelNext);
    }

    // Step 由上面的 Update 主动调用。把 dt 作为参数传进来，也方便测试固定步长。
    void Step(ActionInput input, float dt)
    {
        // 先决定输入，再执行一次动作。靶场机器人、玩家使用相同的第一人称流程。
        if (!Versus)
        {
            if (!round.Advance(dt)) { Change(State.Lost); return; }
            drill.Tick(dt);
        }
        if (AutoPlay)
            input = pilot.Read(body.transform, view.transform, range.targets, weapon, sensitivity, dt, Goal - Score, round.Remaining);
        recorder.Observe(body,view,weapon,Versus ? Duel.Targets : range.targets,dt,sensitivity);
        int before = weapon.Shots;
        var target = actor.Tick(input,dt);
        view.transform.SetPositionAndRotation(actor.Eye,actor.View);
        weapon.Present(input,dt);
        // 模式只决定命中后如何扣血或计分。
        if (Versus)
        {
            bool hit = Duel.Hit(target);
            if (hit) audioFx.Play(true);
            if (Duel.Enemy > 0) Duel.Tick(dt);
            recorder.Tick(dt,body,view.transform,input,weapon,Duel.Hits,hit ? 0 : -1);
            if (Duel.Enemy <= 0) Change(State.Won);
            else if (Duel.Health <= 0) Change(State.Lost);
            return;
        }
        // 所有靶子的名字相同，用列表下标区分。打空或打墙都记为 -1。
        int targetIndex = target ? range.targets.IndexOf(target) : -1;
        if (weapon.Shots > before) drill.Shot(targetIndex >= 0);
        var result = targetIndex >= 0 ? round.Hit(range.targets.Count) : RoundRules.HitResult.Continue;
        // 要在计分之后、胜利结算之前记录，确保最后一枪也写入文件。
        recorder.Tick(dt, body, view.transform, input, weapon, Score, targetIndex);
        if (targetIndex < 0) return;
        // 隐藏代替销毁，这样下一组能直接复用同一批靶子。
        target.gameObject.SetActive(false);
        audioFx.Play(true);
        // switch 按命中结果选择分支。普通命中不需要额外操作，达到目标则结束游戏。
        switch (result)
        {
            case RoundRules.HitResult.Won: Change(State.Won); break;
            case RoundRules.HitResult.RestoreTargets: RestoreTargets(); break;
        }
    }

    // Unity 绘制界面或处理界面事件时调用，可能一帧多次，所以倒计时放在 Update。
    void OnGUI()
    {
        // 初始化还没结束时没有武器对象，先跳过绘制以免访问空引用。
        if(weapon == null) return;
        if(WaitingForPolicy && (Versus || Current==State.Menu))
        {
            GUI.Box(new Rect(Screen.width*.5f-135,Screen.height*.5f-20,270,40),"LEARNING...    /    ESC  MENU");
            return;
        }
        if(customizing)
        {
            if(weapon.Kit.Draw()) ToggleLoadout();
            return;
        }
        // 游戏中只画准星、得分等信息。其他状态会继续往下画菜单。
        if(Current == State.Running)
        {
            if (AutoPlay)
            {
                GUI.Box(new Rect(12, 76, 270, 68), (LoopBot ? "BOT LOOP" : "BOT") + "   /   " + pilot.Decision
                    + "\n" + pilot.KitDecision + "\n" + pilot.Learning);
            }
            if (Versus) RangeHud.Draw(0,Goal,0,weapon,Duel.Confirmed,drill,Duel);
            else RangeHud.Draw(Score,Goal,round.Remaining,weapon,round.ShowHit,drill);
            return;
        }
        // 首页、暂停和结算的显示与按钮行为都在 MainMenu.cs。
        MainMenu.Draw(this, weapon.Shots);
    }

    // Unity 销毁脚本时释放鼠标并清理运行时创建的资源。
    void OnDestroy()
    {
        recorder.Mark("exit", true);
        predictor?.Dispose();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        // ?. 表示对象存在才调用，避免初始化未完成时清理出错。
        audioFx?.Dispose();
        Duel?.Dispose();
        range?.Dispose();
    }
}
