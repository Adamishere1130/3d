// 开火与换弹规则。每次 Tick 只返回一个结果，RangeWeapon 再根据结果播放声音和动画。

using UnityEngine;

// 只处理弹药和时间。动画、音效和命中检测由 RangeWeapon 根据结果执行。
internal sealed class FireControl
{
    // enum 是一组选项。None 表示没有新事件，Shot 表示射出一发，Reloaded 表示刚完成换弹。
    public enum Result { None, Shot, Reloaded }
    // Ammo 是弹匣剩余量，Shots 是本局已经射出的总数。外部只能读，不能直接改。
    public int Ammo { get; private set; }
    public int Shots { get; private set; }
    // Kick 是表现用的短暂强度。真正改变瞄准方向的是 RecoilAlgorithm。
    public float Kick { get; private set; }
    public bool Reloading => reload > 0;
    // reload 记录距离装填结束的秒数，cooldown 记录距离允许下一发的秒数。
    float reload, cooldown;
    // 这个开关防止点击菜单按钮的同一次长按在回到游戏后触发射击。
    bool waitForRelease;

    // 重开时装满当前弹匣，并清空计时、射击计数和视觉后坐。
    public void Reset(int capacity)
    {
        Ammo = capacity;
        Shots = 0;
        reload = cooldown = Kick = 0;
        waitForRelease = false;
    }

    // HoldFire 只阻止射击，直到玩家松开按键。ClampAmmo 保证余弹不超过新容量。
    public void HoldFire() => waitForRelease = true;
    public void ClampAmmo(int capacity) => Ammo = Mathf.Min(Ammo, capacity);
    // 进度等于 1 减剩余时间占比。例如总共 2 秒还剩 0.5 秒时进度是 0.75。
    public float Progress(float duration) => Reloading ? 1 - reload / duration : 0;

    // 每帧按顺序检查扳机、冷却、换弹和射击。return 会结束本帧判断，避免同时发生两个动作。
    public Result Tick(bool fire, bool manualReload, WeaponStats stats, float dt, float reloadRate=1)
    {
        // !fire 表示已经松开鼠标。只有按下且没有被菜单锁住时 trigger 才成立。
        if (!fire) waitForRelease = false;
        bool trigger = fire && !waitForRelease;
        // 连射时保留跨帧的时间差，避免射速随帧率变化。
        // 持续射击时允许冷却短暂变负，把本帧多走的时间算进下一发。松手后不积攒时间。
        cooldown = cooldown > 0 && trigger && !Reloading && Ammo > 0
            ? cooldown - dt : Mathf.Max(0, cooldown - dt);
        // Kick 从 1 逐渐回到 0，Max 防止变成负数。
        Kick = Mathf.Max(0, Kick - dt * 9);
        if (Reloading)
        {
            // 先扣掉本帧经过的时间。仍在换弹就提前返回，否则装满并发出一次完成通知。
            // 伤势只改变装填进度，射速和冷却仍按真实时间推进。
            reload -= dt*reloadRate;
            if (Reloading) return Result.None;
            Ammo = stats.Capacity;
            return Result.Reloaded;
        }
        // 空仓会自动装填。手动换弹还要检查弹匣没有装满。
        if (Ammo == 0 || (manualReload && Ammo < stats.Capacity))
        {
            reload = stats.Reload;
            return Result.None;
        }
        // 没扣扳机或冷却没结束就跳过下面的扣弹操作。
        if (!trigger || cooldown > 0) return Result.None;
        // -- 是减一，++ 是加一。真正射击时余弹少一发，本局射击次数多一次。
        Ammo--;
        Shots++;
        // 一分钟有 60 秒，480 发每分钟对应每发间隔 60 / 480 = 0.125 秒。
        cooldown = Mathf.Max(0, 60f / stats.Rpm + cooldown);
        Kick = 1;
        return Result.Shot;
    }
}
