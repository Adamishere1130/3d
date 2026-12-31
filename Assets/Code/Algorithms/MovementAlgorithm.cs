// 移动计算。可以从这里开始练习修改算法。输入方向、速度和时间，输出角色这一帧应移动的距离。

using UnityEngine;

// 每名玩家各有一份状态。方向已转到世界坐标，dt 单位为秒。
internal sealed class MovementAlgorithm
{
    // 竖直速度以米每秒计，正数上升，负数下落。放在方法外，下一帧才能记住当前速度。
    float vertical;
    Vector3 planar;

    // 重开时清掉上次跳跃留下的速度。=> 后面是这个短方法要执行的语句。
    public void Reset() { vertical=0; planar=Vector3.zero; }

    // static 方法可直接用类名调用。机动性 90 表示保留 90% 速度，基础 5 米每秒就变为 4.5。
    public static float Speed(float baseSpeed, int mobility)
        => baseSpeed * mobility * .01f;

    // direction 已经指向世界中的行进方向。grounded 表示接地，jump 表示本帧刚按跳跃。
    public Vector3 Displacement(Vector3 direction, float speed, bool sprint,
        bool grounded, bool jump, float dt, bool tactical=false)
    {
        // 落地时才能起跳。没有跳跃就给一点向下的速度，让控制器继续贴地。
        if (grounded) vertical = jump ? 7 : -2;
        // 每秒向下加速 20 米每秒。-= 表示用原值减去右边的数再存回去。
        vertical -= 20 * dt;

        Vector3 desired = direction * speed * (sprint ? 1.6f : 1f);
        if (!tactical) return (desired + Vector3.up * vertical) * dt;
        // 起步约 0.1 秒，急停更快，空中不能瞬间反向。用时间积分减小帧率影响。
        float accel = !grounded ? 12 : desired.sqrMagnitude < .001f ? 68 :
            Vector3.Dot(planar,desired)<0 ? 78 : sprint ? 37 : 50;
        Vector3 previous=planar;
        float ramp=Mathf.Min(dt,(desired-planar).magnitude/accel);
        planar=Vector3.MoveTowards(planar,desired,accel*dt);
        return (previous+planar)*(.5f*ramp) + planar*(dt-ramp) + Vector3.up*(vertical*dt);
    }
}
