using UnityEngine;

// 只填写玩家也能发出的指令。位置、弹药、后坐力、弹道和伤害全部由 ActorActions 决定。
internal sealed class DuelBrain
{
    readonly System.Random rng=new();
    readonly ActionInput command=new();
    readonly DuelRoute route;
    DuelPolicy plan;
    Vector3 tracked,goal,waypoint,lastPos;
    float side,travel,repath,cover,stop,reaction,rest,lost,jumpDelay,stuck,aimTime;
    Vector2 error;
    int burst,limit;
    float decisionTime;
    bool adsChoice;
    Vector2 pressure;
    readonly PlayerTrack forecast=new();
    float duck,duckDelay;
    bool blindShot;
    public LiveLearning Learning=>forecast.Learning;
    public float PredictedX=>forecast.Dx;
    public float PredictedFire=>forecast.Fire;
    public void Observe(Vector3 pos,Vector3 bot,Vector3 lean,float crouch,bool shot,float dt)
    {
        if(!seen) forecast.Reset();
        forecast.See(plan.prediction,pos,bot,lean,crouch,shot,dt);
    }
    bool seen;
    public ActionInput Input=>command;
    public bool Visible=>seen;
    public int Burst=>burst;
    public DuelBrain(DuelRoute route) { this.route=route; }
    float Random(float min,float max)=>Mathf.Lerp(min,max,(float)rng.NextDouble());

    public void Reset(DuelPolicy policy,Vector3 spawnTarget)
    {
        plan=policy;
        Learning.Begin();
        forecast.Reset();
        duck=duckDelay=0;
        blindShot=command.Crouch=false;
        tracked=spawnTarget;
        side=Random(0,1)<.5f+.3f*plan.profile.bias?-1:1;
        travel=repath=cover=stop=reaction=lost=stuck=aimTime=0;
        rest=.65f;
        jumpDelay=Random(1.4f,3);
        burst=limit=0;
        seen=adsChoice=false;
        decisionTime=0;
        pressure=Vector2.zero;
        command.Move=Vector3.zero;
        command.Look=error=Vector2.zero;
        command.Fire=command.Reload=command.Aim=command.Jump=command.Sprint=false;
        command.Lean=0;
    }

    public void SeekCover(float duration)
    {
        cover=Mathf.Max(cover,duration);
        travel=repath=stop=0;
    }

    // 只在真正射出子弹时计数。短暂停火的频率由历史表现和当前距离共同决定。
    public void OnShot()
    {
        if(!seen) blindShot=true;
        if(++burst<limit) return;
        rest=Random(.15f,.32f)+(plan.style==1?.08f:0);
        burst=limit=0;
    }

    void ChooseGoal(Vector3 pos,Vector3 toward,float distance)
    {
        if(cover>0)
        {
            goal=route.Cover(pos,tracked);
            if((goal-pos).sqrMagnitude>64)
                goal=pos-toward*3+Vector3.Cross(Vector3.up,toward)*side*2;
            travel=cover;
            return;
        }
        if(Random(0,1)<.72f) side=-side;
        var lateral=Vector3.Cross(Vector3.up,toward)*side;
        float ideal=plan.combat==1?6:plan.combat==2?14:10;
        ideal+=plan.style==1?1.5f:0;
        float depth=Mathf.Clamp(distance-ideal+Random(-2,2),-4.2f,5.5f);
        if(!seen) depth=lost>.45f?Mathf.Min(4,distance):1;
        if(distance<3) depth=-3;
        float width=Random(1.6f,plan.style==1?3.2f:5.5f);
        if(lost>1.2f) width=Random(3,6);
        // 从历史及本局收益选择移动偏好，仍交给原网络采样，保留探索和动作概率记录。
        int learned=seen?Learning.Preference:-1;
        if(learned==0 || learned==2) lateral=Vector3.Cross(Vector3.up,toward)*(learned-1);
        if(learned==1 && plan.network==null) width*=.5f;
        // 高层走位决策。路径、墙体约束和移动速度仍由公共控制器处理。
        if(plan.network!=null)
        {
            int prior=depth>2?1:depth< -2?2:side<0?3:4;
            if(learned>=0 && distance>=3 && Mathf.Abs(depth)<3)
                prior=learned==0?3:learned==2?4:0;
            switch(plan.network.Pick(0,prior))
            {
                case 0: depth*=.4f; width*=.4f; break;
                case 1: depth=distance>3?4:-2; break;
                case 2: depth=-3.8f; break;
                case 3: lateral=-Vector3.Cross(Vector3.up,toward); depth*=.35f; break;
                case 4: lateral= Vector3.Cross(Vector3.up,toward); depth*=.35f; break;
            }
        }
        goal=pos+toward*depth+lateral*width;
        travel=Random(.82f,1.65f)*(plan.style==2?.72f:1);
        stop=plan.style==2 && seen?Random(.07f,.19f):0;
    }

