// 靶场只控制飞行路线和连中展示。所有胜负、分数和计时仍由 RoundRules 负责。
using System.Collections.Generic;
using UnityEngine;

internal sealed class DroneDrill
{
    readonly List<Transform> targets;
    readonly Vector3[] home;
    readonly System.Random random = new();
    float time, phase, dodge, cooldown;
    int wave;
    public int Chain { get; private set; }
    public int Best { get; private set; }
    public string Label => wave == 0 ? "01   TRACK" : wave == 1 ? "02   POP-UP" : "03   EVADE";

    public DroneDrill(List<Transform> targets, CharacterController player)
    {
        this.targets = targets;
        home = new Vector3[targets.Count];
        for (int i = 0; i < targets.Count; i++)
        {
            home[i] = targets[i].position;
            // 飞过玩家时不推挤角色。射击和机器人的视线仍能检测到球体。
            Physics.IgnoreCollision(player, targets[i].GetComponent<Collider>());
        }
    }

    public void BeginWave(int score)
    {
        wave = Mathf.Min(2, score / targets.Count);
        if (score == 0) Chain = Best = 0;
        time = dodge = cooldown = 0;
        // 随机起始相位使用独立随机数，不改变后坐力序列。
        phase = (float)random.NextDouble() * 2 * Mathf.PI;
        foreach (var target in targets) target.gameObject.SetActive(true);
        Tick(0);
    }

    public void Shot(bool hit)
    {
        Chain = hit ? Chain + 1 : 0;
        Best = Mathf.Max(Best, Chain);
        // 最后一组听到枪声后短暂变向。冷却保证连射也有稳定的跟枪窗口。
        if (wave != 2 || cooldown > 0) return;
        dodge = .68f;
        cooldown = 1.35f;
    }

    // 只在比赛推进时更新，暂停、改枪和结算时保持原位。
    public void Tick(float dt)
    {
        time += dt;
        cooldown -= dt;
        dodge = Mathf.Max(0, dodge - dt);
        for (int i = 0; i < targets.Count; i++)
        {
            if (!targets[i].gameObject.activeSelf) continue;
            Vector3 p = home[i];
            float angle = phase + i * 2.4f + time * (1.05f + .12f * (i % 3));
            if (wave == 1 && i >= 1 && i <= 4)
            {
                // 左右各两座已有掩体，球体放在掩体后方，升降错开。
                // 最低点仍高于地面，露出的部分始终可以被命中。
                float side = i % 2 == 1 ? -1 : 1;
                float lift = Mathf.Clamp01(.72f + 1.1f * Mathf.Sin(phase + time * 2.1f + i * Mathf.PI / 2));
                p = new Vector3(side * (i <= 2 ? 4 : 8), Mathf.SmoothStep(.74f, 2.65f, lift), i <= 2 ? 11 : 18.2f);
            }
            else if (wave == 2)
            {
                // 用平滑的往返曲线偏移，闪避结束时自然回到原路线。
                float pulse = Mathf.Sin(Mathf.PI * dodge / .68f);
                float direction = i % 2 == 0 ? 1 : -1;
                p.x += .75f * Mathf.Sin(angle * 1.35f) + direction * .48f * pulse * pulse;
                p.y += .45f * Mathf.Cos(angle * 1.8f) + .3f * pulse * pulse;
                p.z += .24f * Mathf.Sin(angle);
            }
            else
            {
                // 第一组练横向跟枪，第二组保留三个巡航目标供玩家切换。
                p.x += 1.05f * Mathf.Sin(angle);
                p.y += .18f * Mathf.Cos(angle);
            }
            targets[i].position = p;
        }
        // 这一帧马上就要做射线检测，避免显示位置和碰撞体差一帧。
        Physics.SyncTransforms();
    }
}

