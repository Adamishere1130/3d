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
    RangeBuilder range;
    PlayerMovement movement;
    RangeWeapon weapon;
    WeaponAudio audioFx;

    // Unity 在第一次 Update 前调用 Start。void 表示方法完成后不返回数值。
    void Start()
    {
        // 先生成场地和枪，后面的武器对象才有模型可以控制。
        range = new RangeBuilder();
        range.Build(view);
        // GetComponent 从脚本所在的物体上找组件，view.transform 则记录相机的位置和旋转。
        movement = new PlayerMovement(GetComponent<CharacterController>(),view.transform);
        audioFx = new WeaponAudio(gameObject.AddComponent<AudioSource>());
        weapon = new RangeWeapon(view,range.Gun,range.Flash,audioFx);
        // += 在这里表示订阅事件。每开一枪，武器就会通知后坐力模块。
        weapon.Fired += movement.ApplyRecoil;
        ResetRound();
    }

    // 启动和返回首页共用同一入口，点开始或按回车才进入 Running。
    public void ResetRound() => PrepareRound(State.Menu);
    public void BeginRound() => PrepareRound(State.Running);

    // 暂停后只恢复游戏状态，不能重新装弹或重置分数。
    internal void ResumeRound() => Change(State.Running);

    void PrepareRound(State next)
    {
        movement.Reset();
        weapon.Reset();
        round.Reset(roundSeconds);
        RestoreTargets();
        Change(next);
    }

    // foreach 依次取出列表中的每一个靶子。SetActive(true) 让被击中的靶子重新出现。
    void RestoreTargets()
    {
        foreach(var target in range.targets) target.gameObject.SetActive(true);
    }

    // 把状态和鼠标操作放在一起，避免菜单弹出后鼠标仍被锁在屏幕中央。
    void Change(State next)
    {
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
        if(controls.Attachments || (customizing && controls.Pause)) { ToggleLoadout(); return; }
        // 改枪时只更新展示姿势，不推进比赛时间，也不处理移动和射击。
        if(customizing) { weapon.Preview(true); return; }
        if(controls.Restart) { BeginRound(); return; }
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

    // Step 由上面的 Update 主动调用。把 dt 作为参数传进来，也方便测试固定步长。
    void Step(PlayerControls input, float dt)
    {
        // 先检查时间，所以倒计时结束这一帧不再接受射击。
        if (!round.Advance(dt)) { Change(State.Lost); return; }
        // 先根据配件修正速度并移动，再从新的视角判断有没有打中。
        movement.Tick(input, MovementAlgorithm.Speed(speed, weapon.Kit.Stats.Mobility),sensitivity,dt);
        var target = weapon.Tick(input,dt);
        // 没打到东西或只打到墙就退出。Contains 用来确认命中的对象在靶子列表里。
        if(!target || !range.targets.Contains(target)) return;
        // 隐藏代替销毁，这样下一组能直接复用同一批靶子。
        target.gameObject.SetActive(false);
        audioFx.Play(true);
        // switch 按命中结果选择分支。普通命中不需要额外操作，达到目标则结束游戏。
        switch (round.Hit(range.targets.Count))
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
        if(customizing)
        {
            if(weapon.Kit.Draw()) ToggleLoadout();
            return;
        }
        // 游戏中只画准星、得分等信息。其他状态会继续往下画菜单。
        if(Current == State.Running)
        {
            RangeHud.Draw(Score,Goal,round.Remaining,weapon,round.ShowHit);
            return;
        }
        // 首页、暂停和结算的显示与按钮行为都在 MainMenu.cs。
        MainMenu.Draw(this, weapon.Shots);
    }

    // Unity 销毁脚本时释放鼠标并清理运行时创建的资源。
    void OnDestroy()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        // ?. 表示对象存在才调用，避免初始化未完成时清理出错。
        audioFx?.Dispose();
        range?.Dispose();
    }
}
