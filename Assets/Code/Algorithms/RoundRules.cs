// 一局的计时与得分。这里决定比赛结果，靶子的显示和声音交给 FPSRange。

internal sealed class RoundRules
{
    // int 表示整数。修改目标分数时菜单和胜利判断都会读取这里的值。
    public const int Goal = 20;
    // 外部可以读取分数和剩余秒数，但只有当前类能通过 private set 修改它们。
    public int Score { get; private set; }
    public float Remaining { get; private set; }
    // hitTimer 是命中提示还要显示几秒。ShowHit 每次读取都会重新判断时间是否大于零。
    public bool ShowHit => hitTimer > 0;
    float hitTimer;

    // 重开时恢复整局时间，清除分数和上一次命中的提示。
    public void Reset(float seconds)
    {
        Score = 0;
        Remaining = seconds;
        hitTimer = 0;
    }

    // 返回 bool 告诉调用者能否继续游戏。暂停期间不调用它，所以时间会冻结。
    public bool Advance(float dt)
    {
        Remaining -= dt;
        // 时间用尽时立即返回 false，调用者会切换到失败界面。
        if (Remaining <= 0) return false;
        hitTimer -= dt;
        return true;
    }

    // enum 给三种命中结果起名字，让调用者不用猜 0、1、2 分别代表什么。
    public enum HitResult { Continue, RestoreTargets, Won }

    // targetCount 是一组里总共有多少个靶子，调用时至少有一个可命中的靶子。
    public HitResult Hit(int targetCount)
    {
        // 命中提示持续 0.16 秒。Score++ 等价于把当前分数加 1。
        hitTimer = .16f;
        Score++;
        // 优先检查胜利，避免最后一枪刚好清空整组却又刷新一组。
        if (Score >= Goal) return HitResult.Won;
        // % 求余数。假如每组 7 个，得分 7、14 时余数为 0，需要恢复所有靶子。
        return Score % targetCount == 0 ? HitResult.RestoreTargets : HitResult.Continue;
    }
}
