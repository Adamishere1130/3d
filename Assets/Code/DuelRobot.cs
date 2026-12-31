using UnityEngine;
using System.Collections.Generic;

// Blender 的 R7 模型按关节分件导出。模型只负责外观，命中和移速仍由 ActorActions 计算。
internal sealed class DuelRobot
{
    public readonly Transform Arena, Root, Head, Muzzle;
    public readonly CharacterController Motor;
    readonly Transform spine, pelvis, torso, rifle, flash, sight, magazine, spare, grip, brake, sideModule, support;
    readonly Transform[] thigh=new Transform[2], shin=new Transform[2], foot=new Transform[2];
    readonly Transform[] arm=new Transform[2], forearm=new Transform[2], hand=new Transform[2];
    readonly WeaponAudio sound;
    float stride, walk, kick, breath;
    bool hideFlash;
    Vector3 gripPoint;
    const string Path = "SentryR7/";

    public DuelRobot(RangeBuilder map,CharacterController player)
    {
        Arena = new GameObject("Duel arena").transform;
        Arena.SetParent(map.Field, false);
        Root = new GameObject("Sentry 07").transform;
        Root.SetParent(Arena,false);
        var dark = map.Paint("182431");
        var trim = map.Paint("FF5719");
        var steel = map.Paint("415360");
        var light = map.Paint("FF982B",2.8f);
        steel.SetFloat("_Metallic",.75f);
        Transform Box(Transform parent, string id, Vector3 p, Vector3 size, Material m)
            => map.Part(parent,id,p,size,m);
        Transform Joint(Transform parent, string id, Vector3 p)
        {
            var t = new GameObject(id).transform;
            t.SetParent(parent,false);
            t.localPosition = p;
            return t;
        }

        // 两块直立防弹板只在单挑时出现。装饰条没有碰撞，板体能挡住双方子弹。
        foreach (int sign in new[]{-1,1})
        {
            var pos = new Vector3(sign*3.65f,1.1f,11.5f);
            map.Part(Arena,"Shield",pos,new(1.65f,2.2f,.34f),steel,true);
            Box(Arena,"Stripe",pos+Vector3.up*.83f,new(1.67f,.11f,.36f),trim);
            Box(Arena,"Foot",pos-Vector3.up*.96f,new(1.75f,.28f,.54f),dark);
        }

        Motor = Root.gameObject.AddComponent<CharacterController>();
        // 使用玩家控制器的尺寸和碰撞参数，不再给机器人设置独立的身体数值。
        Motor.height=player.height;
        Motor.center=player.center;
        Motor.radius=player.radius;
        Motor.skinWidth=player.skinWidth;
        Motor.stepOffset=player.stepOffset;
        Motor.minMoveDistance=player.minMoveDistance;
        Motor.slopeLimit=player.slopeLimit;

        // 每个关节只用一份网格；左右肢体共享网格和同一张金属度图。
        var meshes=new Dictionary<string,Mesh>();
        foreach(var mesh in Resources.LoadAll<Mesh>(Path+"SentryR7")) meshes[mesh.name]=mesh;
        var metal=map.Paint("FFFFFF");
        metal.SetTexture("_BaseMap",Resources.Load<Texture2D>(Path+"R7_Surface"));
        metal.SetTexture("_MetallicGlossMap",Resources.Load<Texture2D>(Path+"R7_Mask"));
        metal.SetFloat("_Metallic",1);
        metal.SetFloat("_Smoothness",1);
        metal.EnableKeyword("_METALLICSPECGLOSSMAP");
        metal.SetTexture("_EmissionMap",Resources.Load<Texture2D>(Path+"R7_Glow"));
        metal.SetColor("_EmissionColor",Color.white*2.8f);
        metal.EnableKeyword("_EMISSION");
        Transform Part(string id,Transform parent,Vector3 local=default)
        {
            var node=Joint(parent,id,local);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=meshes[id];
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterial=metal;
            return node;
        }
        spine=map.Part(Root,"Waist piston",Vector3.zero,Vector3.one,dark,false,PrimitiveType.Cylinder);
        torso=Part("Torso",Root);
        pelvis=Part("Pelvis",Root);
        Head=Part("Helmet",Root);
        rifle=Part("Carbine",Root);
        sight=Part("Sight",rifle,new(0,.142f,.03f));
        magazine=Part("Mag",rifle);
        spare=Part("Mag",Root);
        grip=Part("FrontGrip",rifle);
        brake=Part("Brake",rifle,new(0,.078f,.467f));
        sideModule=Part("RailUnit",rifle);
        hand[1]=Part("Trigger",rifle);
        support=hand[0]=Part("Support",rifle);
        Muzzle=Joint(rifle,"Muzzle",new(0,.078f,.559f));
        // 闪光是沿枪口向外发散的火舌，只在实际击发时显示。
        flash=Joint(Muzzle,"Flash",Vector3.zero);
        var core=map.Paint("FFD782",3);
        map.Part(flash,"Core",new(0,0,.039f),new(.034f,.034f,.09f),core,false,PrimitiveType.Sphere);
        for(int k=0;k<7;k++)
        {
            Quaternion rot=Quaternion.Euler(0,0,k*51.43f)*Quaternion.Euler(k%2==0?43:17,0,0);
            float length=k%3==0?.104f:.076f;
            var streak=map.Part(flash,"Spark",rot*Vector3.forward*(length*.54f),new(.009f,.009f,length),light,false,PrimitiveType.Sphere);
            streak.localRotation=rot;
        }
        var speaker=Muzzle.gameObject.AddComponent<AudioSource>();
        speaker.spatialBlend=1;
        speaker.minDistance=7;
        speaker.pitch=.76f;
        sound=new WeaponAudio(speaker);
        for(int i=0;i<2;i++)
        {
            thigh[i]=Part("Thigh",Root);
            shin[i]=Part("Shin",Root);
            foot[i]=Part("Boot",Root);
            arm[i]=Part("UpperArm",Root);
            forearm[i]=Part("Forearm",Root);
        }
        Arena.gameObject.SetActive(false);
    }

