using UnityEngine;

// 每帧的动作指令。键鼠、靶场算法和单挑算法都填写这种对象，不必互相模拟设备。
// Move 使用角色自身坐标，Look 对双方都是鼠标增量。Lean 为 -1 左探、0 回正、1 右探。
internal class ActionInput
{
    public Vector3 Move;
    public Vector2 Look;
    public float Lean;
    public bool Sprint, Jump, Aim, Fire, Reload, Light;
}


// 一套动作实现，每个角色各创建一个实例。这里不读取键盘，不决定战术，也不负责画模型。
internal sealed class ActorActions
{
    // 共用参数只定义一次。速度和灵敏度使用同一份场景 Inspector 设置。
    public const int MaxHealth=100, BodyDamage=25, HeadDamage=50;
    public const float HipFov=72, SightAligned=.92f;
    readonly CharacterController motor;
    readonly FPSRange settings;
    readonly Vector3 pivot;
    public readonly Loadout Kit;
    public readonly Transform Head;
    public int Health { get; private set; }
    public Vector3 Eye => motor.transform.TransformPoint(pivot+LeanOffset);
    public Quaternion View => motor.transform.rotation*Quaternion.Euler(Pitch,0,LookAlgorithm.Roll(LeanOffset.x));
    public float LookGain => Mathf.Lerp(1,Mathf.Clamp(
        Mathf.Tan(Kit.Optics.Active.aimFov*Mathf.Deg2Rad*.5f)/Mathf.Tan(HipFov*Mathf.Deg2Rad*.5f),.22f,.72f),
        Mathf.SmoothStep(0,1,Zoom/SightAligned));
    public float Sensitivity => settings.sensitivity*LookGain;
    public bool HitHead { get; private set; }
    public FireControl.Result Result { get; private set; }
    readonly MovementAlgorithm movement = new();
    readonly RecoilAlgorithm recoil = new();
    readonly RaycastHit[] contacts = new RaycastHit[24];
    public readonly FireControl Gun = new();
    public float Pitch { get; private set; }
    public float Zoom { get; private set; }
    public Vector3 LeanOffset { get; private set; }

    public ActorActions(CharacterController motor,FPSRange settings,Loadout kit)
    {
        this.motor=motor;
        this.settings=settings;
        Kit=kit;
        pivot=settings.view.transform.localPosition;
        Head=new GameObject("Head hitbox").transform;
        Head.SetParent(motor.transform,false);
        Head.gameObject.AddComponent<SphereCollider>().radius=.194f;
    }

    public void EnableHead(bool active)
    {
        Head.gameObject.SetActive(active);
        if(active) Physics.IgnoreCollision(motor,Head.GetComponent<SphereCollider>());
    }

    public void Spawn(Vector3 position, Quaternion facing)
    {
        motor.enabled = false;
        motor.transform.SetPositionAndRotation(position,facing);
        motor.enabled = true;
        Health=MaxHealth;
        Result=FireControl.Result.None;
        HitHead=false;
        Head.localPosition=pivot+Vector3.up*.125f;
        movement.Reset();
        recoil.Reset();
        Pitch = Zoom = 0;
        LeanOffset = Vector3.zero;
    }

    // 唯一的执行入口。调用者只传操作和时间，不能单独指定射速、弹量、速度或射线。
    public Transform Tick(ActionInput input,float dt)
    {
        var stats=Kit.Stats;
        Turn(input.Look,Sensitivity,dt);
        Move(input,MovementAlgorithm.Speed(settings.speed,stats.Mobility),dt);
        Lean(input.Lean,pivot,dt);
        Head.localPosition=pivot+LeanOffset+Vector3.up*.125f;
        Result=FireAndReload(input,stats,new Ray(Eye,View*Vector3.forward),dt,out var target);
        return target;
    }

    // 角色身体和头部共用命中规则。头部与控制器顶部重叠时按接触点高度判断。
    public bool TakeHit(Transform target,ActorActions attacker)
    {
        if(target!=motor.transform && target!=Head) return false;
        attacker.HitHead=target==Head || attacker.contactY>=Head.position.y-.194f;
        Health=Mathf.Max(0,Health-(attacker.HitHead?HeadDamage:BodyDamage));
        return true;
    }

