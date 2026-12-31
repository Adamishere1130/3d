"""单挑复盘。只读 DuelRounds，复用原训练管线的 CSV 校验和原子保存。"""
import csv
import json
import math
from bot_learning import save
from data_loader import read_round, number, FRAME_EVENTS

STYLES = ("侧移", "守角", "短停变向")
KEYS = ("strafe", "push", "lean", "moving", "ads", "automatic", "accuracy", "bias")


def analyze_round(path):
    """先做帧序号和输入校验。按秒累计走位，避免高帧率局占更高权重。"""
    raw = read_round(path)
    if raw["result"] not in ("won", "lost"):
        return None
    duration = moving = strafe = push = lean = bias = 0.
    shots = hits = aimed = rapid = 0
    previous = None
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.DictReader(stream)
        first = next(rows)
        for row in rows:
            if row["event"] not in FRAME_EVENTS:
                continue
            dt = number(row["dt_s"])
            if dt <= 0:
                continue
            duration += dt
            moving += dt * (math.hypot(number(row["vx"]), number(row["vz"])) > .6)
            side = number(row["move_x"])
            strafe += dt * abs(side)
            bias += dt * side
            push += dt * (number(row["z"]) > 3)
            lean += dt * (abs(number(row["lean"])) > .1)
            if row["event"] in ("hit", "miss"):
                now = number(row["time_s"])
                rapid += previous is not None and now - previous < .24
                previous = now
                aimed += number(row["zoom"]) >= .92
                shots += 1
                hits += row["event"] == "hit"
    if not duration or hits != raw["hits"] or shots != raw["shots"]:
        raise ValueError("射击统计或时长异常")
    game = dict(name=path.name, style=int(first.get("duel_style", -1)), rules=int(first.get("duel_rules", 1)),
                strafe=strafe/duration, moving=moving/duration, push=push/duration, lean=lean/duration,
                bias=bias/duration, shots=shots, ads=aimed/max(1, shots), automatic=rapid/max(1, shots-1),
                accuracy=hits/max(1, shots), won=raw["result"] == "lost")
    # 只用实际装上的五件配件归因。旧局中的 optic_id 等字段属于玩家。
    if game["rules"] == 3:
        parts = first.get("sentry_parts", "").split("|")
        if len(parts) == 5 and all(parts):
            game["parts"] = parts
    # CSV 的 won 是玩家胜利。机器人优先争胜，剩余血量差只提供少量额外反馈。
    if "sentry_hp" in row:
        margin = (int(row["sentry_hp"]) - int(row["player_hp"])) / 100
        if not -1 <= margin <= 1:
            raise ValueError("血量异常")
        game["reward"] = .7*game["won"] + .15*(1+margin)
        game["bot_shots"] = int(row["sentry_shots"])
    return game


def preference(a, p, style):
    """历史不足时按游戏内属性估计价值。只影响选择，不会写入任何武器数值。"""
    pace = .35 + .35*p["push"] + .2*p["moving"] + .1*(style == 2)
    stability = .35 + .3*p["ads"] + .2*p["lean"] + .15*(style == 1)
    utility = pace*(a["speed"]*.016 - a["ads"]*.003) + a["rpm"]*.0018
    utility -= stability*(a["kick"]*.005 + a["horizontal"]*.005)
    utility -= a["reloadMs"]*.00035
    if a["slot"] == "TopRail":
        desired = 46 - 23*p["ads"]*(1-p["push"])
        utility -= abs(a["fov"]-desired)*.004
    if a["slot"] == "Magazine":
        utility += min(a["capacity"], 40)*(.002 + .003*p["automatic"]) - .09*(a["reload"]-1.6)
    return max(.2, min(.8, .5+utility))


