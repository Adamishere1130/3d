"""按时间预测下一步。输入只用可见时的姿态与相对位置，标签用同一局之后的动作。"""
import csv
import math
from data_loader import FRAME_EVENTS, number
from checkpoint_io import save

HORIZON = .24
BINS = 72  # 横向三档、远近、探头方向、蹲姿、上一段是否已开火


def windows(path):
    """每 0.12 秒取一个样本。失去视野后不再用隐藏位置作为输入。"""
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.DictReader(stream)
        required = {"sentry_x","sentry_z","sentry_visible","time_s","x","z","yaw_deg","shots","event","before_lean_m"}
        if not required.issubset(rows.fieldnames or []):
            return []
        frames = []
        for r in rows:
            if r["event"] not in FRAME_EVENTS:
                continue
            f = lambda key: number(r[key])
            frames.append((f("time_s"),f("x"),f("z"),f("sentry_x"),f("sentry_z"),
                           f("sentry_visible"),f("shots"),math.radians(f("yaw_deg")),
                           f("player_lean_m") if r.get("player_lean_m") else f("before_lean_m"),
                           f("player_crouch") if r.get("player_crouch") else None,
                           f("player_hp") if r.get("player_hp") else None,
                           f("sentry_hp") if r.get("sentry_hp") else None))
    out = []
    past = future = 0
    due = 0
    for i, frame in enumerate(frames):
        t,x,z,bx,bz,seen,shots,yaw,lean,crouch,hp,bot_hp = frame
        if not seen or t<due:
            continue
        while past<i and frames[past+1][0]<=t-.10:
            past+=1
        while future<len(frames) and frames[future][0]<t+HORIZON:
            future+=1
        if future==len(frames):
            break
        prev, nxt = frames[past],frames[future]
        dt = t-prev[0]
        if not .08<=dt<=.18 or nxt[0]-t>.32 or not all(f[5] for f in frames[past:future+1]):
            continue
        dist = math.hypot(x-bx,z-bz)
        if dist<.1:
            continue
        # 使用机器人望向玩家时的右向量，两边交换出生点后左右保持一致。
        rx,rz = (z-bz)/dist,(bx-x)/dist
        lateral = lambda p:(p[1]-x)*rx+(p[2]-z)*rz
        side = lambda v,limit: 0 if v < -limit else 2 if v > limit else 1
        projected = lambda p:p[8]*(math.cos(p[7])*rx-math.sin(p[7])*rz)
        direction = side(-lateral(prev)/dt,.85)
        pose = side(projected(frame),.12)
        key = direction + 3*(dist>=12) + 6*pose + 18*int((crouch or 0)>=.5) + 36*(shots>prev[6])
        dx = max(-1.6,min(1.6,lateral(nxt)))
        # 已发生的机器人移动用来预测玩家反应。未来的机器人动作只能作为复盘标签。
        own = side(((bx-prev[3])*rx+(bz-prev[4])*rz)/dt,.85)
        response = side((nxt[3]-bx)*rx+(nxt[4]-bz)*rz,.16)
        reward = None
        if None not in (hp,bot_hp,nxt[10],nxt[11]):
            reward = max(-1.,min(1.,(hp-nxt[10]-bot_hp+nxt[11])/25))
        out.append((key,dx,side(dx,.16),int(nxt[6]>shots),side(projected(nxt),.12),nxt[9],own,response,reward))
        due=t+.12
    return out


