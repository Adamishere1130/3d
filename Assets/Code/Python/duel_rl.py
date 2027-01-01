"""单挑专用的多头策略梯度。Unity 负责采样，Python 只在完整对局结束后更新。"""
import csv
import json
import math
from pathlib import Path
from checkpoint_io import save
from robot_memory import injuries, PARTS, examples

# 顺序与 DuelNetwork 中的取样头一致。枪和五个槽使用实际目录。
INPUT, HIDDEN = 20, 32
BASE = [5, 2, 3, 3]  # 走位、开镜、上下压枪、左右修正


def layout(catalog):
    return [catalog["weapons"]] + [
        [p["id"] for p in catalog["parts"] if p["slot"] == slot] for slot in catalog["slots"]]


def trajectory(path, sizes, bot_a=False):
    """读回当时抽到的动作和概率。每条决策只记录一次，暂停和补录行不重复给奖励。"""
    # 自战 A 使用第一人称列，B 沿用原机器人列。每方只得到自己的净伤害和胜负奖励。
    steps,gen=("bot_a_steps","bot_a_generation") if bot_a else ("rl_steps","rl_generation")
    previous={}
    frames, version = [], None
    hp = enemy = 100
    shots = 0
    with path.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            if not all(k in row for k in (steps,gen,"player_hp","sentry_hp","sentry_shots")):
                return []
            now = float(row["time_s"])
            if version is None:
                version = int(row[gen])
            if int(row[gen]) != version:
                raise ValueError("局中模型版本改变")
            h, e, s = (int(row[k]) for k in ("player_hp", "sentry_hp", "sentry_shots"))
            if bot_a:
                h,e,s=e,h,int(row["shots"])
            reward = (hp-h - (enemy-e))*.01 - .009*(s-shots)
            hp, enemy, shots = h, e, s
            decisions = []
            for item in filter(None, row[steps].split("|")):
                values = item.split(":")
                head, action, prior = map(int, values[:3])
                prob, *state = map(float, values[3:])
                if not (0 <= head < len(sizes) and 0 <= action < sizes[head] and
                        0 <= prior < sizes[head] and 0 < prob <= 1.00001 and
                        len(state) == INPUT and all(math.isfinite(x) for x in state)):
                    raise ValueError("动作或状态不符合当前模型")
                # 装备在开局选定，没有受伤。其余决策使用玩家开枪后、机器人行动时的自身血量。
                state += injuries(previous if bot_a else row, "player" if bot_a else "sentry") if head<4 else [0.]*len(PARTS)
                decisions.append((head, action, prior, prob, state))
            previous=row
            frames.append((now, reward, decisions))
    if not frames or row["event"] not in ("won","lost"):
        return []
    # 胜负从机器人的角度计分，按实际秒数折扣，帧率变化不改变折扣速度。
    terminal = 1. if row["event"] == ("won" if bot_a else "lost") else -1.
    ret, t = terminal, frames[-1][0]
    result = []
    for now, reward, decisions in reversed(frames):
        ret = reward + ret * math.exp(-.65 * max(0, t-now))
        for d in decisions:
            # 配装动作的影响贯穿整局，单独使用终局回报。
            value = terminal + (enemy-hp)*.005 if d[0] >= 4 else ret
            result.append((*d, value))
        t = now
    return result