    float contactY;
    // 输入来源只给方向。加速、急停、跳跃、重力和碰撞在这里统一处理。
    public void Move(ActionInput input, float speed, float dt)
    {
        input.Sprint &= input.Move.z>.1f && !input.Aim && !input.Fire && input.Lean==0;
        speed *= Mathf.Lerp(1,.67f,Mathf.SmoothStep(0,1,Zoom/SightAligned));
        if(input.Move.z<0) speed*=.84f;
        if(input.Lean!=0) speed*=.82f;
        Vector3 local=Vector3.ClampMagnitude(new Vector3(input.Move.x,0,input.Move.z),1);
        var direction=motor.transform.TransformDirection(local);
        motor.Move(movement.Displacement(direction,speed,input.Sprint,motor.isGrounded,input.Jump,dt,true));
    }

    public void Turn(Vector2 look, float gain, float dt)
    {
        Vector2 delta=recoil.Tick(look*gain,Pitch,dt);
        motor.transform.Rotate(0,delta.x,0);
        Pitch=LookAlgorithm.Pitch(Pitch,delta.y);
    }

    // 相机和机器人的上半身共享同一探头距离。排除自己的肩甲、头部和碰撞体。
    public void Lean(float side, Vector3 pivot, float dt)
    {
        var offset=LookAlgorithm.LeanOffset(LeanOffset.x,Mathf.Clamp(side,-1,1),dt);
        float distance=offset.magnitude;
        if(distance>.0001f)
        {
            Transform root=motor.transform;
            int count=Physics.SphereCastNonAlloc(root.TransformPoint(pivot),.105f,
                root.TransformDirection(offset.normalized),contacts,distance+.015f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float limit=distance;
            for(int i=0;i<count;i++)
                if(!contacts[i].transform.IsChildOf(root)) limit=Mathf.Min(limit,contacts[i].distance-.015f);
            offset*=Mathf.Clamp01(limit/distance);
        }
        LeanOffset=offset;
    }

    public void LowerSight() => Zoom=0;
    public void Aim(bool held, int adsMs, float dt)
    {
        bool raise=held && !Gun.Reloading;
        Zoom=Mathf.MoveTowards(Zoom,raise?1:0,dt*(raise?920f:1180f)/Mathf.Max(1,adsMs));
    }

    // 视线和真实子弹都找最近的非自身碰撞体，不能越过掩体命中后面的人。
    public Transform Trace(Ray ray, float range=80)
    {
        int count=Physics.RaycastNonAlloc(ray,contacts,range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        Transform closest=null;
        float distance=float.PositiveInfinity;
        for(int i=0;i<count;i++)
        {
            var hit=contacts[i];
            if(hit.distance>=distance || hit.transform.IsChildOf(motor.transform)) continue;
            contactY=hit.point.y;
            closest=hit.transform;
            distance=hit.distance;
        }
        return closest;
    }

    // 每帧都调用一次，即使没有按键也要推进换弹和冷却。只有实际发射时才检测命中。
    FireControl.Result FireAndReload(ActionInput input, WeaponStats stats, Ray ray,
        float dt, out Transform target)
    {
        target=null;
        HitHead=false;
        var result=Gun.Tick(input.Fire,input.Reload,stats,dt);
        if(result==FireControl.Result.Shot)
        {
            Physics.SyncTransforms();
            target=Trace(ray);
            float scale=.01f*Mathf.Lerp(1,.8f,Zoom);
            recoil.Fire(stats.Recoil*scale,stats.Horizontal*scale,Random.Range(-1f,1f),Random.Range(.93f,1.07f));
        }
        Aim(input.Aim,stats.AdsMs,dt);
        return result;
    }

    // 双方调用同一函数，仅修改传入的那一把枪。保存玩家设置需要显式传入 true。
    public static bool Equip(Loadout equipment,int slot,int index,bool save=false)
    {
        if(slot<0 || slot>=equipment.SlotCount || index<0 || index>=equipment.OptionCount(slot)) return false;
        equipment.Install(slot,index,save);
        return true;
    }
}
