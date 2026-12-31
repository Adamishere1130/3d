# FPS 本地训练入门

在 Unity 里双击此文件夹的 Python 文件会使用已配置的 VS Code 或 Visual Studio。在 Unity 的 Project 窗口中打开 Assets/Code/Python，从 algorithm.py 开始。也可用 Tools → FPS → Select Python algorithm 定位。文中的路径均相对项目根目录。工程已经安装独立的 Python 环境，打开 Unity 就能同步数据。所有 CSV 和模型都留在本机。

## 先跑一局

1. 在 FPSRange 中点 START。开始后每个实际游戏帧记录一次，暂停和改枪只产生时间标记。每局一个 CSV。结束后自动归档到 Assets/Data/Rounds。原件保留在 Application.persistentDataPath 下的 Rounds 目录，删除归档副本后下次同步仍会从原件恢复。
2. 获胜、超时、返回菜单、重开或正常退出时，RoundRecorder 关闭文件。编辑器中的 TrainingBridge.cs 排队运行 Assets/Code/Python/pipeline.py。Unity 编辑器关闭时不会启动 Python，下次打开会重新扫描。
3. 查看 Assets/Data/Processed/dataset.json。folder 是原始目录，rounds 是第二版有效样本清单，legacy_history 是旧局的统计。C# 读取清单里的局数、训练帧数和总命中率，在 Tools → FPS → Show round stats 中查看。缺少结束标记、空局或数据异常的文件跳过，原因见 Python/output/last.log。
4. 在 Unity 的 Tools → FPS 菜单里，Sync rounds and train 可以手动同步，Open training folder 能定位到代码。发布的游戏只记录 CSV，不需要安装 Python。

## 自己写算法

在 algorithm.py 的 train(rounds) 里实现你自己的算法。准备好后，将 TRAINING_ENABLED 改为 True 并保存。编辑器会检查 Assets/Code/Python 目录顶层的 .py 文件，连续保存会合并。请只放自己信任的代码。训练未结束时新请求排队，不同时启动第二个训练进程。每次调用会重新读入全部有效对局，是否继续上次训练由你决定。

每一局是一个字典。name 是 CSV 名，result 的 won、lost、menu、restart、exit 表示不同结束原因。要只用自然结束的局，可以在训练入口按 result 筛选 won 和 lost。shots、hits 和 seconds 是整局结果，不要当成当前帧输入。x 和 y 是同长度的 CPU float32 张量，x[i] 对应 y[i]。数据集很大时可改用 data_loader.load_rounds 逐局读取。

```python
# 这两行可放入 train 内查看张量维度。不会替你定义网络或损失函数。
for game in rounds:
    print(game["name"], game["x"].shape, game["y"].shape)
```

训练和验证建议按整局划分。同一局相邻帧高度相似，随机打散后分到两边容易高估效果。不同帧率会产生不同数量的样本，可以结合 dt_s 设计采样或权重。布尔值转换为 0 或 1，其他列保留原始单位。需要的标准化应写入模型 forward，确保 C# 使用相同变换。

## 数据怎样对应

每一行先从场景读取当前状态，再执行键鼠操作，最后记录游戏结果。记录的是上一帧结束后的可观察状态。输入的准确顺序见 data_loader.py 的 FEATURES 与 PlayerModel.cs 中的 Columns。修改列时两端要一起更新并升级 CSV 版本。

| 输入组 | 含义 |
| --- | --- |
| dt_s、before_x/y/z、vx/vy/vz | 帧时长（秒）、世界位置（米）、速度（米每秒） |
| before_yaw、before_pitch、before_grounded、before_lean_m | 左右朝向和俯仰（度）、是否落地、相机局部横向偏移（米） |
| before_ammo、before_reload、before_zoom、capacity | 帧前余弹、是否在装填、开镜进度、弹匣容量 |
| active_count、visible_count、has_target | 场上目标数、中心在画面内且射线无遮挡的数量、是否有可见目标 |
| relative_x/y/z、distance_m | 最靠近准星的可见靶心相对相机的位置与距离，正方向为右、上、前 |
| error_yaw_deg、error_pitch_deg | 水平和垂直角度误差，正数代表右侧或上方。无目标时距离与误差填零，先判断 has_target |
| optic_id、muzzle_id、grip_id、mag_id、side_id | 五个槽位在各自清单中的下标，从 0 开始。添加或重命名配件会改变排序，合并不同版本数据时要核对 |
| rpm、recoil_pct、horizontal_pct、mobility_pct、ads_ms、reload_s、fov_deg、sensitivity | 射速、垂直和横向后坐、机动性、开镜毫秒、换弹秒数、视野角和灵敏度 |