    // 切换附件的形状和支撑手落点。数值只读取当前机器人自己的配装。
    public void ShowKit(Loadout kit)
    {
        hideFlash=kit.Muzzle.suppressFlash;
        sight.gameObject.SetActive(kit.SlotIndex(0)!=0);
        sight.localScale=new(.95f,.95f,kit.Stats.Zoom>1.5f?1.8f:.83f);
        magazine.localScale=new(kit.Stats.Capacity==50?1.65f:1,Mathf.Lerp(.69f,1.19f,kit.Stats.Capacity/50f),1);
        spare.localScale=magazine.localScale;
        gripPoint=new(0,0,kit.SlotIndex(2)==3?.204f:.234f);
        grip.localPosition=gripPoint-Vector3.up*.014f;
        grip.localRotation=Quaternion.Euler(kit.SlotIndex(2)==2?-14:0,0,0);
        grip.localScale=new(1,kit.SlotIndex(2)==1?.8f:1,1);
        sideModule.gameObject.SetActive(kit.HasLight);
        sideModule.localPosition=new(.054f*Mathf.Sign(kit.LightSide),.072f,.302f);
        brake.localScale=hideFlash?new(1.22f,1.22f,1.55f):Vector3.one;
        Muzzle.localPosition=new(0,.078f,.467f+.092f*brake.localScale.z);
    }

    public void PlayShot(float volume) { kick=.1f; flash.Rotate(0,0,137); sound.Play(false,volume); }
    public void Reset() { stride=kick=walk=breath=0; Pose(0,Vector3.zero,0,0,0,0); }
    public void Dispose() => sound.Dispose();

    // 给定肩、腕和两段长度，用余弦定理确定肘部。膝盖采用同样的解法。
    static Vector3 Bend(Vector3 a,Vector3 b,Vector3 pole,float upper,float lower)
    {
        Vector3 axis=(b-a).normalized;
        float d=Mathf.Clamp(Vector3.Distance(a,b),.01f,upper+lower-.001f);
        float along=(upper*upper-lower*lower+d*d)/(2*d);
        var side=Vector3.ProjectOnPlane(pole,axis).normalized;
        return a+axis*along+side*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
    }

