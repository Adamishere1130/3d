"""单挑复盘。只读 DuelRounds，复用原训练管线的 CSV 校验和原子保存。"""
import csv
import json
import math
from checkpoint_io import save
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
    # 累计实际操作时长和每次扣住扳机期间真正发射的子弹数。
    advancing = backing = sprinting = exposed = 0.
    longest = chain = last_count = 0
    previous = None
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.DictReader(stream)
        first = next(rows)
        # 战术、配装、强化学习各自检查所需字段，未知版本保留兼容的部分。
        has_motion = all(k in first for k in ("sentry_mode","sentry_move_z","sentry_sprint","sentry_visible","sentry_shots","sentry_trigger"))
        for row in rows:
            if row["event"] not in FRAME_EVENTS:
                continue
            dt = number(row["dt_s"])
            if dt <= 0:
                continue
            duration += dt
            if has_motion:
                z = number(row["sentry_move_z"])
                advancing += dt * (z > .2)
                backing += dt * (z < -.2)
                sprinting += dt * number(row["sentry_sprint"])
                exposed += dt * number(row["sentry_visible"])
                count = int(row["sentry_shots"])
                chain = chain + max(0, count-last_count) if number(row["sentry_trigger"]) else 0
                longest = max(longest, chain)
                last_count = count
            moving += dt * (math.hypot(number(row["vx"]), number(row["vz"])) > .6)
            side = number(row["move_x"])
            strafe += dt * abs(side)
            bias += dt * side
            # 新局会交换出生半场，按相对出生点推进距离计分。
            z = number(row["z"])
            initial = number(first["z"])
            push += dt * (((z-initial)*(1 if initial<9 else -1)>6) if "rl_steps" in row else z>3)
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
    # 旧局没有独立选枪记录，不把它计入任何枪的样本。
    game["weapon"] = first.get("sentry_weapon", "")
    # 只用实际装上的五件配件归因。旧局中的 optic_id 等字段属于玩家。
    if has_motion:
        game.update(combat=int(first["sentry_mode"]), forward=advancing/duration,
                    retreat=backing/duration, sprint=sprinting/duration,
                    visibility=exposed/duration, longest_burst=longest)
    if "sentry_parts" in first:
        parts = first.get("sentry_parts", "").split("|")
        if len(parts) == 5 and all(parts):
            game["parts"] = parts
    # CSV 的 won 是玩家胜利。机器人优先争胜，剩余血量差只提供少量额外反馈。
    if all(k in row for k in ("sentry_hp","player_hp","sentry_shots")):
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


def select_parts(games, catalog, p, style, weapon):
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
                # 优先采信同一枪型上的表现，旧局仍可提供较低权重的参考。
                if g.get("weapon") != weapon:
                    weight *= .35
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
        values = [(g[key], .87**age + 2/max(1,len(games))) for age, g in enumerate(reversed(games))
                  if key not in ("ads", "automatic", "accuracy") or g["shots"]]
        profile[key] = round(sum(v*w for v, w in values)/max(1.e-9, sum(w for _, w in values)), 4)
    p = profile
    # 移动腰射时优先守角，架枪时多换边，长连射时靠短停急变向打乱跟枪节奏。
    styles = (.55*p["ads"] + .45*(1-p["moving"]), .6*p["push"] + .4*p["strafe"],
              .65*p["automatic"] + .35*p["accuracy"])
    stats = []
    for s in range(len(STYLES)):
        # 只有共用数值版本的胜负能评价新战术。旧缓存没有 rules 字段。
        trials = [g for g in games if g.get("rules",1)>=2 and g["style"]==s and "reward" in g]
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
    # 先按玩家的距离偏好给出初值，再以近期实战奖励修正。样本较少时保留探索机会。
    ratings = {}
    priors = {"M4A1": .55, "SCAR-L": .43+.23*p["ads"], "MP5A5": .41+.26*p["push"]}
    for gun in (catalog or {}).get("weapons") or priors:
        prior = priors.get(gun, .5)
        samples = [g["reward"] for g in games if g.get("weapon")==gun and "reward" in g]
        n = len(samples)
        ratings[gun] = (prior+sum(samples))/(n+1) + .18*math.sqrt(math.log(len(games)+2)/(n+1))
    weapon = max(ratings, key=ratings.get)
    parts, titles, records = select_parts(games, catalog, p, s, weapon) if catalog else ([], [], [])
    # 旧局没有记录前后移动与连射模式，不能归给某个新策略。
    # 结合相似玩家习惯下的近期胜负、剩余血量与探索奖励，独立于枪型选择。
    combat_results = []
    priors = (.56, .40+.22*p["ads"]+.08*(1-p["moving"]), .41+.24*p["push"])
    recent = [g for g in games if "combat" in g and "reward" in g]
    for mode, base in enumerate(priors):
        trials = [g for g in recent if g["combat"] == mode]
        score, weight = base, 1.
        for age, g in enumerate(reversed(trials)):
            gap = sum(abs(g[key]-p[key]) for key in KEYS)/len(KEYS)
            w = .95**age * math.exp(-2*gap)
            score += w*g["reward"]
            weight += w
        score = score/weight + .21*math.sqrt(math.log(len(recent)+2)/(1+len(trials)))
        combat_results.append(dict(mode=mode, trials=len(trials), score=round(score, 5),
                                   longest_burst=max((g.get("longest_burst",0) for g in trials), default=0)))
    combat = max(combat_results, key=lambda r:r["score"])["mode"]
    return dict(version=4, combat=combat, combat_results=combat_results, weapon=weapon, weapon_scores=ratings, parts=parts, equipment=titles, part_results=records, games=len(games), style=s, profile=p, results=stats,
                recommendation=STYLES[s], last=games[-1] if games else None)