动作 10 列依次为 move_x、move_z、sprint、jump、lean、mouse_dx、mouse_dy、aim、trigger、reload_key。移动方向已经归一化，lean 为 -1、0 或 1。鼠标是本帧原始位移，jump 和 reload_key 是按下瞬间，其他开关是按住状态。没有把命中结果作为输入。

focus_id 是操作前最靠近准星的可见靶子，target_id 是动作后实际打中的靶子。-1 表示没有对应目标。event 为 hit 或 miss 才代表实际开枪。step 是局内游戏帧编号，time_s 不包含暂停时间。CSV 中 x、y、z、ammo、shots、hits 等是执行动作后的结果。

## 模型交给 Unity

train 返回 torch.nn.Module，接收 [1,37] 的 float32，返回 [1,10] 的有限 float32 数值。输出顺序与 ACTIONS 一致。框架导出 ONNX opset 15，建议使用 Unity Inference Engine 支持的算子。算法设计、损失函数和如何解释输出值都留给你。

Python 成功输出 Python/output/PlayerAI.onnx 后，TrainingBridge 先用临时资源执行一次推理，通过后导入 Assets/Resources/Models/PlayerAI.onnx。手工导出的文件可用 Tools → FPS → Import trained ONNX。正式模型在新一局首次请求时加载。FPSRange.PredictActions() 只返回预测数组，无模型或不在游戏中返回 null。它不会替玩家按键，默认也不会每帧占用推理时间。临时验证通过只代表接口可用，不代表模型预测准确。

## 本机环境与排错

当前 Windows 环境为 Python 3.13 和 CPU 版 PyTorch。手动运行时，在项目根目录的 PowerShell 执行下面命令。仅读数据时保持算法开关为 False。

```powershell
.\Python\.venv\Scripts\python.exe -B Assets/Code/Python/pipeline.py --rounds "Assets/Data/Rounds"
```

换电脑时在同一目录执行 python -m venv Python/.venv，再执行 .\Python\.venv\Scripts\python.exe -m pip install -r Assets/Code/Python/requirements.txt。训练失败先看 Python/output/last.log 和 Unity Console。开关打开但 train 尚未完成时，NotImplementedError 是预留的提醒。

## 自动复盘

每局结算后，TrainingBridge 触发 pipeline.py，analysis.py 从已完成的 CSV 计算移动、命中和换弹统计。无需开启模型训练。Unity 中点 Tools → FPS → Open analysis report，或用浏览器打开 Assets/Data/Processed/report.html。报告已打开时请刷新浏览器。analysis.json 提供 C# 读取的汇总。

数字按钮代表本局开枪次序。点击任意枪号或地图圆点查看当时位置。移动分组依据开枪时是否有方向输入，不等于实际位移。轨迹用 X、Z 的水平距离累加。旧版样本按相邻时间差估算动作时长，开镜进度是帧末值。新版使用帧前进度和当帧时长。只统计已完成换弹。只看未中可以逐一定位失误，但单局数据无法确定脱靶原因。

## 自动试玩与长期保存

在主菜单选 START 自己玩，选 BOT / 1 ROUND 自动打一局，选 BOT LOOP 连续自动试玩。机器人每局重新选择走位点，按目标可见性转向，瞄准、开火并换弹。连续模式在结算后倒计时三秒，若 Python 尚未处理本局则显示 LEARNING，最多再等十二秒，结算时按 Esc 可退出。两种模式都使用同一套命中、后坐力和换弹规则。Esc 暂停，STOP BOT / MAIN MENU 返回首页，Enter 或 TRY AGAIN 按当前模式重新开局。

自动局保存在 Assets/Data/AutoRounds，通过 Tools → FPS → Open auto play report 查看。玩家目录和训练输入仍为 Assets/Data/Rounds。自动试玩不依赖训练好的模型。原始 CSV 每局一个文件，无自动清理上限。报告的最近 20 局只限制表格，顶部选择器可以切换更早的记录。磁盘容量有限，请定期备份。

### 机器人怎样做决定