    public ActionInput Read(Transform root,Vector3 eye,Vector3 chest,bool visible,ActorActions actor,float dt)
    {
        var pos=root.position;
        rest-=dt;travel-=dt;cover-=dt;stop-=dt;repath-=dt;jumpDelay-=dt;aimTime-=dt;
        // 学到更有利的走位后更新路径，不中断找掩体或换弹。
        if(Learning.Replan && visible && cover<=0 && !actor.Gun.Reloading)
        {
            travel=Mathf.Min(travel,.16f);
            Learning.Replan=false;
        }
        if(visible)
        {
            if(!seen)
            {
                reaction=Random(.17f,.33f);
                blindShot=false;
            }
            if(forecast.Confident && forecast.Fire>.68f) reaction=Mathf.Min(reaction,.12f);
            reaction-=dt;
            lost=0;
            tracked=Vector3.Lerp(tracked,chest,1-Mathf.Exp(-(6+3*plan.profile.strafe)*dt));
        }
        else
        {
            // 只在刚丢失目标时保留短暂的预测，重新看见后从头测速。
            lost+=dt;
            if(lost>.18f) forecast.Reset();
            if(seen) Learning.Interrupt();
            if(seen && cover<=0) travel=0;
            burst=limit=0;
        }
        seen=visible;
        var flat=Vector3.ProjectOnPlane(tracked-pos,Vector3.up);
        float distance=flat.magnitude;
        var toward=distance>.1f?flat/distance:root.forward;
        if(command.Move.sqrMagnitude>.4f && (pos-lastPos).sqrMagnitude<.04f*dt*dt) stuck+=dt;
        else stuck=0;
        lastPos=pos;
        if(stuck>.35f){side=-side;travel=cover=stuck=0;}
        bool anticipate=forecast.Confident && (forecast.Fire>.68f || forecast.ExpectPeek);
        bool prefire=Learning.Trust>.45f && !visible && lost<=.14f && anticipate && !blindShot && reaction<=0;
        Vector3 aim=root.InverseTransformDirection(tracked+forecast.Lead-eye);
        float yaw=Mathf.Atan2(aim.x,aim.z)*Mathf.Rad2Deg;
        float pitch=Mathf.Atan2(aim.y,new Vector2(aim.x,aim.z).magnitude)*Mathf.Rad2Deg+actor.Pitch;
        decisionTime-=dt;
        bool decide=visible && !actor.Gun.Reloading && decisionTime<=0;
        if(decide || (travel<=0 && cover<=0))
            plan.network?.Observe(plan,actor,pos,distance,yaw,pitch,visible,command.Move.x,burst);
        if(travel<=0){ChooseGoal(pos,toward,distance);repath=0;}
        if(repath<=0){waypoint=route.Next(pos,goal);repath=.22f;}
        var step=Vector3.ProjectOnPlane(waypoint-pos,Vector3.up);
        if(step.sqrMagnitude<.09f && cover<=0) travel=0;
        command.Move=stop>0?Vector3.zero:root.InverseTransformDirection(Vector3.ClampMagnitude(step*3,1));
        command.Reload=actor.Gun.Ammo==0 || (!visible && lost>.35f && actor.Gun.Ammo<actor.Kit.Stats.Capacity*.33f);
        bool loading=actor.Gun.Reloading||command.Reload;
        if(loading) burst=limit=0;

        // 用小幅、连续的瞄准误差和有限转速模拟跟枪，避免每帧直接锁定头部。
        if(aimTime<=0)
        {
            error=new Vector2(Random(-1,1),Random(-.6f,.6f));
            aimTime=Random(.12f,.26f);
        }
        bool preferAds=distance>(actor.Kit.Stats.Zoom>3?10:6);
        if(!visible || loading){pressure=Vector2.zero;decisionTime=0;adsChoice=false;}
        else if(decide && plan.network!=null)
        {
            decisionTime=.24f;
            adsChoice=plan.network.Pick(1,preferAds?1:0)==1;
            // 策略选择虚拟鼠标的下压速度与横向修正。既不取消后坐力，也不修改子弹方向。
            float down=plan.network.Pick(2,1)*3.6f;
            float across=(plan.network.Pick(3,1)-1)*2.8f;
            pressure=new Vector2(across,-down);
        }
        var delta=new Vector2(yaw,pitch)+error*(actor.Zoom>.8f?.65f:1.15f);
        if(lost>1.4f) delta.x+=Mathf.Sin(lost*2.3f)*32;
        if(lost>2.8f) delta.x=9; // 长时间丢失目标后环视，避免一直背对玩家。
        command.Look=Vector2.ClampMagnitude(delta*(1-Mathf.Exp(-13*dt)),230*dt)/Mathf.Max(.0001f,actor.Sensitivity);
        if(visible && !loading && (actor.Gun.Kick>0 || burst>0))
            command.Look+=pressure*dt/Mathf.Max(.0001f,actor.Sensitivity);
        bool edge=Mathf.Abs(Mathf.Abs(pos.x)-3.65f)<1.25f && Mathf.Abs(pos.z-11.5f)<2.4f;
        // 预测到对手即将射击时短蹲或探头。设冷却，防止每帧反复起立。
        duck-=dt;
        duckDelay-=dt;
        if(visible && anticipate && !edge && duckDelay<=0 && actor.Body.CanJump && distance>5)
        {
            duck=Random(.42f,.76f);
            duckDelay=Random(1.9f,3.1f);
        }
        command.Crouch=duck>0;
        command.Lean=!loading && edge && (anticipate || cover>0 || plan.style==1)?-Mathf.Sign(pos.x)*Mathf.Sign(root.right.x):0;
        // 先查询共用身体能力，避免因无法执行的冲刺而放弃开火。
        bool rush=!anticipate && !command.Crouch && actor.Body.CanSprint && step.magnitude>3 && command.Move.z>.25f && (!visible || loading || (distance>14 && rest>.3f));
        command.Sprint=rush;
        command.Jump=!command.Crouch && actor.Body.CanJump && jumpDelay<=0 && !loading && !edge && command.Move.sqrMagnitude>.7f &&
            (rush || (visible && distance<8 && plan.style==2));
        if(command.Jump) jumpDelay=Random(3.2f,6.2f);
        command.Aim=(visible || prefire) && !loading && !rush && Mathf.Abs(yaw)<14 && (prefire || (plan.network==null?preferAds:adsChoice));
        float cone=Mathf.Clamp(55/Mathf.Max(distance,1),3,10);
        command.Fire=(visible || prefire) && !rush && !loading && rest<=0 && reaction<=0 &&
            Mathf.Abs(yaw)<cone && Mathf.Abs(pitch)<cone+2;
        if(command.Fire && limit==0)
        {
            // 近距离可持续按住扳机，远处缩短连发，避免后坐力失控。
            int extra=plan.combat==1?3:plan.combat==2?-1:0;
            limit=distance<7?actor.Gun.Ammo:Mathf.Max(3,rng.Next(5,9)+extra-(distance>15?2:0));
        }
        return command;
    }
}

