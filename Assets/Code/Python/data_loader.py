"""只读取已经结束的第二版对局。原始文件始终保留在游戏的 Rounds 目录。"""
import csv
import math
from pathlib import Path

# 顺序与 PlayerModel.cs 的 PlayerObservation.Columns 一致。不要把命中结果加入输入。
FEATURES = "dt_s,before_x,before_y,before_z,vx,vy,vz,before_yaw,before_pitch,before_grounded,before_lean_m,before_ammo,before_reload,before_zoom,capacity,active_count,visible_count,has_target,relative_x,relative_y,relative_z,distance_m,error_yaw_deg,error_pitch_deg,optic_id,muzzle_id,grip_id,mag_id,side_id,rpm,recoil_pct,horizontal_pct,mobility_pct,ads_ms,reload_s,fov_deg,sensitivity".split(",")
ACTIONS = "move_x,move_z,sprint,jump,lean,mouse_dx,mouse_dy,aim,trigger,reload_key".split(",")
FRAME_EVENTS = {"sample", "hit", "miss", "reload_start", "reload_end"}
END_EVENTS = {"won", "lost", "exit", "restart", "menu"}


def number(text):
    """Unity 把开关写成 True 或 False，训练时转换为 1 和 0。"""
    if text in ("True", "False"):
        return float(text == "True")
    value = float(text)
    if not math.isfinite(value):
        raise ValueError("数据中出现无穷大或无效数字")
    return value


def read_round(path):
    """一次只读一局。事件行保留在 CSV，不作为动作样本。"""
    path = Path(path)
    x, y = [], []
    last = None
    with Path(path).open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream)
        if not reader.fieldnames:
            raise ValueError("文件没有表头")
        if "schema" not in reader.fieldnames:
            # 第一版缺少可见性和动作前状态，只保留历史结果，不能把缺失值伪装成零。
            for row in reader:
                last = row
            if not last or last["event"] not in END_EVENTS:
                raise ValueError("旧记录尚未结束")
            return summary(path, last, 1)
        # 按列名读取，允许后续版本加列、调整顺序。缺关键列或重名时拒绝错位训练。
        required=set(FEATURES+ACTIONS+["event","step","time_s","shots","hits"])
        if len(set(reader.fieldnames))!=len(reader.fieldnames) or not required.issubset(reader.fieldnames):
            raise ValueError("输入列与当前模型不匹配")
        version=None
        for row in reader:
            if version is None:
                version=int(row["schema"])
            if version<2 or int(row["schema"])!=version or None in row or None in row.values():
                raise ValueError("CSV 版本或列数不正确")
            event = row["event"]
            if last is None and event != "start":
                raise ValueError("缺少开局标记")
            if last is not None and last["event"] in END_EVENTS:
                raise ValueError("结束标记后仍有数据")
            last = row
            if event in FRAME_EVENTS:
                if int(row["step"]) != len(x) + 1:
                    raise ValueError("帧序号不连续")
                x.append([number(row[key]) for key in FEATURES])
                y.append([number(row[key]) for key in ACTIONS])
    if not last or last["event"] not in END_EVENTS or not x:
        raise ValueError("尚未结束或没有可用帧")
    return {**summary(path, last, version), "x": x, "y": y}


def summary(path, row, version):
    """一局结束时的总计只用于历史统计，不作为输入特征。"""
    return {"name": path.name, "schema": version, "result": row["event"],
            "seconds": number(row["time_s"]), "shots": int(row["shots"]), "hits": int(row["hits"])}


def load_rounds(folder):
    """一局对应一个字典，绝不跨局拼接动作。遇到旧版或损坏文件时给出原因。"""
    for path in sorted(Path(folder).glob("round_*.csv")):
        try:
            yield read_round(path)
        except (ValueError, KeyError, OSError, csv.Error) as error:
            print(f"跳过 {path.name}，{error}")
