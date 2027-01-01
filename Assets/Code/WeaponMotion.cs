// 行走、奔跑、横移和呼吸造成的持枪晃动。只改变模型外观，射线仍由相机决定。

using UnityEngine;

// Visual motion only. The camera and shot ray stay on the player's aim.
internal sealed class WeaponMotion
{
    // stride 和 breath 记录周期走到了哪里，其余变量记录走路、跑步和横移的程度。
    float stride, walk, run, strafe, breath, landing, fallSpeed;
    Vector2 lag;
    // 重开时清空上一局的节奏和强度。
    public void Reset()
    {
        stride=walk=run=strafe=breath=landing=fallSpeed=0;
        lag=Vector2.zero;
    }

    // 根据角色真正走出的速度更新，顶着墙按 W 时不会按全速跑步来晃枪。
    public void Tick(CharacterController body, float dt, Vector2 look)
    {
        // 转身时枪身略晚跟上，落地短暂下沉；两者都不会改变子弹射线。
        var turn=Vector2.ClampMagnitude(look/Mathf.Max(.001f,dt)/1800f,1);
        lag=Vector2.Lerp(lag,turn,1-Mathf.Exp(-19*dt));
        landing*=Mathf.Exp(-14*dt);
        if(body.isGrounded)
        {
            landing=Mathf.Max(landing,Mathf.InverseLerp(3,9,fallSpeed));
            fallSpeed=0;
        }
        else fallSpeed=Mathf.Max(fallSpeed,-body.velocity.y);
        // 转回角色自己的坐标系后，x 是左右速度，z 是前后速度。
        var v = body.transform.InverseTransformDirection(body.velocity);
        // 只计算水平速度。离地时目标强度变成零，让步伐逐渐消失。
        float speed = body.isGrounded ? new Vector2(v.x,v.z).magnitude : 0;
        // Lerp 让旧值逐渐靠近新值。指数公式按实际经过的时间计算每帧要靠近多少。
        float blend = 1-Mathf.Exp(-11*dt);
        walk = Mathf.Lerp(walk,Mathf.Clamp01(speed/4.5f),blend);
        // 速度从 5.2 增加到 7.8 时，跑步效果逐渐从 0 增加到 1。
        run = Mathf.Lerp(run,Mathf.InverseLerp(5.2f,7.8f,speed),blend);
        strafe = Mathf.Lerp(strafe,Mathf.Clamp(v.x/6,-1,1),blend);
        // 累积步伐和呼吸的相位，后面把它们传给正弦函数做出周期运动。
        stride += Mathf.PI*dt*Mathf.Lerp(1.85f,2.95f,run)*Mathf.Clamp01(speed/4);
        breath += dt*1.95f;
    }

    // 在 RangeWeapon 刚算好的基础姿势上叠加偏移，下一帧会重新计算基础姿势。
    public void Apply(Transform gun,float aim,float reload)
    {
        // 完全瞄准时晃动归零，换弹时也减弱晃动，让双手和瞄具更稳。
        float strength=(1-aim)*(1-.87f*reload);
        // Sin 的结果在 -1 到 1 之间往复。上下起伏频率是左右摆动的两倍。
        float step=Mathf.Sin(stride);
        float rise=Mathf.Sin(2*stride-.8f);
        float amount=walk*(1+.8f*run);
        // localPosition 是相对于父物体的位置。+= 表示在原位置上再加一段偏移。
        gun.localPosition += strength * new Vector3(
            GunSpring.Drift(breath)+.002f*Mathf.Sin(breath)+.008f*step*amount-.008f*strafe-.012f*lag.x,
            .0024f*Mathf.Cos(breath*.85f)+.006f*rise*amount-.025f*run-.025f*landing-.009f*lag.y,
            -.005f*Mathf.Cos(2*stride)*amount-.02f*run);
        // 旋转用四元数相乘来叠加，这里把以度为单位的三个角度转换成旋转。
        gun.localRotation *= Quaternion.Euler(strength*new Vector3(
            .75f*amount*Mathf.Cos(2*stride)+6*run+1.2f*lag.y+2*landing,
            .8f*amount*Mathf.Cos(stride)-7*run-1.7f*lag.x,
            -1.35f*amount*step-3*strafe-9*run));
    }
}
