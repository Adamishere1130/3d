// 靶场演示用的规则控制器。只生成本游戏的输入，不移动靶子，也不改分数或弹药。
using System.Collections.Generic;
using UnityEngine;

internal sealed class RangePilot
{
    // 单独保留一份模拟输入，玩家的 Esc 暂停、T 改枪仍由 FPSRange 处理。
    readonly PlayerControls command = new();
    Transform focus;
    public string Decision { get; private set; } = "SEARCH";
    public string KitDecision { get; private set; } = "";
    bool scoped;
    // 0 均衡、1 快速、2 稳健。-1 表示本局由原来的规则选装，不参与策略评分。
    public int Style { get; private set; } = -1;
    public string Learning { get; private set; } = "RULES";

    [System.Serializable]
    sealed class Plan
    {
        public int version = 0, games = 0, style = -1, kit = -1;
        public int[] slots = null;
        public bool exploring = false;
        public string[] processed = null;
    }

    static Plan ReadPlan()
    {
#if UNITY_EDITOR
        try
        {
            string path = System.IO.Path.Combine(Application.dataPath, "Data/Processed/Auto/policy.json");
            if (!System.IO.File.Exists(path)) return null;
            var plan = JsonUtility.FromJson<Plan>(System.IO.File.ReadAllText(path));
            if (plan != null && plan.version == 1 && plan.style >= 0 && plan.style <= 2
                && plan.kit >= 0 && plan.kit <= 2 && plan.slots != null) return plan;
        }
        catch (System.IO.IOException) { }
        catch (System.UnauthorizedAccessException) { }
        catch (System.ArgumentException) { }
#endif
        return null;
    }

    public static bool Processed(string file)
    {
        if (!Application.isEditor || string.IsNullOrEmpty(file)) return true;
        var names = ReadPlan()?.processed;
        return names != null && System.Array.IndexOf(names, file) >= 0;
    }

    // 先检查所有槽位，防止无效推荐造成半套换装。只在新回合开始时执行。
    bool UsePolicy(Loadout kit)
    {
        var plan = ReadPlan();
        if (plan == null || plan.slots.Length != kit.SlotCount) return false;
        for (int i = 0; i < kit.SlotCount; i++)
            if (plan.slots[i] < 0 || plan.slots[i] >= kit.OptionCount(i)) return false;
        int swaps = 0;
        for (int i = 0; i < kit.SlotCount; i++)
        {
            if (kit.SlotIndex(i) == plan.slots[i]) continue;
            kit.Select(i, plan.slots[i], false);
            swaps++;
        }
        Style = plan.style;
        string style = Style == 1 ? "FAST" : Style == 2 ? "STEADY" : "BALANCED";
        Learning = $"N {plan.games}  /  {(plan.exploring ? "TEST" : "BEST")}  /  {style}  /  KIT {plan.kit + 1}";
        KitDecision = (swaps == 0 ? "KEEP KIT" : "SWAP " + swaps)
            + "  /  " + kit.Stats.Zoom.ToString("0.0") + "x  /  " + kit.Stats.Capacity + " RDS";
        return true;
    }

    // 评分单位是游戏内的相对收益。远靶多时提高稳定性权重，时间紧时提高机动与开镜速度权重。
    static float Rate(WeaponStats stats, float precision, float urgency, int expectedShots)
    {
        float desiredZoom = 1 + 2 * precision;
        int reloads = (expectedShots - 1) / Mathf.Max(1, stats.Capacity);
        float control = (100 - stats.Recoil) * .42f + (100 - stats.Horizontal) * .58f;
        float handling = (stats.Mobility - 100) * .8f - (stats.AdsMs - 150) * .18f;
        float cycle = (stats.Rpm - 480) * .018f - reloads * stats.Reload * 8;
        return control * (.25f + precision) + handling * (1.15f - precision + urgency)
            + cycle * (1 + urgency) - Mathf.Abs(stats.Zoom - desiredZoom) * 6;
    }

