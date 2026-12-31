// 计算鼠标和开枪共同造成的视角变化。Fire 每发调用一次，Tick 每帧调用一次。

using UnityEngine;

// Angular offsets in degrees, positive right and up. Applied before the next shot.
internal sealed class RecoilAlgorithm
{
    // 停火 0.16 秒后开始回正。间隔至少 0.30 秒再射击，会按新一轮连射处理。
    const float RecoveryDelay = .16f;
    const float BurstGap = .30f;
    // pending 是还没施加到视角的偏移，recoverable 是允许自动回正的部分，单位都是度。
    Vector2 pending, recoverable;
    // elapsed 是距离上一发的秒数，lateral 是横向漂移，heightAboveStart 记录相对起点的高度角变化。
    float elapsed, lateral, heightAboveStart;
    int burst;

    // 清除累计状态。连续赋值让同一行里的几个变量都恢复为零。
    public void Reset()
    {
        pending = recoverable = Vector2.zero;
        elapsed = lateral = heightAboveStart = 0;
        burst = 0;
    }

    // 两个 Strength 来自配件和开镜状态修正，两个 Sample 是 PlayerMovement.ApplyRecoil 给本发的随机样本。
    public void Fire(float verticalStrength, float horizontalStrength,
        float lateralSample, float riseSample)
    {
        // 停顿足够长就重新计数，并保留上一轮还可以回正的高度。
        if (elapsed >= BurstGap)
        {
            burst = 0;
            lateral = 0;
            heightAboveStart = recoverable.y;
        }
        elapsed = 0;
        // Min 把计数封顶在 6。SmoothStep 让连射强度从低到高平滑过渡，之后不再无限增大。
        float buildup = Mathf.SmoothStep(0, 1, Mathf.Min(burst, 6) / 6f);
        burst++;
        // Short sequences drift together, but never repeat a fixed spray pattern.
        // 保留上次横向漂移的 46%，再加入本次样本的 54%，使相邻两发的偏移有一定关联。
        lateral = .58f * lateral + .42f * lateralSample;
        float yaw = lateral * Mathf.Lerp(.16f, .64f, buildup);
        float rise = Mathf.Lerp(.55f, 1.08f, buildup) * riseSample;
        // x 对应水平角度，y 对应上跳角度。先累积到 pending，后面分多帧应用。
        pending += new Vector2(yaw * horizontalStrength, rise * verticalStrength);
    }

    // 两数相乘小于零说明方向相反。玩家已经用鼠标抵消的部分，自动回正就不再重复抵消。
    static float Cancel(float offset, float mouse)
    {
        return offset * mouse < 0 ? Mathf.MoveTowards(offset, 0, Mathf.Abs(mouse)) : offset;
    }

    // 输入是鼠标角度变化、当前俯仰角和帧时间。返回合成后的角度变化。
    public Vector2 Tick(Vector2 mouse, float pitch, float dt)
    {
        // 如果本帧刚好跨过回正延迟，只计算超过延迟的那部分时间。
        float recoveryTime = Mathf.Clamp(elapsed + dt - RecoveryDelay, 0, dt);
        elapsed += dt;
        // Integrate the same impulse at different render rates.
        // Exp 是指数函数。每帧只取剩余偏移的一部分，帧间隔越长，取走的比例越大。
        Vector2 kick = pending * (1 - Mathf.Exp(-45f * dt));
        pending -= kick;
        // Do not accrue invisible recoil beyond the vertical camera stop.
        // 镜头已经接近仰角极限时，不能把看不见的上跳也记成以后需要回正的量。
        kick.y = Mathf.Min(kick.y, Mathf.Max(0, pitch + LookAlgorithm.PitchLimit - mouse.y));
        // An early pull can compensate later rounds of this same burst.
        // Never let automatic recovery cross the burst's starting elevation.
        // 记录鼠标和上跳共同造成的角度变化，让主动压枪也算进回正的边界。
        heightAboveStart += Mathf.Clamp(mouse.y + kick.y, pitch - LookAlgorithm.PitchLimit, pitch + LookAlgorithm.PitchLimit);
        recoverable += kick;
        // 水平最多自动修正左右各 1.6 度，向下回正最多按 3.2 度累计。
        recoverable.x = Mathf.Clamp(Cancel(recoverable.x, mouse.x), -1.6f, 1.6f);
        recoverable.y = Mathf.Min(Cancel(recoverable.y, mouse.y), 3.2f);
        // settle 是本帧要扣回的角度。用较慢的指数变化，让回正比枪口上跳更缓和。
        Vector2 settle = recoverable * (1 - Mathf.Exp(-11f * recoveryTime));
        // 限制向下回正的幅度，避免玩家压枪后镜头又自动越过起始高度。
        settle.y = Mathf.Min(settle.y, Mathf.Max(0, heightAboveStart));
        heightAboveStart -= settle.y;
        recoverable -= settle;
        if (heightAboveStart <= 0 && recoveryTime > 0) recoverable.y = 0;
        // 最终变化量等于鼠标输入加本帧上跳，再减去本帧回正。
        return mouse + kick - settle;
    }
}
