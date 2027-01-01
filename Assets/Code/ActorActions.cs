using UnityEngine;

// 每帧的动作指令。玩家键鼠和双方机器人都填写这种对象，不必互相模拟设备。
// Move 使用角色自身坐标，Look 对双方都是鼠标增量。Lean 为 -1 左探、0 回正、1 右探。
internal class ActionInput
{
    public Vector3 Move;
    public Vector2 Look;
    public float Lean;
    public bool Sprint, Crouch, Jump, Aim, Fire, Reload, Light;
}


// 七个区域按角色自己的左右划分。此顺序也用于界面和对局记录，新增区域时保持旧顺序。
internal enum BodyPart { Head, Chest, Pelvis, LeftArm, RightArm, LeftLeg, RightLeg }

internal sealed class BodyHealth
{
    // 平衡参数集中在这里。健康、轻伤、重伤分别是 0、1、2。
    static readonly int[] maximum = {80, 90, 50, 45, 45, 60, 60};
    readonly int[] hp = new int[maximum.Length];
    public int this[BodyPart part] => hp[(int)part];
    public static int Max(BodyPart part) => maximum[(int)part];
    public int Stage(BodyPart part) => this[part]==0 ? 2 : this[part]*2<=Max(part) ? 1 : 0;
    public BodyHealth() => Reset();
    public void Reset() => System.Array.Copy(maximum,hp,hp.Length);

    // 保持训练接口为 0 到 100。头、胸是致命区，其他部位损毁后仍可继续战斗。
    public int Percent
    {
        get
        {
            if(this[BodyPart.Head]==0 || this[BodyPart.Chest]==0) return 0;
            int sum=0,total=0;
            for(int i=0;i<hp.Length;i++){sum+=hp[i];total+=maximum[i];}
            return Mathf.Max(1,Mathf.RoundToInt(100f*sum/total));
        }
    }

    public void Damage(BodyPart part,int amount)
    {
        if(amount<=0 || Percent==0) return;
        int overflow=amount-this[part];
        hp[(int)part]=Mathf.Max(0,-overflow);
        // 已损毁部位继续中弹，溢出伤害的一半传给胸部，防止残肢成为无敌挡板。
        if(overflow>0 && part!=BodyPart.Head && part!=BodyPart.Chest)
            hp[(int)BodyPart.Chest]=Mathf.Max(0,this[BodyPart.Chest]-Mathf.CeilToInt(overflow*.5f));
    }

    int Legs => Stage(BodyPart.LeftLeg)+Stage(BodyPart.RightLeg);
    int Pelvis => Stage(BodyPart.Pelvis);
    public float MoveScale => 1-.13f*Legs-.08f*Pelvis;
    public bool CanSprint => Stage(BodyPart.LeftLeg)<2 && Stage(BodyPart.RightLeg)<2 && Pelvis<2;
    public bool CanJump => CanSprint;
    public float LeanScale => 1-.35f*Pelvis;
    public float ReloadRate => 1/(1+.30f*Stage(BodyPart.LeftArm)+.10f*Stage(BodyPart.RightArm));
    public float AdsRate => 1/(1+.25f*Stage(BodyPart.LeftArm)+.30f*Stage(BodyPart.Head));
    public float RecoilScale => 1+.30f*Stage(BodyPart.RightArm)+.20f*Stage(BodyPart.Chest);

    // 按枚举顺序输出当前血量，便于对照同一时刻双方的伤势。
    public void Append(System.Text.StringBuilder row)
    {
        foreach(int value in hp) row.Append(',').Append(value);
    }
}

// 胸、骨盆各一段，四肢各两段。独立触发器只用于子弹查询，不推挤角色。
internal sealed class BodyZones
{
    readonly CapsuleCollider[] zones=new CapsuleCollider[10];
    public BodyZones(Transform root)
    {
        for(int i=0;i<zones.Length;i++)
        {
            var t=new GameObject(Part(i)+" hitbox").transform;
            t.SetParent(root,false);
            var c=t.gameObject.AddComponent<CapsuleCollider>();
            c.isTrigger=true;
            zones[i]=c;
        }
    }

    static BodyPart Part(int i) => (BodyPart)(i<2 ? i+1 : 3+(i-2)/2);
    public void Enable(bool active)
    {
        foreach(var zone in zones) zone.enabled=active;
    }

    // a、b 是局部坐标中两个球心。胶囊沿 Y 轴延伸，随姿势旋转。
    void Segment(int i,Vector3 a,Vector3 b,float radius)
    {
        var c=zones[i];
        c.transform.SetLocalPositionAndRotation((a+b)*.5f,Quaternion.FromToRotation(Vector3.up,b-a));
        c.radius=radius;
        c.height=(b-a).magnitude+2*radius;
    }