    // 网格局部 -Y 沿骨段，+Z 向前。用投影消除关节翻转。
    static void Link(Transform bone,Vector3 a,Vector3 b,Vector3 front)
    {
        Vector3 up=(a-b).normalized;
        bone.localPosition=a;
        bone.localRotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(front,up),up);
    }

    static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

    public void Pose(float pitch, Vector3 lean, float sideways, float dt, float reload,float ads)
    {
        breath+=dt*2.2f;
        stride+=sideways*dt*4.7f;
        walk=Mathf.Lerp(walk,Mathf.Clamp01(Mathf.Abs(sideways)/2.2f),1-Mathf.Exp(-15*dt));
        float recoil=kick*10;
        flash.gameObject.SetActive(!hideFlash && kick>.067f);
        flash.localScale=Vector3.one*recoil;
        kick=Mathf.Max(0,kick-dt);
        float bob=.009f*walk*Mathf.Cos(stride*2)+.003f*Mathf.Sin(breath);
        var center=new Vector3(0,1.39f+bob,0)+lean;
        pelvis.localPosition=new Vector3(lean.x*.56f,.881f+bob,0);
        var low=pelvis.localPosition+Vector3.up*.06f;
        var high=center+Quaternion.Euler(0,0,LookAlgorithm.Roll(lean.x))*Vector3.down*.245f;
        Link(spine,(low+high)*.5f,low,Vector3.forward);
        spine.localScale=new Vector3(.188f,(high-low).magnitude*.5f,.159f);
        torso.localPosition=center;
        torso.localRotation=Quaternion.Euler(pitch*.28f,-9,LookAlgorithm.Roll(lean.x));
        Head.localPosition=new Vector3(.058f*ads,1.725f+bob-.034f*ads,.019f)+lean;
        Head.localRotation=Quaternion.Euler(pitch*.72f,0,LookAlgorithm.Roll(lean.x)-4*ads);
        // 举枪以肩部为轴。右手固定握把，左手在换弹时离开护木，跟随弹匣。
        float tilt=Ease(0,.23f,reload)-Ease(.79f,1,reload);
        float raise=Ease(0,.92f,ads)*(1-tilt);
        float sway=walk*(1-raise);
        var aim=Quaternion.Euler(Mathf.Clamp(pitch,-42,42)+3*(1-raise)+tilt*16-recoil*3,
            sway*1.7f*Mathf.Sin(stride)-tilt*11,LookAlgorithm.Roll(lean.x)+tilt*28);
        rifle.localRotation=aim;
        rifle.localPosition=center+new Vector3(.116f-.054f*raise,.102f*raise-.012f-.037f*tilt,0)
            +aim*new Vector3(0,0,.298f-recoil*.045f);
        // 取下旧弹匣后松手，让它向下落。左手在腰侧抓住另一只弹匣，再向上推入。
        float grab=Ease(.035f,.18f,reload)-Ease(.81f,.975f,reload);
        float pull=Ease(.19f,.33f,reload);
        float drop=Mathf.Clamp01((reload-.33f)/.38f);
        Vector3 seat=new(0,-.002f,.111f);
        magazine.localPosition=seat+new Vector3(-.064f*pull-.22f*drop,-.156f*pull-1.48f*drop*drop,.078f*drop);
        magazine.localRotation=Quaternion.Euler(-63*drop,0,105*drop);
        magazine.gameObject.SetActive(reload<.705f);
        Vector3 pouch=pelvis.localPosition+new Vector3(-.195f,.161f,.142f);
        float bring=Ease(.49f,.711f,reload);
        float insert=Ease(.711f,.8f,reload);
        Vector3 below=seat-Vector3.up*(.166f*(1-insert));
        Vector3 localPouch=rifle.InverseTransformPoint(Root.TransformPoint(pouch));
        Vector3 fresh=Vector3.Lerp(localPouch,below,bring)+Vector3.left*.08f*Mathf.Sin(bring*Mathf.PI);
        spare.position=rifle.TransformPoint(fresh);
        spare.localRotation=Quaternion.Slerp(Quaternion.Euler(0,-15,-12),aim,bring);
        Vector3 released=seat+new Vector3(-.064f*pull,-.156f*pull,0);
        float transfer=Ease(.33f,.49f,reload);
        Vector3 held=Vector3.Lerp(released,fresh,transfer);
        Quaternion handTurn=Quaternion.Slerp(Quaternion.identity,Quaternion.Inverse(aim)*spare.localRotation,transfer);
        support.localPosition=Vector3.Lerp(gripPoint,held+handTurn*new Vector3(-.007f,-.069f,0),grab)
            +new Vector3(-.047f,-.072f,0)*Mathf.Sin(grab*Mathf.PI);
        support.localRotation=Quaternion.Slerp(grip.localRotation,handTurn,grab);
        for(int i=0;i<2;i++)
        {
            float s=i*2-1;
            Vector3 shoulder=center+torso.localRotation*new Vector3(s*.261f,.026f,0);
            Vector3 wrist=Root.InverseTransformPoint(hand[i].TransformPoint(s*.045f,-.025f,-.043f));
            Vector3 elbow=Bend(shoulder,wrist,new Vector3(s*.76f,-1,-.33f),.335f,.33f);
            Link(arm[i],shoulder,elbow,Vector3.forward);
            Link(forearm[i],elbow,wrist,Vector3.up);
            // 两脚交替落地，根节点与物理控制器间有皮肤宽度，脚底向下补偿。
            float phase=stride+i*Mathf.PI;
            float lift=walk*Mathf.Max(0,Mathf.Cos(phase)*Mathf.Sign(sideways));
            Vector3 hip=pelvis.localPosition+new Vector3(s*.125f,0,0);
            Vector3 ankle=new(s*.22f+.102f*walk*Mathf.Sin(phase),.095f-Mathf.Clamp(Root.position.y,0,.09f)+lift*.082f,-s*.112f);
            Vector3 knee=Bend(hip,ankle,new Vector3(s*.22f,0,1),.452f,.451f);
            Link(thigh[i],hip,knee,Vector3.forward);
            Link(shin[i],knee,ankle,Vector3.forward);
            foot[i].localPosition=ankle;
            foot[i].localRotation=Quaternion.Euler(lift*9,s*11,0);
        }
    }
}