缺少有效策略时，RangePilot.Equip 在开局前逐槽试算。远靶比例、上一局机器人脱靶率、时间压力和预计换弹次数影响配件评分。每槽收益不足 1 分就不换。SWAP 后面显示更换数量，KEEP KIT 表示保留。机器人模式中按 T 的手动调整同样只在本次试玩期间生效。返回主菜单会恢复玩家配装。

RangePilot.Read 每帧更新动作。MOVE + HIP 是移动腰射，HOLD + HIP 是停步腰射，HOLD + ADS 是停步开镜，REPOSITION 表示寻找新视线，RELOAD 表示换弹。根据距离、转向误差和剩余时间切换。若余弹足以完成剩余目标，就不提前装填。每帧动作由 C# 执行，Python 在局间学习。

### 逐局学习

在 Unity 编辑器内选择 BOT LOOP 即可。无需开启玩家的 TRAINING_ENABLED。bot_learning.py 使用 UCB 多臂老虎机算法，为均衡、快速、稳健三种打法和均衡、轻量、稳定三套装备的九种组合打分。打法会改变换靶反应、移动速度、开镜和停步距离、稳定等待时间。KITS 的五个编号依次对应瞄具、枪口、握把、弹匣、侧导轨。

胜局得 60 分，加最多 20 分命中率和 20 分速度奖励。超时按进度最多给 45 分。先试不同组合，之后用平均分和样本数决定是否继续探索。偶尔试出较差成绩是正常的。HUD 的 N 是已学习局数，TEST 是探索，BEST 是选用当前高分组合。配置和统计保存在 Assets/Data/Processed/Auto/policy.json。每次同步按现有 CSV 重新统计，同一文件只计一次。Python/output/bot_history.json 是解析缓存。

只有带打法标记、实际配件全局一致且正常结算的机器人局才计分。提前结束或缺少标记的旧局只保留复盘。若要手动更新，在 Tools → FPS 选择 Sync rounds and train。发布版仅记录 CSV，自动学习由 Unity 编辑器启动。

### 单挑学习

选择 1v1 后，完整单挑局保存在 Assets/Data/DuelRounds。结束时 TrainingBridge 启动 pipeline.py，duel_learning.py 读取每局数据，输出 Assets/Data/Processed/Duel/policy.json。只在编辑器中自动运行，不需要开启 TRAINING_ENABLED。中途退出只保存，不计分。旧版没有机器人配置，仍可计算玩家习惯。缓存 Python/output/duel_v1.json 可重建。

profile 是最近最多 80 局的加权统计。moving 是移动时间占比，strafe 和 bias 是左右移动输入强度和偏向，push 是进入场地 z 大于 3 区域的时间占比，lean 是探头占比。ads 是完全开镜的射击占比，automatic 是相邻枪间隔小于 0.24 秒的比例，accuracy 是命中率。没有开枪的局不计入射击偏好。

单挑双方基础数值相同，各自独立配装。DuelPolicy.cs 的 style 0、1、2 分别对应侧移、守角和短停变向。results 统计三种打法。所有完整记录用于分析习惯，duel_rules 为 2 或 3 的对局参与战术评分。评分由习惯匹配、相似对局表现和探索奖励共同决定。机器人胜局加 0.7，血量差贡献 0 到 0.3。得分不是胜率。策略开局时固定，只通过游戏内视线判断目标。连续重开时最多额外等 12 秒，超时使用上次结果。

手感调节可查看 Algorithms/MovementAlgorithm.cs 的加速度，ActorActions.cs 的 LookGain 和开镜时长，Algorithms/RecoilAlgorithm.cs 的连射曲线，以及 WeaponMotion.cs 的枪身惯性。


### 单挑独立改枪

TrainingBridge 每次同步时把可用配件的资源名和游戏属性导出到 Python/output/duel_parts.json。duel_learning.py 的 preference 根据玩家习惯和配件属性估计起始分，select_parts 再按相似对局的实战表现和尝试次数逐槽选择。每局可能保留原件。评分是历史关联，不能单独证明某件配件导致胜负。

策略的 parts 按瞄具、枪口、握把、弹匣、侧导轨排列，equipment 给出名称，part_results 给出各候选件的评分、试用次数和胜局数。DuelPolicy.Equip 通过共用函数装配，不会写入玩家偏好。找不到推荐时使用该槽位的第一个选项。CSV 中 duel_rules 为 3 的单挑记录用 sentry_parts 保存机器人实际装备，旧记录不计入单件胜负。