def select_parts(games, catalog, p, style):
    """每个槽位单独学习，优先参考近期、习惯相似、打法相同的实战结果。"""
    selected, titles, records = [], [], []
    for slot, name in enumerate(catalog["slots"]):
        candidates = []
        for a in catalog["parts"]:
            if a["slot"] != name:
                continue
            trials = [g for g in games if "parts" in g and g["parts"][slot] == a["id"] and "reward" in g]
            points = total = 0.
            for age, g in enumerate(reversed(trials)):
                distance = sum(abs(g[key]-p[key]) for key in KEYS)/len(KEYS)
                weight = .96**age * math.exp(-2*distance) * (1 if g["style"] == style else .65)
                total += weight
                points += g["reward"]*weight
            prior = preference(a, p, style)
            exploration = .16*math.sqrt(math.log(len(games)+2)/(1+len(trials)))
            score = (2*prior+points)/(2+total) + exploration
            candidates.append(dict(slot=name, id=a["id"], title=a["title"], score=round(score,5),
                                   trials=len(trials), wins=sum(g["won"] for g in trials)))
        best = max(candidates, key=lambda item: item["score"])
        selected.append(best["id"])
        titles.append(best["title"])
        records.extend(candidates)
    return selected, titles, records


def choose(games, catalog=None):
    """战术和配装分别评分。玩家的操作习惯由全部已完成对局估计。"""
    profile = {}
    for key in KEYS:
        values = [(g[key], .87**age) for age, g in enumerate(reversed(games[-80:]))
                  if key not in ("ads", "automatic", "accuracy") or g["shots"]]
        profile[key] = round(sum(v*w for v, w in values)/max(1.e-9, sum(w for _, w in values)), 4)
    p = profile
    # 移动腰射时优先守角，架枪时多换边，长连射时靠短停急变向打乱跟枪节奏。
    styles = (.55*p["ads"] + .45*(1-p["moving"]), .6*p["push"] + .4*p["strafe"],
              .65*p["automatic"] + .35*p["accuracy"])
    stats = []
    for s in range(len(STYLES)):
        # 只有共用数值版本的胜负能评价新战术。旧缓存没有 rules 字段。
        trials = [g for g in games if g.get("rules") in (2, 3) and g["style"]==s and "reward" in g]
        total = points = 0.
        for age, g in enumerate(reversed(trials)):
            distance = sum(abs(g[key]-p[key]) for key in KEYS)/len(KEYS)
            weight = .96**age * math.exp(-2*distance)
            points += weight*g["reward"]
            total += weight
        prior = .23 + .54*styles[s]
        score = (prior+points)/(1+total) + .15*math.sqrt(math.log(len(games)+2)/(1+len(trials)))
        stats.append(dict(style=s, trials=len(trials), wins=sum(g["won"] for g in trials),
                          score=round(score, 5)))
    best = max(stats, key=lambda entry: entry["score"]) if games else stats[0]
    s = best["style"]
    parts, titles, records = select_parts(games, catalog, p, s) if catalog else ([], [], [])
    return dict(version=3, parts=parts, equipment=titles, part_results=records, games=len(games), style=s, profile=p, results=stats,
                recommendation=STYLES[s], last=games[-1] if games else None)


def learn_duels(folder, output, cache):
    output.mkdir(parents=True, exist_ok=True)
    try:
        old = json.loads(cache.read_text(encoding="utf-8"))
        if not isinstance(old, dict):
            old = {}
    except (OSError, ValueError):
        old = {}
    entries, games = {}, []
    for path in sorted(folder.glob("round_*.csv")):
        try:
            stat = path.stat()
            stamp = [stat.st_size, stat.st_mtime_ns]
            entry = old.get(path.name)
            if not isinstance(entry, dict) or entry.get("stamp") != stamp or "kit" in (entry.get("game") or {}):
                entry = dict(stamp=stamp, game=analyze_round(path))
            entries[path.name] = entry
            if entry["game"]:
                games.append(entry["game"])
        except (OSError, ValueError, KeyError, StopIteration, TypeError, csv.Error) as exc:
            print(f"跳过单挑 {path.name}，{exc}")
    # Unity 根据实际预制体生成清单。没有清单时仍可回放历史、计算战术。
    path = cache.parent / "duel_parts.json"
    catalog = json.loads(path.read_text(encoding="utf-8-sig")) if path.exists() else None
    plan = choose(games, catalog)
    plan["processed"] = list(entries)[-16:]
    save(output / "policy.json", plan)
    save(cache, entries)
    print(f"单挑已分析 {len(games)} 局，下局 {plan['recommendation']}")
    print("机器人独立配装", " / ".join(plan["equipment"]))
    return plan
