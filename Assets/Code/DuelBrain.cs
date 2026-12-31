using UnityEngine;

// 只产生意图，不直接移动、改弹药、扣血或播放动画。算法只需要知道上一帧的状态。
internal sealed class DuelBrain
{
    readonly System.Random rng=new();
    readonly ActionInput command=new();
    DuelPolicy Plan;
    float travel, destination, brakeTime, routeSign, reaction, pause;
    int burst;
    Vector3 tracked;

    public void Reset(DuelPolicy plan, Vector3 spawnTarget)
    {
        Plan=plan;
        tracked=spawnTarget;
        reaction=.38f;
        pause=1.1f;
        burst=0;
        brakeTime=0;
        routeSign=rng.NextDouble()<.5f+.38f*Plan.profile.bias?-1:1;
        destination=routeSign*2.2f;
        travel=Plan.style==2?.64f:1.35f;
    }

    public void SeekCover(float x, float duration)
    {
        destination=x<0?-3.65f:3.65f;
        travel=duration;
        brakeTime=0;
    }

    // 点射后的停顿是 AI 的选择，武器本身的射速限制由 FireControl 执行。
    public void OnShot()
    {
        if (++burst%Plan.Burst==0) pause=Plan.style==1?.58f:.78f;
    }

    public ActionInput Read(Transform root, Vector3 eye, Vector3 chest, bool visible,
        ActorActions actor, float dt)
    {
        float x=root.position.x;
        pause-=dt;
        travel-=dt;
        if(travel<=0)
        {
            // 在盾牌内外换位。避免一直躲在同一侧。
            routeSign=x>=0?-1:1;
            if(Plan.style==1)
            {
                // 守角时交替探出和收回，偶尔换边，避免一直被预瞄。
                bool tucked=Mathf.Abs(Mathf.Abs(x)-3.65f)<.55f;
                destination=-routeSign*(tucked?2.05f:3.65f);
                if(tucked && rng.NextDouble()<.3) destination=routeSign*2.05f;
                travel=tucked?1.95f:1.15f;
            }
            else if(Plan.style==2)
            {
                // 对长连射玩家缩短折返时间，停步期间仍要遵守开火冷却。
                brakeTime=.12f+(float)rng.NextDouble()*.16f;
                destination=routeSign*2.35f;
                travel=1.23f-.38f*Plan.profile.automatic+(float)rng.NextDouble()*.33f;
            }
            else
            {
                destination=routeSign*(rng.NextDouble()<.45?2.15f:5.7f);
                travel=1.6f+(float)rng.NextDouble()*1.15f;
            }
        }
        brakeTime-=dt;
        // 世界坐标的目的地换成角色自己的左右前后输入，和 WASD 使用相同的单位。
        var desired=new Vector3(destination-x,0,14-root.position.z);
        command.Move=brakeTime>0?Vector3.zero:root.InverseTransformDirection(Vector3.ClampMagnitude(desired*3,1));
        command.Reload=actor.Gun.Ammo==0;
        bool loading=command.Reload || actor.Gun.Reloading;
        if (loading) burst=0;
        // 在防弹板内侧朝空隙探头，不允许隔墙跟踪玩家。
        bool edge=Mathf.Abs(Mathf.Abs(x)-3.65f)<1.25f;
        command.Lean=!loading && edge && Plan.style==1 ? Mathf.Sign(x)*Mathf.Sign(-root.right.x) : 0;
        if (visible) tracked=Vector3.Lerp(tracked,chest,1-Mathf.Exp(-(6+3*Plan.profile.strafe)*dt));
        else reaction=.32f;
        Vector3 aim=root.InverseTransformDirection(tracked-eye);
        float yaw=Mathf.Atan2(aim.x,aim.z)*Mathf.Rad2Deg;
        float pitch=Mathf.Atan2(aim.y,new Vector2(aim.x,aim.z).magnitude)*Mathf.Rad2Deg;
        // 把想转动的角度换成虚拟鼠标增量。执行层与玩家共用同一个灵敏度。
        command.Look=Vector2.ClampMagnitude(new Vector2(yaw,pitch+actor.Pitch),250*dt)
            / Mathf.Max(.0001f,actor.Sensitivity);
        command.Aim=visible && !loading && Mathf.Abs(yaw)<12 && aim.magnitude>8;
        if (visible && !loading) reaction-=dt;
        command.Fire=visible && !loading && pause<=0 && reaction<=0 && Mathf.Abs(yaw)<8;
        return command;
    }
}