def update(folder, games, catalog, checkpoint, memory=None, accepted=None):
    import torch
    from torch import nn
    torch.set_num_threads(1)
    groups = layout(catalog)
    sizes = BASE + list(map(len, groups))
    if len(sizes)!=10 or min(sizes)<1:
        raise ValueError("枪型或配件目录为空")
    torch.manual_seed(73)
    net = nn.Sequential(nn.Linear(INPUT, HIDDEN), nn.Tanh(), nn.Linear(HIDDEN, sum(sizes)))
    # 初始输出接近零，以旧打法的偏好加探索开始。保留旧模型和训练清单，重复同步不重复奖励。
    with torch.no_grad():
        net[2].weight.mul_(.05)
        net[2].bias.zero_()
    # 在原第一层旁边加一个零初始化的伤势矩阵，无需重建、丢弃旧模型。
    injury = nn.Parameter(torch.zeros(HIDDEN,len(PARTS)))
    params = list(net.parameters())+[injury]
    def forward(x):
        hidden = net[0](x[..., :INPUT])+nn.functional.linear(x[..., INPUT:],injury)
        return net[2](net[1](hidden))

    replay = {}
    demonstrated = {}
    done, generation = set(), 0
    ids = [item for group in groups for item in group]
    if checkpoint.exists():
        saved = json.loads(checkpoint.read_text(encoding="utf-8"))
        demonstrated = saved.get("demonstrated", {})
        done = set(saved["done"])
        old = saved["model"]
        generation = old["generation"]
        replay = saved.get("replay", {})
        if "injuryWeights" in old:
            with torch.no_grad():
                injury.copy_(torch.tensor(old["injuryWeights"]).reshape_as(injury))
        if old["ids"] == ids and old["sizes"] == sizes:
            with torch.no_grad():
                for key, tensor in zip(("w1","b1","w2","b2"),net.parameters()):
                    tensor.copy_(torch.tensor(old[key]).reshape_as(tensor))
        else:
            # 目录扩充或重排时按资源 ID 迁移对应行，新项从初始值开始。
            if old["sizes"][:4]!=BASE:
                raise ValueError("不兼容的动作头")
            with torch.no_grad():
                net[0].weight.copy_(torch.tensor(old["w1"]).reshape_as(net[0].weight))
                net[0].bias.copy_(torch.tensor(old["b1"]))
                rows = torch.tensor(old["w2"]).reshape(-1,HIDDEN)
                biases = torch.tensor(old["b2"])
                previous = {label:i+sum(BASE) for i,label in enumerate(old["ids"])}
                for i in range(sum(sizes)):
                    index = i if i<sum(BASE) else previous.get(ids[i-sum(BASE)])
                    if index is not None:
                        net[2].weight[i].copy_(rows[index])
                        net[2].bias[i].copy_(biases[index])
            generation += 1
    offsets = [sum(sizes[:i]) for i in range(len(sizes))]
    opt = torch.optim.SGD(params, lr=.045)
    # 双方各算一次平均损失，帧数多的一方不会占据全部权重。辅助学习步长低于强化学习。
    if memory is not None:
        # 每个角色分别求均值。历史回放只复习动作，不重复累计胜负或更新代数。
        from functools import lru_cache
        @lru_cache(maxsize=64)
        def samples_for(name, role):
            try:
                return examples(memory, name, role)
            except (ValueError, KeyError, TypeError, csv.Error, OSError) as error:
                print("跳过异常动作", name, role, error)
                return []

        def imitation(names):
            losses = []
            for role in ("Player", "Robot"):
                samples = [s for name in names for s in samples_for(name,role)]
                if samples:
                    states, moves, ads = zip(*samples)
                    out = forward(torch.tensor(states, dtype=torch.float32))
                    losses.append(nn.functional.cross_entropy(out[:, :5], torch.tensor(moves)) +
                                  nn.functional.cross_entropy(out[:, 5:7], torch.tensor(ads)))
            return torch.stack(losses).mean() if losses else None

        def step(loss):
            auxiliary.zero_grad()
            loss.backward()
            nn.utils.clip_grad_norm_(params, 1., error_if_nonfinite=True)
            auxiliary.step()

        auxiliary = torch.optim.SGD(params, lr=.004)
        # 中途退出只学已经做过的动作，不猜测输赢，也不向强化学习发放奖励。
        from data_loader import read_round
        archive = json.loads((memory / "index.json").read_text(encoding="utf-8"))
        finished = {game["name"] for game in games}
        history = sorted(name for name in demonstrated if "DuelRounds/"+name in archive)
        if not replay:
            # 升级时只做一次联合复习。此后按顺序跨年代轮换，控制每局训练成本。
            for name in history:
                demonstrated[name] = {role:len(samples_for(name,role)) for role in ("Player","Robot")}
            replay = dict(version=1, cursor=0, updates=0, initial=len(history), last=[])
            if history:
                baseline = imitation(history)
                if baseline is not None:
                    step(baseline)
        for key, entry in sorted(archive.items()):
            if not key.startswith("DuelRounds/") or not entry["frames"]:
                continue
            name = Path(key).name
            if name not in finished:
                if entry["result"] in ("won", "lost") or name in demonstrated:
                    continue
                try:
                    read_round(folder / name)
                except (ValueError, KeyError, TypeError, csv.Error):
                    continue
            if name in demonstrated:
                continue
            current = imitation([name])
            if current is not None:
                count = min(8,len(history))
                # 分段抽样，避免只学最近几局。样本不足时不重复抽同一局。
                prior = [history[(replay["cursor"]+i*len(history)//count)%len(history)] for i in range(count)]
                review = imitation(prior)
                step(current if review is None else .75*current+.25*review)
                replay.update(last=prior, cursor=replay["cursor"]+1, updates=replay["updates"]+1)
            demonstrated[name] = {role:len(samples_for(name,role)) for role in ("Player","Robot")}
            if current is not None:
                history.append(name)
    for game in games:
        name = game["name"]
        if name in done or game.get("rules",1)<5:
            continue
        mode="SelfPlayRounds" if game.get("self_play") else "DuelRounds"
        path=(memory/"Robot"/mode if memory else folder.parent/mode)/name
        if not path.exists():
            continue
        try:
            rows = trajectory(path, sizes)
            if game.get("self_play"):
                other=trajectory(path,sizes,bot_a=True)
                if not rows or not other:
                    continue
                rows.extend(other)  # 两条轨迹合并为一次更新，按文件名去重。
        except (ValueError, TypeError, KeyError, IndexError, csv.Error) as exc:
            print("无法兼容决策记录，仅保留战术和动作学习", name, exc)
            continue
        if not rows:
            continue
        states = torch.tensor([d[4] for d in rows], dtype=torch.float32)
        for _ in range(3):
            logits = forward(states)
            loss = 0
            # 按动作头求均值，避免每局只选一次的枪械被大量移动动作淹没。
            for head, size in enumerate(sizes):
                indices = [i for i,d in enumerate(rows) if d[0]==head]
                if not indices:
                    continue
                actions, prior, probs, returns = [torch.tensor([rows[i][k] for i in indices]) for k in (1,2,3,5)]
                out = logits[indices,offsets[head]:offsets[head]+size]
                # 与 C# 采样时的偏好相同，保证训练的是实际执行策略。
                out = out + nn.functional.one_hot(prior, size) * (2.3 if head>=4 else 1.15)
                logp = torch.log_softmax(out, dim=1)
                ratio = logp.gather(1,actions[:,None]).squeeze(1).exp()/probs
                gain = torch.minimum(ratio*returns, ratio.clamp(.8,1.2)*returns)
                entropy = -(logp.exp()*logp).sum(1)
                loss = loss - (gain+.006*entropy).mean()
            opt.zero_grad()
            loss.backward()
            nn.utils.clip_grad_norm_(params, 1., error_if_nonfinite=True)
            opt.step()
        done.add(name)
        generation += 1
        print(f"强化学习完成 {name}，决策 {len(rows)} 次，版本 {generation}")
    # 只导出参数，不载入可执行序列化对象。C# 在切换前用同一测试向量核对推理结果。
    with torch.no_grad():
        probe = net(torch.arange(INPUT,dtype=torch.float32)/INPUT)
        # 同时导出旧版探针和带伤势的探针。C# 能独立验证两个分支。
        check = forward(torch.cat([torch.arange(INPUT)/INPUT,torch.arange(1,8)/8]))
        model = dict(generation=generation, ids=ids, sizes=sizes, probe=probe.tolist(),
                     injuryWeights=injury.flatten().tolist(), injuryProbe=check.tolist())
        for key, tensor in zip(("w1","b1","w2","b2"),net.parameters()):
            model[key] = tensor.flatten().tolist()
    save(checkpoint, dict(model=model, done=sorted(done), demonstrated=demonstrated,replay=replay))
    if memory is not None:
        save(memory / "training.json", dict(generation=generation, reinforced=sorted(done), samples=demonstrated,replay=replay))
        print("辅助训练累计样本", {r: sum(c[r] for c in demonstrated.values()) for r in ("Player","Robot")})
    # 仅真正完成过双方训练的文件才能确认。重试时沿用持久化清单，不重复计奖。
    if accepted is not None:
        accepted.extend(g["name"] for g in games if g.get("self_play") and g["name"] in done)
    return model
