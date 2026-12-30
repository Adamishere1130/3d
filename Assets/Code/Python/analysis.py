"""对局复盘。只读现有 CSV，不改变训练输入，也不需要安装绘图库。"""
import csv
import json
import math
from pathlib import Path
from statistics import mean

from data_loader import FRAME_EVENTS, number

# 和 RangeWeapon.SightAligned 保持一致。没完全开镜时单独归到过渡组。
SIGHT_ALIGNED = 0.92


def percent(hits, shots):
    # 没开过枪不能当成命中率为零。
    return round(100 * hits / shots, 2) if shots else None


def analyze(folder, game):
    """按时间顺序处理一局。旧记录不是固定帧率，因此用秒数加权，不数行数。"""
    path, shots, reloads = [], [], []
    previous = reload_start = None
    distance = moving = sprint = lean = reload_time = 0.0
    jumps = 0
    with (Path(folder) / game["name"]).open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            event = row["event"]
            if event != "start" and event not in FRAME_EVENTS:
                continue
            t = number(row["time_s"])
            x, z = number(row["x"]), number(row["z"])
            if previous is not None:
                last_time, last_x, last_z = previous
                if t < last_time:
                    raise ValueError("帧时间倒退")
                distance += math.hypot(x - last_x, z - last_z)
            else:
                last_time = t
            previous = t, x, z
            # 只给图表降采样，距离和开枪位置仍用全部记录计算。
            if not path or t - path[-1][0] >= .05 or event in ("hit", "miss"):
                path.append([t, x, z])
            if event == "start":
                continue

            dt = number(row["dt_s"]) if game["schema"] == 2 else t - last_time
            walking = bool(number(row["move_x"]) or number(row["move_z"]))
            if walking:
                moving += dt
                if number(row["sprint"]):
                    sprint += dt
            if number(row["lean"]):
                lean += dt
            jumps += int(number(row["jump"]))

            # 只把成对出现的换弹开始和结束算作完整换弹。
            if event == "reload_start":
                reload_start = t
            elif event == "reload_end" and reload_start is not None:
                reloads.append([reload_start, t])
                reload_time += t - reload_start
                reload_start = None

            # 按住鼠标不等于实际开火。只统计游戏确认打出子弹的两类事件。
            if event not in ("hit", "miss"):
                continue
            zoom = number(row["before_zoom"] if game["schema"] == 2 else row["zoom"])
            shot = dict(t=t, x=x, z=z, hit=event == "hit", moving=walking,
                        mode="ads" if zoom >= SIGHT_ALIGNED else "hip" if zoom == 0 else "transition",
                        ammo=int(row["ammo"]), target=int(row["target_id"]))
            # 这是动作前最靠近准星的可见目标，可能和最后命中的靶子不同。
            if game["schema"] == 2 and number(row["has_target"]):
                dx, dy, dz = (number(row["relative_" + k]) for k in "xyz")
                shot.update(focus=int(row["focus_id"]), distance=round(number(row["distance_m"]), 2),
                            error=round(math.degrees(math.atan2(math.hypot(dx, dy), dz)), 2))
            shots.append(shot)

    if len(shots) != game["shots"] or sum(s["hit"] for s in shots) != game["hits"]:
        raise ValueError("逐枪记录与结算不一致")
    if previous and path[-1][0] != previous[0]:
        path.append(list(previous))
    return dict(**game, accuracy=percent(game["hits"], game["shots"]), path=path, events=shots,
                distance=round(distance, 2), moving_s=round(moving, 2), sprint_s=round(sprint, 2),
                lean_s=round(lean, 2), jumps=jumps, reloads=reloads, reload_s=round(reload_time, 3))


def summarize(games):
    """按子弹总数汇总。胜率只统计获胜和超时，返回菜单、重开和退出不算输。"""
    shots = [s for g in games for s in g["events"]]
    completed = [g for g in games if g["result"] in ("won", "lost")]
    wins = sum(g["result"] == "won" for g in completed)

    def group(items):
        hits = sum(s["hit"] for s in items)
        return dict(hits=hits, shots=len(items), accuracy=percent(hits, len(items)))

    groups = {key: group([s for s in shots if s["mode"] == key])
              for key in ("hip", "transition", "ads")}
    groups["moving"] = group([s for s in shots if s["moving"]])
    groups["still"] = group([s for s in shots if not s["moving"]])
    return dict(**group(shots), groups=groups, games=len(games), wins=wins,
                completed=len(completed), win_rate=percent(wins, len(completed)),
                distance=round(sum(g["distance"] for g in games), 2))


def write_reports(folder, processed, games, analyzed=None):
    """生成供 C# 读取的摘要和本地交互报告。每次先写临时文件，成功后再替换旧报告。"""
    rounds = [] if analyzed is None else list(analyzed)
    for game in sorted(games, key=lambda g: g["name"]):
        try:
            rounds.append(analyze(folder, game))
        except (OSError, ValueError, KeyError, TypeError, csv.Error) as exc:
            print(f"复盘跳过 {game['name']}，{exc}")
    summary = summarize(rounds)
    if rounds:
        last = rounds[-1]
        summary["latest"] = {k: v for k, v in last.items() if k not in ("events", "path", "reloads")}
        summary["latest"]["reload_count"] = len(last["reloads"])
    payload = json.dumps(dict(summary=summary, rounds=rounds), ensure_ascii=False, allow_nan=False)
    template = Path(__file__).with_name("report.html").read_text(encoding="utf-8-sig")
    # 对文件名中的尖括号转义，避免破坏内嵌 JSON 的脚本边界。
    html = template.replace("__REPORT_DATA__", payload.replace("<", r"\u003c"))
    for name, content in (("analysis.json", json.dumps(summary, ensure_ascii=False, indent=2)),
                          ("report.html", html)):
        temp = processed / (name + "~")
        temp.write_text(content, encoding="utf-8")
        temp.replace(processed / name)
    return summary