    // 逐槽试算，每次都以当前已选配件为基础。收益不足一分就保留原件，避免来回换装。
    public void Equip(Loadout kit, List<Transform> targets, Vector3 eye, int goal, float seconds, float misses)
    {
        if (UsePolicy(kit)) return;
        Style = -1;
        Learning = "RULES";
        float far = 0;
        foreach (var target in targets)
            far += Mathf.InverseLerp(10, 21, Vector3.Distance(eye, target.position));
        float precision = Mathf.Clamp01(far / Mathf.Max(1, targets.Count) + misses);
        float urgency = Mathf.Clamp01(1 - seconds / Mathf.Max(1, goal));
        int expected = Mathf.CeilToInt(goal / Mathf.Max(.4f, 1 - misses));
        int changes = 0;
        for (int slot = 0; slot < kit.SlotCount; slot++)
        {
            int chosen = kit.SlotIndex(slot);
            float baseline = Rate(kit.Stats, precision, urgency, expected);
            float best = baseline;
            for (int i = 0; i < kit.OptionCount(slot); i++)
            {
                float score = Rate(kit.PreviewStats(slot, i), precision, urgency, expected);
                if (score <= best) continue;
                best = score;
                chosen = i;
            }
            if (best - baseline < 1) continue;
            kit.Select(slot, chosen, false);
            changes++;
        }
        KitDecision = (changes == 0 ? "KEEP KIT" : "SWAP " + changes)
            + "  /  " + kit.Stats.Zoom.ToString("0.0") + "x  /  " + kit.Stats.Capacity + " RDS";
    }
    // 每局随机生成走位点。独立随机数源不会改变武器原来的后坐力序列。
    readonly System.Random random = new();
    Vector3 waypoint;
    float stable, reaction, nextMove, pause;
    bool left;
    float Between(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

    public void Reset()
    {
        stable = reaction = nextMove = pause = 0;
        left = random.Next(2) == 0;
        scoped = false;
        Decision = "SEARCH";
        command.Reload = false;
        focus = null;
        command.Fire = false;
    }

    // 交替向左右两侧换位，穿插短停。限制活动区域，避免冲过靶子或者卡在掩体后面。
    Vector3 Patrol(Transform body, float dt, bool loading)
    {
        nextMove -= dt;
        pause -= dt;
        if (nextMove <= 0)
        {
            left = !left;
            waypoint = new Vector3((left ? -1 : 1) * Between(1.5f, 4), 0, Between(-3.5f, .6f));
            nextMove = Between(1.4f, 2.5f);
            pause = Between(.1f, .4f);
        }
        if (!loading && pause > 0) return Vector3.zero;
        Vector3 delta = waypoint - body.position;
        delta.y = 0;
        return Vector3.ClampMagnitude(body.InverseTransformDirection(delta), loading ? 1f : Style == 1 ? .95f : Style == 2 ? .5f : .7f);
    }

    // 只选仍在场上的目标。向靶心发射检测射线，确认中间没有墙或其他靶子遮挡。
    static bool Clear(Transform eye, Transform target)
    {
        if (!target || !target.gameObject.activeInHierarchy) return false;
        var offset = target.position - eye.position;
        return Physics.Raycast(eye.position, offset.normalized, out var hit, offset.magnitude,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.transform == target;
    }

    static Transform Choose(Transform eye, List<Transform> targets)
    {
        Transform best = null;
        float alignment = -2;
        foreach (var target in targets)
        {
            if (!Clear(eye, target)) continue;
            float dot = Vector3.Dot(eye.forward, (target.position - eye.position).normalized);
            if (dot <= alignment) continue;
            alignment = dot;
            best = target;
        }
        return best;
    }

    public PlayerControls Read(Transform body, Transform eye, List<Transform> targets,
        RangeWeapon weapon, float sensitivity, float dt, int remaining, float seconds)
    {
        // 每帧先松开上一帧的模拟按键，防止换靶或失去视线后仍然开火。
        command.Fire = command.Aim = command.Reload = command.Sprint = false;
        command.Look = Vector2.zero;
        command.Move = Vector3.zero;
        if (!Clear(eye, focus))
        {
            focus = Choose(eye, targets);
            reaction = Style == 1 ? Between(.07f, .16f) : Style == 2 ? Between(.11f, .25f) : Between(.09f, .22f);
            stable = 0;
            scoped = false;
        }

        var stats = weapon.Kit.Stats;
        // 余弹够打完最后几个目标时不提前换弹。时间不够完成换弹时也先用掉剩余子弹。
        command.Reload = !weapon.Reloading && weapon.Ammo > 0 && weapon.Ammo < remaining
            && weapon.Ammo <= 2 && weapon.Ammo < weapon.Capacity && seconds > stats.Reload + .45f;
        bool loading = weapon.Reloading || command.Reload || weapon.Ammo == 0;
        if (loading || !focus)
        {
            Decision = loading ? "RELOAD" : "REPOSITION";
            command.Sprint = loading;
            command.Move = Patrol(body, dt, loading);
            stable = 0;
            scoped = false;
            return command;
        }

        Vector3 offset = focus.position - eye.position;
        float distance = offset.magnitude;
        var local = eye.InverseTransformDirection(offset);
        var error = new Vector2(Mathf.Atan2(local.x, local.z),
            Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude)) * Mathf.Rad2Deg;
        float angle = error.magnitude;
        bool rush = seconds < remaining * .65f;
        // 近靶优先腰射。转向角度大时先退出瞄具找靶。开镜和退镜门槛不同，避免反复切换。
        // 快速打法多走射，稳健打法更早停步开镜。
        float bias = Style == 1 ? 3 : Style == 2 ? -3 : 0;
        float threshold = 13f + bias + (stats.AdsMs - 150) * .012f + (rush ? 3 : 0);
        if (scoped)
            scoped = distance > threshold - 2 && angle < 24;
        else
            scoped = distance >= threshold && angle < 13 && seconds > stats.AdsMs * .001f + .2f;
        command.Aim = scoped;

        // 远距离精瞄时停稳。近靶允许边走边打，转向新目标时通过换位调整视线。
        bool hold = scoped || (distance > 11 + bias && angle < 5 && !rush);
        if (!hold) command.Move = Patrol(body, dt, false);
        Decision = scoped ? "HOLD + ADS" : hold ? "HOLD + HIP" : "MOVE + HIP";

        reaction -= dt;
        if (reaction > 0) return command;
        float gain = LookAlgorithm.MouseDelta(Vector2.right, sensitivity, scoped).x;
        if (Mathf.Abs(gain) < .00001f) return command;
        command.Look = Vector2.ClampMagnitude(error * (1 - Mathf.Exp(-22 * dt)), 145f * dt) / gain;

        // 目标越远，允许的角度误差越小。使用现有开火、后坐力和命中逻辑。
        float tolerance = Mathf.Clamp(Mathf.Atan2(.38f, distance) * Mathf.Rad2Deg, .6f, 2.2f);
        stable = angle < tolerance ? stable + dt : 0;
        bool ready = scoped ? weapon.Aim >= RangeWeapon.SightAligned : weapon.Aim <= .08f;
        float settle = Style == 1 ? .045f : Style == 2 ? .095f : .065f;
        command.Fire = ready && stable >= settle + (scoped ? .04f : 0);
        return command;
    }
}
