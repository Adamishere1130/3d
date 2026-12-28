// 移动计算。可以从这里开始练习修改算法。输入方向、速度和时间，输出角色这一帧应移动的距离。

using UnityEngine;

// 每名玩家各有一份状态。方向已转到世界坐标，dt 单位为秒。
internal sealed class MovementAlgorithm
{
    // 竖直速度以米每秒计，正数上升，负数下落。放在方法外，下一帧才能记住当前速度。
    float vertical;

    // 重开时清掉上次跳跃留下的速度。=> 后面是这个短方法要执行的语句。
    public void Reset() => vertical = 0;

    // static 方法可直接用类名调用。机动性 90 表示保留 90% 速度，基础 5 米每秒就变为 4.5。
    public static float Speed(float baseSpeed, int mobility)
        => baseSpeed * mobility * .01f;

    // direction 已经指向世界中的行进方向。grounded 表示接地，jump 表示本帧刚按跳跃。
    public Vector3 Displacement(Vector3 direction, float speed, bool sprint,
        bool grounded, bool jump, float dt)
    {
        // 落地时才能起跳。没有跳跃就给一点向下的速度，让控制器继续贴地。
        if (grounded) vertical = jump ? 7 : -2;
        // 每秒向下加速 20 米每秒。-= 表示用原值减去右边的数再存回去。
        vertical -= 20 * dt;

        // 可以在这里加入水平加速度、惯性或空中控制。
        // 方向乘速度得到水平速度。松键后方向为零，因此现在会立即停下。
        Vector3 velocity = direction * speed;
        // 冲刺只把水平速度乘 1.6。加上竖直速度后乘 dt，例如每秒 5 米走 0.02 秒就是 0.1 米。
        return (velocity * (sprint ? 1.6f : 1f) + Vector3.up * vertical) * dt;
    }
}