def fit(samples):
    # 逐层回退。精确状态不足时，使用相同移动方向的旧记录；蹲姿单独统计有效分母。
    buckets=[[] for _ in range(BINS)]
    for s in samples:
        buckets[s[0]].append(s)
    result=[]
    for k,bucket in enumerate(buckets):
        group=bucket
        if len(group)<8:
            group=[s for s in samples if s[0]%6==k%6 and s[0]//36==k//36]
        if len(group)<8:
            group=[s for s in samples if s[0]%3==k%3]
        n=len(group)
        stance=[s[5] for s in group if s[5] is not None]
        def avg(i,value):
            return sum(s[i]==value for s in group)/max(n,1)
        result.append(dict(count=n,exact=len(bucket),dx=sum(s[1] for s in group)/max(n,1),
                           left=avg(2,0),right=avg(2,2),fire=avg(3,1),
                           leanLeft=avg(4,0),leanRight=avg(4,2),crouchCount=len(stance),
                           crouch=sum(v>=.5 for v in stance)/max(1,len(stance))))
    return result


def joint_fit(samples):
    """按双方移动、距离和开火迹象统计反应。相邻情境共用数据，避免细分后样本太少。"""
    cells=[[] for _ in range(36)]
    outcomes=[[] for _ in range(36)]
    for s in samples:
        base=(s[0]%6 + 6*(s[0]//36))*3
        cells[base+s[6]].append(s)
        if s[8] is not None:
            outcomes[base+s[7]].append(s[8])
    return [dict(n=len(c),dx=sum(s[1] for s in c)/max(1,len(c)),
                 fire=sum(s[3] for s in c)/max(1,len(c)),
                 trials=len(scores),utility=sum(scores)/(len(scores)+10))
            for c,scores in zip(cells,outcomes)]


def live_report(path):
    """使用 Unity 在当时实际作出的预测，不能用已经看过本局的模型重算成绩。"""
    with path.open(encoding="utf-8-sig",newline="") as stream:
        rows=csv.DictReader(stream)
        if not {"sentry_checks","sentry_live_mae","sentry_base_mae"}.issubset(rows.fieldnames or []):
            return None
        last=None
        for row in rows:
            last=row
        if not last or not int(last["sentry_checks"]):
            return None
        return dict(name=path.name,checks=int(last["sentry_checks"]),
                    baseline=number(last["sentry_base_mae"]),corrected=number(last["sentry_live_mae"]))


def forecast(folder, games, output, cache):
    # 缓存每局的短时窗口。每次按文件名重组，新旧局各算一次，不重复增加样本。
    import json
    try:
        previous=json.loads(cache.read_text(encoding="utf-8"))
    except (OSError,ValueError):
        previous={}
    current={}
    batches=[]
    for game in games:
        name=game["name"]
        path=folder/name
        try:
            stat=path.stat()
            stamp=[2,stat.st_size,stat.st_mtime_ns]
            entry=previous.get(name,{})
            if entry.get("stamp")!=stamp:
                entry=dict(stamp=stamp,rows=windows(path),live=live_report(path))
            current[name]=entry
            if entry["rows"]:
                batches.append(entry["rows"])
        except (ValueError,KeyError,TypeError,OSError,csv.Error) as error:
            print("跳过预测样本",name,error)
    samples=[s for batch in batches for s in batch]
    profile=dict(version=1,horizon=HORIZON,games=len(batches),samples=len(samples),
                 crouchSamples=sum(s[5] is not None for s in samples),bins=fit(samples),joint=joint_fit(samples))
    # 按整局时间顺序留出最后 20% 评估，避免同一局的相邻帧泄漏到验证集。
    if len(batches)>=6:
        split=int(len(batches)*.8)
        train=[s for b in batches[:split] for s in b]
        test=[s for b in batches[split:] for s in b]
        bins=fit(train)
        prior=sum(s[3] for s in train)/len(train)
        profile["validation"]=dict(games=len(batches)-split,windows=len(test),
            lateralMAE=sum(abs(s[1]-bins[s[0]]["dx"]) for s in test)/len(test),
            stationaryMAE=sum(abs(s[1]) for s in test)/len(test),
            fireBrier=sum((s[3]-bins[s[0]]["fire"])**2 for s in test)/len(test),
            constantBrier=sum((s[3]-prior)**2 for s in test)/len(test))
    reports=[e["live"] for e in current.values() if e.get("live")]
    total=sum(r["checks"] for r in reports)
    report=dict(games=len(reports),checks=total,rounds=reports)
    if total:
        for field in ("baseline","corrected"):
            report[field]=sum(r["checks"]*r[field] for r in reports)/total
    save(output/"live_learning.json",report)
    save(cache,current)
    save(output/"prediction.json",profile)
    print("动向预测",profile["games"],"局",len(samples),"条，含蹲姿",profile["crouchSamples"])
    return profile

