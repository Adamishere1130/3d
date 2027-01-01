// 武器的总协调器。FireControl 判断能不能开枪，这里让玩家看到和听到结果，并把命中物体交给 FPSRange。

using UnityEngine;

internal sealed class RangeWeapon
{
    // Capacity 随装备变化。Kit 是当前整套配件，Stats 是这套配件算出的属性。
    // 瞄具移动和准星切换共用对齐阈值，避免两者不同步。
    public const float SightAligned = ActorActions.SightAligned;
    const float HipFov = ActorActions.HipFov;
    public int Capacity => Kit.Stats.Capacity;
    public Loadout Kit { get; }
    readonly ActorActions actor;
    FireControl fire => actor.Gun;
    // 这些只读属性把 fire 里的状态提供给界面，避免在多个脚本各存一份弹药量。
    public int Ammo => fire.Ammo;
    public int Shots => fire.Shots;
    public float Kick => fire.Kick;
    public bool Reloading => fire.Reloading;
    // rig 管手指和弹匣，motion 管步伐晃动，body 提供实际移动速度。
    readonly ReloadRig rig;
    readonly GunSpring spring=new();
    float bounce;
    readonly WeaponMotion motion = new();
    readonly CharacterController body;
    // Aim 在 0 到 1 之间变化，0 表示腰射，1 表示完全开镜。
    public float Aim => zoom;
    // 按镜头视野缩放鼠标角速度，高倍率下保留微调空间。
    public float LookGain => actor.LookGain;
    public AttachmentSystem Optics => Kit.Optics;
    readonly SkinnedMeshRenderer arms;
    readonly Camera view;
    readonly Transform gun, flash;
    readonly WeaponAudio audio;


    // 创建武器对象时保存相机、模型、枪口火光和音源，之后每帧直接使用。
    public RangeWeapon(ActorActions actor, Camera camera, Transform model, Transform muzzle, WeaponAudio sound)
    {
        this.actor=actor;
        view = camera;
        // 从相机向父物体找角色控制器，从枪向子物体找会变形的手臂模型。
        body = camera.GetComponentInParent<CharacterController>();
        gun = model;
        arms = gun.GetComponentInChildren<SkinnedMeshRenderer>();
        // 先创建配件及备用弹匣节点，再让换弹动画绑定这些节点。
        Kit = actor.Kit;
        rig = new ReloadRig(gun,Kit);
        flash = muzzle;
        audio = sound;
    }

    // 重开时按当前弹匣容量装满，清空晃动并恢复 72 度视野。
    public void Reset()
    {
        fire.Reset(Capacity);
        motion.Reset();
        spring.Clear(); bounce=0;
        ResetAim();
        Pose();
    }

    // 进入菜单时暂时阻止开火并立刻隐藏火光，避免暂停时闪光留在画面上。
    public void HoldFire()
    {
        fire.HoldFire();
        flash.gameObject.SetActive(false);
    }

    // 这里只同步第一人称表现，动作与射线都已由 ActorActions.Tick 完成。
    public void Present(ActionInput input, float dt)
    {
        if(input.Light && Kit.HasLight) Kit.ToggleLight();
        var result=actor.Result;
        if(result==FireControl.Result.Reloaded) rig.Commit();
        if(result==FireControl.Result.Shot) audio.Play(false,Kit.Stats.Volume*.01f);
        if(result==FireControl.Result.Shot) spring.Shot(Kit.Stats.Recoil*.01f);
        bounce=spring.Tick(dt);
        motion.Tick(body,dt,input.Look);
        Pose();
    }

    // 改枪预览时隐藏手臂并侧转枪身，方便看配件。关闭时恢复持枪姿势。
    public void Preview(bool show)
    {
        arms.enabled=!show;
        ResetAim();
        // 换上小弹匣时限制剩余量，换上大弹匣不会凭空补充子弹。
        if(!show) { fire.ClampAmmo(Capacity); Pose(); return; }
        HoldFire();
        gun.localPosition=new(.22f,.19f,.66f);
        gun.localRotation=Quaternion.Euler(-5,-62,-8);
        // 根据枪口或侧导轨所在方向调整展示角度，避免枪身挡住正在看的零件。
        if(Kit.Tab==1) gun.localPosition=new(.31f,.20f,.69f);
        if(Kit.Tab==4 && Kit.LightSide>0)
        {
            gun.localRotation=Quaternion.Euler(-4,58,8);
            gun.localPosition=new(.11f,.21f,.74f);
        }
        rig.Pose(0,0);
    }

    // 开局和进入改枪界面时都需要恢复普通视野。
    void ResetAim()
    {
        actor.LowerSight();
        view.fieldOfView = HipFov;
    }

    float zoom => actor.Zoom;
    // 这里只绘制开镜进度，不重复推进开镜时间。
    void Pose()
    {
        float t = Mathf.SmoothStep(0,1,Mathf.Clamp01(zoom/SightAligned));
        float progress = fire.Progress(Kit.Stats.Reload);
        // 两次平滑变化相减，让枪在换弹开头倾斜，中间保持，快结束时回正。
        float tilt = ReloadRig.Blend(progress,0,.2f)-ReloadRig.Blend(progress,.8f,1);
        // Lerp 在两个数之间按比例取值。t 为 0 用腰射视野，为 1 用当前瞄具视野。
        view.fieldOfView = Mathf.Lerp(HipFov,Optics.Active.aimFov,t);
        float recoil=bounce;
        // 先在腰射位置和瞄具对齐位置间插值，再加上换弹抬枪位移和开火后移。
        gun.localPosition = Vector3.Lerp(new(.128f,-.195f,.504f),Kit.SightEye,t)
            + new Vector3(.006f*tilt,.09f*tilt,-recoil*Mathf.Lerp(.036f,.009f,t));
        gun.localRotation = Quaternion.Euler(-recoil*4*(1-t)-tilt*5,-7*(1-t)-tilt*19,-tilt*31);
        // 最后叠加走路晃动并更新手和弹匣，避免上面的基础姿势覆盖这些动作。
        motion.Apply(gun,t,tilt);
        rig.Pose(progress,Kick);
        // tip 决定火光跟随哪个枪口位置，只有刚开枪且配件允许时才显示。
        flash.localPosition=Kit.FlashPoint;
        flash.gameObject.SetActive(Kick>.65f && !Kit.Muzzle.suppressFlash);
    }
}