    public void Limb(int side,Vector3 shoulder,Vector3 elbow,Vector3 wrist,Vector3 hip,Vector3 knee,Vector3 ankle)
    {
        int i=2+2*side;
        Segment(i,shoulder,elbow,.091f);
        Segment(i+1,elbow,wrist,.078f);
        Segment(i+4,hip,knee,.113f);
        Segment(i+5,knee,ankle,.096f);
    }

    // 第一人称没有全身骨骼，用站姿代理。第三人称在 Pose 中用实际关节覆盖四肢。
    public float Drop {get;set;}
    public void Pose(Vector3 lean)
    {
        var pelvis=new Vector3(.56f*lean.x,.88f-Drop,0);
        var chest=new Vector3(0,1.39f-Drop,0)+lean;
        Segment(0,Vector3.Lerp(pelvis,chest,.55f),chest,.196f);
        Segment(1,pelvis-Vector3.right*.07f,pelvis+Vector3.right*.07f,.158f);
        for(int i=0;i<2;i++)
        {
            float s=2*i-1;
            Limb(i,chest+new Vector3(.26f*s,.026f,0),chest+new Vector3(.31f*s,-.22f,.17f),
                chest+new Vector3(.12f*s,-.09f,.39f),pelvis+Vector3.right*(s*.125f),
                new Vector3(.16f*s,.48f-Drop*.5f,.06f+Drop*.7f),new Vector3(.20f*s,.09f,-s*.075f));
        }
    }

    // 只接受比最近掩体更近的部位。移动用的大胶囊不参与身体分区。
    public bool Intersect(Ray ray,ref float distance,out BodyPart part)
    {
        part=BodyPart.Chest;
        bool found=false;
        for(int i=0;i<zones.Length;i++)
            if(zones[i].Raycast(ray,out var hit,distance) && hit.distance<distance)
            {
                distance=hit.distance;
                part=Part(i);
                found=true;
            }
        return found;
    }
}

// 一套动作实现，每个角色各创建一个实例。这里不读取键盘，不决定战术，也不负责画模型。
internal sealed class ActorActions
{
    // 共用参数只定义一次。速度和灵敏度使用同一份场景 Inspector 设置。
    public const int BodyDamage=25, HeadDamage=50;
    public const float HipFov=72, SightAligned=.92f;
    readonly CharacterController motor;
    readonly FPSRange settings;
    readonly Vector3 pivot;
    public readonly Loadout Kit;
    public readonly Transform Head;
    public readonly BodyHealth Body = new();
    public readonly BodyZones Zones;
    public ActorActions Opponent;
    public int Health => Body.Percent;
    public BodyPart HitPart { get; private set; }
    readonly float fullHeight;
    readonly Vector3 fullCenter;
    public float Crouch {get;private set;}
    public const float CrouchDrop=.43f;
    Vector3 Pivot => pivot-Vector3.up*Zones.Drop;
    public Vector3 Eye => motor.transform.TransformPoint(Pivot+LeanOffset);

    // 下蹲时保持脚底高度。起身先检查头顶，不把身体挤进低矮掩体。
    void Stance(bool held,float dt)
    {
        float next=Mathf.MoveTowards(Crouch,held?1:0,dt*5);
        if(next==Crouch) return;
        if(next<Crouch)
        {
            Vector3 start=motor.transform.TransformPoint(motor.center)+Vector3.up*(motor.height*.5f-motor.radius);
            int count=Physics.SphereCastNonAlloc(start,motor.radius-.01f,Vector3.up,contacts,
                (Crouch-next)*CrouchDrop+.015f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(!contacts[i].transform.IsChildOf(motor.transform)) return;
        }
        Crouch=next;
        Zones.Drop=Crouch*CrouchDrop;
        motor.height=fullHeight-Zones.Drop;
        motor.center=fullCenter-Vector3.up*(Zones.Drop*.5f);
    }
    public Quaternion View => motor.transform.rotation*Quaternion.Euler(Pitch,0,LookAlgorithm.Roll(LeanOffset.x));
    public float LookGain => Mathf.Lerp(1,Mathf.Clamp(
        Mathf.Tan(Kit.Optics.Active.aimFov*Mathf.Deg2Rad*.5f)/Mathf.Tan(HipFov*Mathf.Deg2Rad*.5f),.22f,.72f),
        Mathf.SmoothStep(0,1,Zoom/SightAligned));
    public float Sensitivity => settings.sensitivity*LookGain;
    public bool ConfirmedHit { get; private set; }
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
        fullHeight=motor.height;
        fullCenter=motor.center;
        this.settings=settings;
        Kit=kit;
        Zones=new BodyZones(motor.transform);
        pivot=settings.view.transform.localPosition;
        Head=new GameObject("Head hitbox").transform;
        Head.SetParent(motor.transform,false);
        Head.gameObject.AddComponent<SphereCollider>().radius=.194f;
    }

