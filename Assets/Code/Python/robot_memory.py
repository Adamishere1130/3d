"""独立学习档案。每份原始对局只读，双方通过目录、文件名和 step 对齐。"""
import csv
import json
import time
from contextlib import contextmanager, ExitStack
from data_loader import END_EVENTS, FRAME_EVENTS, number
from checkpoint_io import save


@contextmanager
def single_writer(directory):
    """连续重开或退出后又启动 Unity 时，多个进程排队。进程退出后系统自动释放锁。"""
    import os
    directory.mkdir(parents=True, exist_ok=True)
    with (directory / "pipeline.lock").open("a+b") as stream:
        if os.name == "nt":
            import msvcrt
            stream.seek(0)
            for _ in range(1200):
                try:
                    msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
                    break
                except OSError:
                    time.sleep(.25)
            else:
                raise TimeoutError("等待上一轮训练超时")
        else:
            import fcntl
            fcntl.flock(stream, fcntl.LOCK_EX)
        yield


def split(path, root, mode):
    # 只复制真实存在的列。早期没有机器人坐标的局，仍可保留装备和血量。
    with ExitStack() as stack:
        rows = csv.reader(stack.enter_context(path.open(encoding="utf-8-sig", newline="")))
        fields = next(rows)
        bot = [k.startswith(("sentry_", "duel_", "rl_")) for k in fields]
        common = {"time_s", "event", "step", "dt_s", "player_hp", "schema"}
        actors = {}
        if mode not in ("AutoRounds","SelfPlayRounds"):
            actors["Player"] = [i for i,b in enumerate(bot) if not b]
        if mode in ("AutoRounds","SelfPlayRounds"):
            actors["Robot"] = list(range(len(fields)))
        elif any(k.startswith("sentry_") for k in fields):
            actors["Robot"] = [i for i,b in enumerate(bot) if b or fields[i] in common]
        outputs = {}
        for role, columns in actors.items():
            dest = root / role / mode / path.name
            dest.parent.mkdir(parents=True, exist_ok=True)
            tmp = dest.with_name(dest.name + "~")
            writer = csv.writer(stack.enter_context(tmp.open("w", encoding="utf-8-sig", newline="")))
            writer.writerow([fields[i] for i in columns])
            outputs[dest] = (tmp, writer, columns)
        last, frames = "", 0
        event = fields.index("event")
        for row in rows:
            if not row:
                continue
            if len(row) != len(fields):
                raise ValueError("列数异常")
            last = row[event]
            frames += last in FRAME_EVENTS
            for _, writer, columns in outputs.values():
                writer.writerow([row[i] for i in columns])
        if last not in END_EVENTS:
            raise ValueError("等待对局结束")
    for dest, (tmp, _, _) in outputs.items():
        tmp.replace(dest)
    return dict(result=last, frames=frames, actors=list(actors),
                robot_actions=mode=="AutoRounds" or "sentry_move_x" in fields)


def sync(data):
    root = data / "RobotLearning"
    root.mkdir(parents=True, exist_ok=True)
    index = root / "index.json"
    old = json.loads(index.read_text(encoding="utf-8")) if index.exists() else {}
    records = {}
    for mode in ("Rounds", "AutoRounds", "DuelRounds","SelfPlayRounds"):
        for path in sorted((data / mode).glob("round_*.csv")):
            key = mode + "/" + path.name
            stat = path.stat()
            stamp = [stat.st_size, stat.st_mtime_ns]
            entry = old.get(key, {})
            try:
                if entry.get("stamp") != stamp or not all((root/r/key).exists() for r in entry["actors"]):
                    entry = dict(split(path, root, mode), stamp=stamp)
                records[key] = entry
            except (ValueError, csv.Error, StopIteration) as exc:
                print("未归档", key, exc)
    if old != records or not index.exists():
        save(index, records)
    print("机器人学习档案", len(records), "局")
    return root


# 旧档没有部位列时，额外分支贡献为零，原始血量和记录不改写。
PARTS = ("head","chest","pelvis","arm_l","arm_r","leg_l","leg_r")
MAX_HP = (80,90,50,45,45,60,60)


def injuries(row, actor):
    result = []
    for part, maximum in zip(PARTS, MAX_HP):
        raw = row.get(actor + "_hp_" + part)
        result.append(max(0., min(1., 1-number(raw)/maximum)) if raw else 0.)
    return result


def examples(root, name, role):
    """每 0.24 秒取一次可见时的动作。只启用双方都有的观测维度，缺失维度不提供梯度。"""
    path = root / role / "DuelRounds" / name
    if not path.exists():
        return []
    robot = role == "Robot"
    keys = ("sentry_move_x","sentry_move_z","sentry_ads","sentry_visible","sentry_x","sentry_z","sentry_hp") if robot else (
        "move_x","move_z","aim","visible_count","before_x","before_z","player_hp")
    samples, due = [], 0
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.DictReader(stream)
        if not set(keys[:-1]).issubset(rows.fieldnames):
            return []
        previous = {}
        for row in rows:
            # 玩家先行动，使用上一帧血量，避免用机器人本帧反击后的结果预测玩家输入。
            before, previous = previous, row
            if row["event"] not in FRAME_EVENTS or number(row["time_s"]) < due:
                continue
            x,z,ads,visible,px,pz = (number(row[k]) for k in keys[:-1])
            # 最早几局无血量列，屏蔽血量维度，保留能读取的移动与开镜动作。
            hp = number(row[keys[-1]]) if row.get(keys[-1]) else 0.
            if not visible:
                continue
            due = number(row["time_s"]) + .24
            # 方向按角色自身视角划分，静止对应低速。机器人记录的是开镜进度。
            move = 0 if max(abs(x),abs(z)) < .2 else ((1 if z>0 else 2) if abs(z)>abs(x) else (4 if x>0 else 3))
            state = [0.] * 20
            state[0], state[1], state[5], state[12] = px/12, (pz-9)/15, 1., hp/100
            if not robot and before.get("player_hp"):
                state[12] = number(before["player_hp"])/100
            state += injuries(row if robot else before, "sentry" if robot else "player")
            samples.append((state, move, int(ads >= .5)))
    return samples
