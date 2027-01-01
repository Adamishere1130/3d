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
    public float speed=5,sensitivity=.09f;
    public Camera view;
    public State Current {get;private set;}
    public bool SelfPlay {get;private set;}
    public bool WaitingForPolicy {get;private set;}
    internal DuelMatch Duel {get;private set;}
    readonly PlayerControls controls=new();
    readonly RoundRecorder recorder=new();
    CharacterController body;
    RangeBuilder range;
    string pendingDuel;
    float waitTime,pollIn;
    bool originalBackground;
    int previousGeneration=-1,rounds,winsA;
    bool awaitingTraining,recordFailed;
    string problem;
    public int CompletedSelfPlay=>rounds;
    public int Generation=>Duel?.Plan?.network?.generation??-1;

    ActorActions actor;
    RangeWeapon weapon;
    WeaponAudio audioFx;

    // Unity 在第一次 Update 前调用 Start。void 表示方法完成后不返回数值。
    void Start()
    {
        // 先生成场地和枪，后面的武器对象才有模型可以控制。
        originalBackground=Application.runInBackground;
        range = new RangeBuilder();
        range.Build(view);
        // GetComponent 从脚本所在的物体上找组件，view.transform 则记录相机的位置和旋转。
        body = GetComponent<CharacterController>();
        actor = new ActorActions(body,this,new Loadout(range.Gun));
        Duel = new DuelMatch(range,body,this,actor);
        audioFx = new WeaponAudio(gameObject.AddComponent<AudioSource>());
        weapon = new RangeWeapon(actor,view,range.Gun,range.Flash,audioFx);
        ResetRound();
    }

    // 两种模式共用同一场地和第一人称相机。自战时 A 的输入由独立的大脑生成。
    public void BeginDuel()=>Begin(false);
    public void BeginSelfPlay()
    {
        rounds=winsA=0;
        Begin(true);
    }
    internal void RestartRound()=>Begin(SelfPlay);
    internal void ResumeRound()=>Change(State.Running);
    public void ResetRound()
    {
        recorder.Mark("menu",true);
        SelfPlay=WaitingForPolicy=recordFailed=false;
        if(string.IsNullOrEmpty(pendingDuel)) awaitingTraining=false;
        problem=null;
        Application.runInBackground=originalBackground;
        Prepare(false);
    }

    void Begin(bool selfPlay)
    {
        recorder.Mark("restart",true);
        SelfPlay=selfPlay;
        if(SelfPlay) Application.runInBackground=true;
        if(SelfPlay && awaitingTraining){WaitForUpdate();return;}
        if(!DuelPolicy.Ready(pendingDuel))
        {
            waitTime=pollIn=0;
            WaitingForPolicy=true;
            return;
        }
        Prepare(true);
    }

    void WaitForUpdate()
    {
        waitTime=pollIn=0;
        WaitingForPolicy=true;
        problem=null;
    }

    void PollLearning()
    {
        if(controls.Pause){ResetRound();return;}
        if(recordFailed) return;
        waitTime+=Time.unscaledDeltaTime;
        pollIn-=Time.unscaledDeltaTime;
        if(pollIn>0) return;
        pollIn=.5f;
        if(!SelfPlay)
        {
            if(waitTime>=12 || DuelPolicy.Ready(pendingDuel)) Prepare(true);
            return;
        }
        var snapshot=DuelPolicy.Read();
        bool ready=awaitingTraining?snapshot.Trained(pendingDuel,previousGeneration):DuelPolicy.Ready(pendingDuel);
        if(ready && snapshot.network!=null && snapshot.network.Check(weapon.Kit))
        {
            Prepare(true,snapshot);
            return;
        }
        if(waitTime>=45) problem="TRAINING DELAYED   /   CHECK Python/output/last.log";
    }

    void Prepare(bool active,DuelPolicy snapshot=null)
    {
        predictor?.Dispose();
        predictor=null;
        weapon.Kit.SetBotMode(SelfPlay);
        if(!active) actor.Spawn(new Vector3(0,.02f,-3),Quaternion.identity);
        Duel.Reset(active,SelfPlay,snapshot);
        if(active && SelfPlay && Application.isEditor && !Duel.ModelsReady)
        {
            WaitForUpdate();
            problem="MODEL NOT READY";
            return;
        }
        view.transform.SetPositionAndRotation(actor.Eye,actor.View);
        weapon.Reset();
        Change(active?State.Running:State.Menu);
        if(active)
        {
            awaitingTraining=false;
            problem=null;
            pendingDuel=null;
            WaitingForPolicy=false;
            recorder.Begin(body,view.transform,weapon,Duel);
            if(SelfPlay && string.IsNullOrEmpty(recorder.FileName))
            {
                Change(State.Paused);
                WaitForUpdate();
                recordFailed=true;
                problem="RECORDING FAILED   /   CHECK DISK SPACE";
            }
        }
    }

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
        PlayerObservation.Capture(modelState, body, view, weapon, Duel.Targets, Time.deltaTime, sensitivity);
        return predictor.Predict(modelState);
    }

    // 把状态和鼠标操作放在一起，避免菜单弹出后鼠标仍被锁在屏幕中央。
    void Change(State next)
    {
        if (next == State.Won) recorder.Mark("won", true);
        else if (next == State.Lost) recorder.Mark("lost", true);
        else if (Current == State.Running && next == State.Paused) recorder.Mark("pause");
        else if (Current == State.Paused && next == State.Running) recorder.Mark("resume");
        if (next==State.Won || next==State.Lost) pendingDuel=recorder.FileName;
        Current = next;
        if(SelfPlay && Application.isEditor && (next==State.Won || next==State.Lost))
        {
            rounds++;
            if(next==State.Won) winsA++;
            previousGeneration=Generation;
            awaitingTraining=true;
            WaitForUpdate();
            recordFailed=string.IsNullOrEmpty(pendingDuel);
            if(recordFailed) problem="RECORDING FAILED   /   RETURN TO MENU";
        }
        bool playing = next == State.Running;
        // 条件 ? A : B 表示条件成立选 A，否则选 B。
        Cursor.lockState = playing && !SelfPlay ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !playing || SelfPlay;
        // ! 表示取反。离开游戏状态后必须松开鼠标才能再次开火。
        if(!playing && !SelfPlay) weapon.HoldFire();
    }

    // 切到其他窗口时 Unity 会通知这里。&& 表示两个条件都成立才暂停。
    void OnApplicationFocus(bool focused)
    {
        if(!focused && !SelfPlay && Current == State.Running) Change(State.Paused);
    }

    // previous 记住打开改枪面板前的状态，关闭时可以回到原处。
    bool customizing;
    State previous;
    // T 键和菜单按钮都走这个方法，所以两种打开方式遵守同样的规则。
    internal void ToggleLoadout()
    {
        // || 表示或者。换弹过程中不切换配件，避免动画还在引用旧弹匣。
        if(SelfPlay) return;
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
        // 训练在独立进程运行。等待期间既不模拟新一局，也不让回车跳过模型校验。
        if(WaitingForPolicy){PollLearning();return;}
        if(!SelfPlay && (controls.Attachments || (customizing && controls.Pause))) { ToggleLoadout(); return; }
        // 改枪时只更新展示姿势，不推进比赛时间，也不处理移动和射击。
        if(customizing) { weapon.Preview(true); return; }
        if(controls.Restart && !(SelfPlay && Application.isEditor)) { RestartRound(); return; }
        if(Current != State.Running) return;
        // 即使没按 Esc，鼠标意外解锁也会暂停。
        if(controls.Pause || (!SelfPlay && Cursor.lockState != CursorLockMode.Locked))
        {
            Change(State.Paused);
            return;
        }
        // deltaTime 是上一帧到这一帧经过的秒数。60 帧每秒时约为 0.0167 秒。
        Step(controls,Time.deltaTime);
    }

    void Step(ActionInput input,float dt)
    {
        if(SelfPlay) input=Duel.ReadBotA(dt);
        recorder.Observe(body,view,weapon,Duel.Targets,dt,sensitivity);
        actor.Tick(input,dt);
        view.transform.SetPositionAndRotation(actor.Eye,actor.View);
        weapon.Present(input,dt);
        bool hit=Duel.ShowHit();
        if(hit) audioFx.Play(true);
        if(Duel.Enemy>0) Duel.Tick(dt);
        recorder.Tick(dt,body,view.transform,input,weapon,Duel.Hits,hit?0:-1);
        if(Duel.Enemy<=0) Change(State.Won);
        else if(Duel.Health<=0) Change(State.Lost);
    }

    // Unity 绘制界面或处理界面事件时调用，可能一帧多次，所以倒计时放在 Update。
    void OnGUI()
    {
        // 初始化还没结束时没有武器对象，先跳过绘制以免访问空引用。
        if(weapon == null) return;
        if(WaitingForPolicy)
        {
            if(SelfPlay) DrawTraining();
            else GUI.Box(new Rect(Screen.width*.5f-135,Screen.height*.5f-20,270,40),"LEARNING...    /    ESC  MENU");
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
            RangeHud.Draw(weapon,Duel.Confirmed,Duel);
            if(SelfPlay && Application.isEditor)
                GUI.Box(new Rect(12,14,254,48),$"SELF PLAY    /    ROUND {rounds+1}    /    GEN {Generation}\nA   {winsA}    -    {rounds-winsA}   B      /      ESC  PAUSE");
            return;
        }
        // 首页、暂停和结算的显示与按钮行为都在 MainMenu.cs。
        MainMenu.Draw(this);
    }

    void DrawTraining()
    {
        var old=GUI.matrix;
        GameUI.SetOrigin(Screen.width*.5f,Screen.height*.5f,Mathf.Min(1.35f,Screen.width/480f,Screen.height/240f));
        GameUI.Bar(-218,-100,436,200,new Color(.02f,.055f,.08f,.96f));
        GameUI.Bar(-218,-100,436,3,new Color(.27f,1,.84f));
        var font=GameUI.Bold(19,TextAnchor.MiddleCenter);
        string title=rounds>0 ? $"BOT {(Current==State.Won?"A":"B")} WINS     /     A {winsA}  -  {rounds-winsA} B" : "SELF PLAY";
        GUI.Label(new Rect(-210,-83,420,35),title,font);
        GUI.Label(new Rect(-210,-40,420,32),problem??$"GEN {Generation}     /     TRAINING    {waitTime:F1}s",GameUI.Bold(14,TextAnchor.MiddleCenter));
        GUI.Label(new Rect(-210,-8,420,28),"NEXT ROUND STARTS AFTER MODEL CHECK",GameUI.Bold(12,TextAnchor.MiddleCenter));
        if(GUI.Button(new Rect(-154,33,150,38),"STOP   /   ESC")) ResetRound();
#if UNITY_EDITOR
        if(!recordFailed && problem!=null && GUI.Button(new Rect(5,33,150,38),"RETRY SYNC"))
        {
            TrainingBridge.Request();
            WaitForUpdate();
        }
#endif
        GUI.matrix=old;
    }

    // Unity 销毁脚本时释放鼠标并清理运行时创建的资源。
    // 正常退出时优先写结束行。Mark 会关闭文件，后续 OnDestroy 不会重复提交。
    void OnApplicationQuit() => recorder.Mark("exit", true);

    void OnDestroy()
    {
        recorder.Mark("exit", true);
        Application.runInBackground=originalBackground;
        predictor?.Dispose();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        // ?. 表示对象存在才调用，避免初始化未完成时清理出错。
        audioFx?.Dispose();
        Duel?.Dispose();
        range?.Dispose();
    }
}