    public void EnableHead(bool active)
    {
        Zones.Enable(active);
        Head.gameObject.SetActive(active);
        if(active) Physics.IgnoreCollision(motor,Head.GetComponent<SphereCollider>());
    }

    public void Spawn(Vector3 position, Quaternion facing)
    {
        motor.enabled = false;
        Crouch=Zones.Drop=0;
        motor.height=fullHeight;
        motor.center=fullCenter;
        motor.transform.SetPositionAndRotation(position,facing);
        motor.enabled = true;
        ConfirmedHit=false;
        Body.Reset();
        Zones.Pose(Vector3.zero);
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
        Stance(input.Crouch,dt);
        Turn(input.Look,Sensitivity,dt);
        Move(input,MovementAlgorithm.Speed(settings.speed,stats.Mobility),dt);
        Lean(input.Lean*Body.LeanScale,Pivot,dt);
        if(Opponent!=null) Zones.Pose(LeanOffset);
        Head.localPosition=Pivot+LeanOffset+Vector3.up*.125f;
        Result=FireAndReload(input,stats,new Ray(Eye,View*Vector3.forward),dt,out var target);
        // 双方都只调用 Tick。命中在这一帧结算一次，外层只读结果。
        ConfirmedHit=Result==FireControl.Result.Shot && Opponent!=null && Opponent.TakeHit(target,this);
        return target;
    }

    // Trace 记录最近部位，只有真正开火后才结算伤害。
    bool TakeHit(Transform target,ActorActions attacker)
    {
        if(Health==0 || attacker.Opponent!=this || (target!=motor.transform && target!=Head)) return false;
        attacker.HitHead=target==Head;
        Body.Damage(attacker.HitHead ? BodyPart.Head : attacker.HitPart,attacker.HitHead?HeadDamage:BodyDamage);
        return true;
    }

    // 输入来源只给方向。加速、急停、跳跃、重力和碰撞在这里统一处理。
    public void Move(ActionInput input, float speed, float dt)
    {
        speed *= Body.MoveScale*Mathf.Lerp(1,.54f,Crouch);
        input.Jump &= Crouch==0 && Body.CanJump;
        input.Sprint &= Crouch==0 && Body.CanSprint && input.Move.z>.1f && !input.Aim && !input.Fire && input.Lean==0;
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
        Zoom=Mathf.MoveTowards(Zoom,raise?1:0,dt*(raise?920f*Body.AdsRate:1180f)/Mathf.Max(1,adsMs));
    }

    // 视线和真实子弹都找最近的非自身碰撞体，不能越过掩体命中后面的人。
    public Transform Trace(Ray ray, float range=80)
    {
        int count=Physics.RaycastNonAlloc(ray,contacts,range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        Transform closest=null;
        float distance=range;
        for(int i=0;i<count;i++)
        {
            var hit=contacts[i];
            if(hit.distance>=distance || hit.transform.IsChildOf(motor.transform)) continue;
            if(Opponent!=null && hit.transform==Opponent.motor.transform) continue;
            closest=hit.transform;
            distance=hit.distance;
        }
        if(Opponent!=null && Opponent.Zones.Intersect(ray,ref distance,out var part))
        {
            HitPart=part;
            return Opponent.motor.transform;
        }
        HitPart=Opponent!=null && closest==Opponent.Head ? BodyPart.Head : BodyPart.Chest;
        return closest;
    }

    // 每帧都调用一次，即使没有按键也要推进换弹和冷却。只有实际发射时才检测命中。
    FireControl.Result FireAndReload(ActionInput input, WeaponStats stats, Ray ray,
        float dt, out Transform target)
    {
        target=null;
        HitHead=false;
        var result=Gun.Tick(input.Fire,input.Reload,stats,dt,Body.ReloadRate);
        if(result==FireControl.Result.Shot)
        {
            Physics.SyncTransforms();
            target=Trace(ray);
            float scale=.01f*Body.RecoilScale*Mathf.Lerp(1,.8f,Zoom);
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
