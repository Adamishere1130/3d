"""机器人自己的逐局学习器。只读 AutoRounds，独立于玩家的神经网络训练开关。"""
import csv
import json
import math
from pathlib import Path

from analysis import analyze, write_reports
from data_loader import FEATURES, read_round

# 和 RangePilot 中的打法编号对应。配件顺序是瞄具、枪口、握把、弹匣和侧导轨。
STYLES = ("均衡", "快速", "稳健")
KITS = ((5, 4, 2, 3, 1), (1, 0, 1, 3, 0), (2, 3, 3, 1, 2))
KIT_NAMES = ("均衡", "轻量", "稳定")
SLOTS = [FEATURES.index(key) for key in ("optic_id", "muzzle_id", "grip_id", "mag_id", "side_id")]


def evaluate(path):
    """一局只算一次。记录实际装备，玩家中途换装的局只复盘，不给原组合记分。"""
    data = read_round(path)
    x = data.pop("x", [])
    data.pop("y", None)
    report = analyze(path.parent, data)
    with path.open(encoding="utf-8-sig", newline="") as stream:
        start = next(csv.DictReader(stream))
    style = int(start.get("bot_style", -1))
    goal = int(start.get("bot_goal", 0))
    report.update(style=style, goal=goal, kit=-1)
    if style in range(len(STYLES)) and goal > 0 and x:
        actual = tuple(x[0][j] for j in SLOTS)
        if actual in KITS and all(tuple(row[j] for j in SLOTS) == actual for row in x):
            report["kit"] = KITS.index(actual)
    return report


def reward(game):
    """通关至少得 60 分。其余分数鼓励命中和节约时间，超时只按完成度给分。"""
    if game["result"] == "lost":
        return 45 * min(1, game["hits"] / game["goal"])
    accuracy = game["hits"] / max(1, game["shots"])
    speed = 1 / (1 + game["seconds"] / (game["goal"] * .4))
    return 60 + 20 * accuracy + 20 * speed


def choose(games):
    """多臂老虎机的 UCB 选择法。平均分衡量效果，探索奖励让样本少的组合也有机会。"""
    # 先交叉试验三种打法和三种装备，避免一直用同一套。
    pairs = [(s, (s + shift) % len(KITS)) for shift in range(len(KITS)) for s in range(len(STYLES))]
    scores = {pair: [] for pair in pairs}
    last = None
    for game in games:
        pair = game["style"], game["kit"]
        if pair not in scores or game["result"] not in ("won", "lost"):
            continue
        points = reward(game)
        scores[pair].append(points)
        last = dict(name=game["name"], style=pair[0], kit=pair[1], reward=round(points, 3))
    count = sum(map(len, scores.values()))
    tried = {pair: sum(values) / len(values) for pair, values in scores.items() if values}
    untried = [pair for pair in pairs if not scores[pair]]
    # 初始试三套，之后每三个有效回合尝试一种没用过的组合，其余回合根据实测表现选。
    if untried and (count < 3 or count % 3 == 0):
        selected = untried[0]
        exploring = True
    else:
        def confidence(pair):
            return tried[pair] + 1.4 * math.sqrt(math.log(count + 1) / len(scores[pair]))
        selected = max(tried, key=confidence)
        exploring = tried[selected] < max(tried.values())
    style, kit = selected
    return dict(version=1, games=count, style=style, kit=kit, slots=KITS[kit], exploring=exploring,
                recommendation=STYLES[style] + "打法 / " + KIT_NAMES[kit] + "配装",
                last=last, results=[dict(style=STYLES[s], kit=KIT_NAMES[k], trials=len(values),
                mean=round(tried[(s, k)], 3) if values else None) for (s, k), values in scores.items()])


def save(path, obj):
    # 写完以后才替换旧文件，Unity 不会读到一半的 JSON。
    temp = path.with_name(path.name + "~")
    temp.write_text(json.dumps(obj, ensure_ascii=False, allow_nan=False), encoding="utf-8")
    temp.replace(path)


def learn(folder, output, cache_path):
    """历史统计由现存 CSV 重建。缓存只加速解析，删除文件后不会继续计分。"""
    output.mkdir(parents=True, exist_ok=True)
    try:
        old = json.loads(cache_path.read_text(encoding="utf-8"))
        if old.get("version") != 1:
            old = {}
    except (OSError, ValueError, AttributeError):
        old = {}
    entries, games = {}, []
    for path in sorted(folder.glob("round_*.csv")):
        try:
            stat = path.stat()
            stamp = [stat.st_size, stat.st_mtime_ns]
            entry = old.get("entries", {}).get(path.name)
            if not entry or entry["stamp"] != stamp:
                entry = dict(stamp=stamp, game=evaluate(path))
            entries[path.name] = entry
            games.append(entry["game"])
        except (OSError, KeyError, TypeError, ValueError, csv.Error, StopIteration) as error:
            print(f"机器人复盘跳过 {path.name}，{error}")
    policy = choose(games)
    # 用文件名回执确认本局已经处理，不靠固定等待三秒来猜测进程是否结束。
    policy["processed"] = list(entries)[-12:]
    save(output / "policy.json", policy)
    save(cache_path, dict(version=1, entries=entries))
    write_reports(folder, output, [], analyzed=games)
    print(f"机器人复盘 {len(games)} 局，学习 {policy['games']} 局，下局 {policy['recommendation']}")
