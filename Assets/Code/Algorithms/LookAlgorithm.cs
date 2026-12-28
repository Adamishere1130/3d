// 把鼠标和 Q/E 的输入换算成角度与相机位置。这里计算期望值，实际碰墙由 PlayerMovement 处理。

using UnityEngine;

internal static class LookAlgorithm
{
    // Reach 是最大侧移距离，单位为米。PitchLimit 是抬头和低头的极限角度。
    const float Reach = .41f;
    public const float PitchLimit = 85;

    // 鼠标传入的是本帧累计位移。开镜时只使用平常 55% 的灵敏度，便于微调。
    public static Vector2 MouseDelta(Vector2 look, float sensitivity, bool aim)
        => look * sensitivity * (aim ? .55f : 1f);

    // 鼠标往上时减小俯仰角。Clamp 把结果限制在上下各 85 度内，防止翻转。
    public static float Pitch(float pitch, float delta)
        => Mathf.Clamp(pitch - delta, -PitchLimit, PitchLimit);

    // 返回相机局部偏移。实际可用距离由 PlayerMovement 的碰撞检测限制。
    public static Vector3 LeanOffset(float previous, float direction, float dt)
    {
        // MoveTowards 每次最多走指定距离，接近目标时会刚好停住。这里每秒最多侧移 2.45 米。
        float x = Mathf.MoveTowards(previous, direction * Reach, dt * 2.45f);
        // Abs 取绝对值，所以不管向哪边探头，相机都会略微降低。
        return new Vector3(x, -.055f * Mathf.Abs(x) / Reach, 0);
    }

    // x 除以最大距离得到探头比例，完全探出时画面倾斜 12 度。
    public static float Roll(float x) => -12 * x / Reach;
}