def learn_duels(folder, output, cache, memory=None):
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
            if not isinstance(entry, dict) or entry.get("parser")!=2 or entry.get("stamp") != stamp or "kit" in (entry.get("game") or {}):
                entry = dict(parser=2, stamp=stamp, game=analyze_round(path))
            entries[path.name] = entry
            if entry["game"]:
                games.append(entry["game"])
        except (OSError, ValueError, KeyError, StopIteration, TypeError, csv.Error) as exc:
            print(f"跳过单挑 {path.name}，{exc}")
    # Unity 根据实际预制体生成清单。没有清单时仍可回放历史、计算战术。
    path = cache.parent / "duel_parts.json"
    catalog = json.loads(path.read_text(encoding="utf-8-sig")) if path.exists() else None
    # 自战参与网络训练，不能作为真人的习惯、胜率或预测样本。
    self_games=[]
    self_folder=folder.parent/"SelfPlayRounds"
    for path in sorted(self_folder.glob("round_*.csv")):
        try:
            stat=path.stat()
            stamp=[stat.st_size,stat.st_mtime_ns]
            entry=old.get(path.name)
            if not isinstance(entry,dict) or entry.get("stamp")!=stamp:
                entry=dict(stamp=stamp,game=analyze_round(path))
            entries[path.name]=entry
            if entry["game"]:
                self_games.append(dict(entry["game"],self_play=True))
        except (OSError,ValueError,KeyError,StopIteration,TypeError,csv.Error) as exc:
            print("跳过自战",path.name,exc)
    plan = choose(games, catalog)
    plan["self_play_games"]=len(self_games)
    print("机器人自战",len(self_games),"局")
    # 单独保存可读的预测分析，同时随策略发布，下一局一起加载。
    from prediction import forecast
    plan["prediction"] = forecast(folder,games,output,cache.parent/"forecast_v1.json")
    # 先完成神经网络更新再发布同一份原子文件，避免 C# 先收到完成信号。
    if catalog and catalog.get("weapons"):
        from duel_rl import update
        accepted=[]
        plan["network"] = update(folder, sorted(games+self_games,key=lambda g:g["name"]), catalog, cache.parent / "duel_network.json", memory, accepted)
        plan["trainedSelfPlay"]=accepted[-16:]
        print("单挑网络版本", plan["network"]["generation"])
    plan["processed"] = sorted(entries)[-16:]
    save(output / "policy.json", plan)
    save(cache, entries)
    print(f"单挑已分析 {len(games)} 局，下局 {plan['recommendation']}")
    print("机器人独立配装", " / ".join(plan["equipment"]))
    return plan
