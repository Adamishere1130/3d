// 武器的总协调器。FireControl 判断能不能开枪，这里让玩家看到和听到结果，并把命中物体交给 FPSRange。

using UnityEngine;

internal sealed class RangeWeapon
{
    // Capacity 随装备变化。Kit 是当前整套配件，Stats 是这套配件算出的属性。
    // 瞄具移动和准星切换共用对齐阈值，避免两者不同步。
    public const float SightAligned = .92f;
    const float HipFov = 72;
    public int Capacity => Kit.Stats.Capacity;
    public Loadout Kit { get; }
    readonly FireControl fire = new();
    // event 是事件。这里两个 float 依次传递垂直和水平后坐力强度，订阅位置在 FPSRange.Start。
    public event System.Action<float,float> Fired;
    // 这些只读属性把 fire 里的状态提供给界面，避免在多个脚本各存一份弹药量。
    public int Ammo => fire.Ammo;
    public int Shots => fire.Shots;
    public float Kick => fire.Kick;
    public bool Reloading => fire.Reloading;
    // rig 管手指和弹匣，motion 管步伐晃动，body 提供实际移动速度。
    readonly ReloadRig rig;
    readonly WeaponMotion motion = new();
    readonly CharacterController body;
    // Aim 在 0 到 1 之间变化，0 表示腰射，1 表示完全开镜。
    public float Aim => zoom;
    public AttachmentSystem Optics => Kit.Optics;
    readonly SkinnedMeshRenderer arms;
    readonly Camera view;
    readonly Transform gun, flash;
    readonly WeaponAudio audio;


    // 创建武器对象时保存相机、模型、枪口火光和音源，之后每帧直接使用。
    public RangeWeapon(Camera camera, Transform model, Transform muzzle, WeaponAudio sound)
    {
        view = camera;
        // 从相机向父物体找角色控制器，从枪向子物体找会变形的手臂模型。
        body = camera.GetComponentInParent<CharacterController>();
        gun = model;
        arms = gun.GetComponentInChildren<SkinnedMeshRenderer>();
        // 先创建配件及备用弹匣节点，再让换弹动画绑定这些节点。
        Kit = new Loadout(gun);
        rig = new ReloadRig(gun,Kit);
        flash = muzzle;
        audio = sound;
    }

    // 重开时按当前弹匣容量装满，清空晃动并恢复 72 度视野。
    public void Reset()
    {
        fire.Reset(Capacity);
        motion.Reset();
        ResetAim();
        Pose(false);
    }

    // 进入菜单时暂时阻止开火并立刻隐藏火光，避免暂停时闪光留在画面上。
    public void HoldFire()
    {
        fire.HoldFire();
        flash.gameObject.SetActive(false);
    }

    // 每帧返回射线打中的物体位置组件。没开枪或没打中时返回 null。
    public Transform Tick(PlayerControls input, float dt)
    {
        if(input.Light && Kit.HasLight) Kit.ToggleLight();
        Transform target = null;
        // 把输入、配件数值和帧时间交给开火规则，结果决定下面播放什么效果。
        var result = fire.Tick(input.Fire, input.Reload, Kit.Stats, dt);
        // 换弹完成的那一帧，刚插入的备用弹匣正式变为当前弹匣。
        if (result == FireControl.Result.Reloaded) rig.Commit();
        if (result == FireControl.Result.Shot)
        {
            audio.Play(false,Kit.Stats.Volume*.01f);
            // Viewport 坐标从 0 到 1，两个 0.5 指向屏幕正中。Raycast 沿这条线检测最多 80 米。
            if(Physics.Raycast(view.ViewportPointToRay(new Vector3(.5f,.5f,0)), out var hit, 80))
                target = hit.transform;
            // The shot already left the muzzle. Subsequent rays follow the new aim.
            // 先判定本发命中，再通知后坐力模块。开镜时强度从原来的 100% 平滑降到 80%。
            float scale = .01f * Mathf.Lerp(1f, .8f, zoom);
            // ?.Invoke 表示有订阅者才发送事件。枪本身不需要知道玩家相机怎样旋转。
            Fired?.Invoke(Kit.Stats.Recoil * scale, Kit.Stats.Horizontal * scale);
        }
        // 先更新步伐，再由 Pose 把开镜、换弹、后坐和步伐合成最终姿势。
        motion.Tick(body,dt);
        Pose(input.Aim);
        return target;
    }

    // 改枪预览时隐藏手臂并侧转枪身，方便看配件。关闭时恢复持枪姿势。
    public void Preview(bool show)
    {
        arms.enabled=!show;
        ResetAim();
        // 换上小弹匣时限制剩余量，换上大弹匣不会凭空补充子弹。
        if(!show) { fire.ClampAmmo(Capacity); Pose(false); return; }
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
        zoom = 0;
        view.fieldOfView = HipFov;
    }

    float zoom;
    // 每帧计算枪相对相机的位置和旋转。aim 表示玩家意图，zoom 记录实际开镜进度。
    void Pose(bool aim)
    {
        // MoveTowards 逐步接近目标，AdsMs 越大过渡越慢。换弹时即使按住右键也会退出瞄准。
        zoom = Mathf.MoveTowards(zoom, aim && !Reloading ? 1 : 0, Time.deltaTime * 920f/Kit.Stats.AdsMs);
        // Seat the sight before switching from the hip crosshair to its reticle.
        // 进度到 0.92 时模型已经对齐，此时 RangeHud 会切换到镜内准星。
        float t = Mathf.SmoothStep(0,1,Mathf.Clamp01(zoom/SightAligned));
        float progress = fire.Progress(Kit.Stats.Reload);
        // 两次平滑变化相减，让枪在换弹开头倾斜，中间保持，快结束时回正。
        float tilt = ReloadRig.Blend(progress,0,.2f)-ReloadRig.Blend(progress,.8f,1);
        // Lerp 在两个数之间按比例取值。t 为 0 用腰射视野，为 1 用当前瞄具视野。
        view.fieldOfView = Mathf.Lerp(HipFov,Optics.Active.aimFov,t);
        float recoil=Kick*Kit.Stats.Recoil*.01f;
        // 先在腰射位置和瞄具对齐位置间插值，再加上换弹抬枪位移和开火后移。
        gun.localPosition = Vector3.Lerp(new(.128f,-.195f,.504f),Optics.Active.eye,t)
            + new Vector3(.006f*tilt,.09f*tilt,-recoil*Mathf.Lerp(.036f,.009f,t));
        gun.localRotation = Quaternion.Euler(-recoil*4*(1-t)-tilt*5,-7*(1-t)-tilt*19,-tilt*31);
        // 最后叠加走路晃动并更新手和弹匣，避免上面的基础姿势覆盖这些动作。
        motion.Apply(gun,t,tilt);
        rig.Pose(progress,Kick);
        // tip 决定火光跟随哪个枪口位置，只有刚开枪且配件允许时才显示。
        flash.localPosition=new(0,.055f,Kit.Muzzle.tip);
        flash.gameObject.SetActive(Kick>.65f && !Kit.Muzzle.suppressFlash);
    }
}
