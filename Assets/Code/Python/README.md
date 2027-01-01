## 当前玩法

- PLAYER VS BOT 由玩家操作第一人称角色。按 T 改枪。
- BOT VS BOT 从 A 的第一人称观战。两边各用独立的 DuelBrain 和网络实例。Unity 编辑器中自动循环，Esc 暂停后点 MAIN MENU 停止。
- 真人单挑原始记录存到 Assets/Data/DuelRounds。自战存到 Assets/Data/SelfPlayRounds，机器人档案在 RobotLearning/Robot/SelfPlayRounds。自战两边的决策分别计奖，合并成一次更新，不进入玩家习惯预测。Rounds、AutoRounds 仅保留旧数据。

# FPS 本地训练入门

在 Unity 里双击此文件夹的 Python 文件会使用已配置的 VS Code 或 Visual Studio。在 Unity 的 Project 窗口中打开 Assets/Code/Python，从 algorithm.py 开始。也可用 Tools → FPS → Select Python algorithm 定位。文中的路径均相对项目根目录。工程已经安装独立的 Python 环境，打开 Unity 就能同步数据。所有 CSV 和模型都留在本机。

## 先跑一局

1. 在 FPSRange 选择 PLAYER VS BOT 录制玩家对局，选择 BOT VS BOT 录制机器人自战。
2. 结束对局时编辑器启动独立 Python 进程，重新打开工程时补同步。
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

### 单挑学习

选择 1v1 后，完整单挑局保存在 Assets/Data/DuelRounds。结束时 TrainingBridge 启动 pipeline.py，duel_learning.py 读取每局数据，输出 Assets/Data/Processed/Duel/policy.json。只在编辑器中自动运行，不需要开启 TRAINING_ENABLED。中途退出只保存，不计分。旧版没有机器人配置，仍可计算玩家习惯。缓存 Python/output/duel_v1.json 可重建。

profile 是最近最多 80 局的加权统计。moving 是移动时间占比，strafe 和 bias 是左右移动输入强度和偏向，push 是进入场地 z 大于 3 区域的时间占比，lean 是探头占比。ads 是完全开镜的射击占比，automatic 是相邻枪间隔小于 0.24 秒的比例，accuracy 是命中率。没有开枪的局不计入射击偏好。

单挑双方基础数值相同，各自独立配装。DuelPolicy.cs 的 style 0、1、2 分别对应侧移、守角和短停变向。results 统计三种打法。所有完整记录用于分析习惯，duel_rules 为 2 或 3 的对局参与战术评分。评分由习惯匹配、相似对局表现和探索奖励共同决定。机器人胜局加 0.7，血量差贡献 0 到 0.3。得分不是胜率。策略开局时固定，只通过游戏内视线判断目标。连续重开时最多额外等 12 秒，超时使用上次结果。

手感调节可查看 Algorithms/MovementAlgorithm.cs 的加速度，ActorActions.cs 的 LookGain 和开镜时长，Algorithms/RecoilAlgorithm.cs 的连射曲线，以及 WeaponMotion.cs 的枪身惯性。


### 单挑独立改枪

TrainingBridge 每次同步时把可用配件的资源名和游戏属性导出到 Python/output/duel_parts.json。duel_learning.py 的 preference 根据玩家习惯和配件属性估计起始分，select_parts 再按相似对局的实战表现和尝试次数逐槽选择。每局可能保留原件。评分是历史关联，不能单独证明某件配件导致胜负。

策略的 parts 按瞄具、枪口、握把、弹匣、侧导轨排列，equipment 给出名称，part_results 给出各候选件的评分、试用次数和胜局数。DuelPolicy.Equip 通过共用函数装配，不会写入玩家偏好。找不到推荐时使用该槽位的第一个选项。CSV 中 duel_rules 为 3 的单挑记录用 sentry_parts 保存机器人实际装备，旧记录不计入单件胜负。


## 单挑机器人的独立学习档案

在 Unity 编辑器中，每局结束后先关闭原始 CSV，再将它复制到 Assets/Data，立即启动一次独立 Python 进程。可正常关闭编辑器，电脑需要保持运行。重新打开工程时自动扫描补漏。也可以从 Tools → FPS → Sync rounds and train 手动同步。

- Assets/Data/RobotLearning/Player 和 Robot 用同名文件对齐双方。单挑看 DuelRounds，机器人自战看 SelfPlayRounds。旧版缺少的列不会补造。
- index.json 记录来源、结局、帧数和是否有机器人动作。training.json 的 samples 是每局双方可用样本数，reinforced 只列参加过强化学习的对局。
- 走位与开镜每 0.24 秒抽取可见时的样本，双方分别求均值再合并。退出、重开、回菜单只用于辅助学习。完整且带决策概率的单挑才有胜负奖励，generation 仍按原强化学习和目录迁移规则计数。
- Python/output/duel_network.json 保存权重及去重清单。不要单独删除它。Unity 下局从 Assets/Data/Processed/Duel/policy.json 读取策略。查看 Python/output/last.log 末尾的 SYNC_OK 确认同步成功。
- 强制杀进程或断电可能导致末局缺失结束标记，不能恢复未写入的动作。发布版只本地记录。


## 新旧数据混合学习

双方通过 ActorActions.Tick 更新移动、触发开火并结算一次部位伤害。机器人决定输入时可以查询身体能力，仍要经过共用执行函数。

- 数据按列名读取。新增列或重排列不影响已知输入。旧记录缺少部位状态时关闭伤势输入，缺少决策概率时只参加能验证的统计或动作学习。修改字段单位、名称、枚举语义或动作空间时需要显式迁移。
- 基础网络继续使用 20 个输入，伤势额外使用 7 个输入。旧模型没有 injuryWeights 时按零贡献处理。推理只读取角色自己的伤势。若修改部位血量上限，同步更新 robot_memory.MAX_HP 并区分适用的历史版本。
- 升级时联合复习一次已归档动作。每局有效新样本按 75% 当前、25% 历史进行辅助学习，历史分段轮选最多 8 局。强化学习按 done 清单只给一次奖励。generation 记录强化学习版本，辅助复习不增加代数。
- RobotLearning/training.json 的 replay.initial 表示首次复习的归档局数，updates 表示后续动作更新次数，last 是最近复习的文件名。学习使用真实对局，效果应结合多局命中率及胜率判断。


## 下一步动向预测

单挑结束时 prediction.py 统计有连续视野的历史片段。根据最近约 0.1 秒横移速度、距离、可见探头、蹲姿和开火迹象，预测约 0.24 秒后的横向位移、左右探头、蹲姿及这段时间内的射击概率。左右以观察者为准。旧记录缺少蹲姿时不计入该项分母。

在 Assets/Data/Processed/Duel/prediction.json 查看分析。bins 对应不同状态，exact 是直接样本量，count 包括回退样本。validation 用最后约 20% 有效对局作时间留出测试。横移平均绝对误差以米为单位，射击概率使用 Brier 分数，两者越低越好。生产策略随后用全部有效对局生成。

按住左 Ctrl 下蹲。双方使用同一姿态函数。机器人只根据可见信息更新预测，遮挡后最多 0.14 秒内尝试一发提前枪，0.18 秒后清除预测。实际开火仍受弹量、角度、冷却和遮挡限制。


## 单局实时纠偏

LiveLearning 在 Unity 内运行，不需要每帧启动 Python。每次连续观察约 0.1 秒后产生一个预测，约 0.24 秒后才用可见结果计算误差。横移以预测时的观察方向为准，开火看窗口内是否开过枪，探头和蹲姿取窗口终点。丢失视野、帧间隔过长或结束时不结算未完成的窗口。

prediction.json 的 joint 有 36 组，分别对应玩家横移、距离、最近射击和机器人自身横移的组合。预测只用已经发生的动作。战术评分根据后续双方掉血差，比较向左、小幅移动、向右的表现。样本少时向中性分数收缩。走位选择仍受掩体、寻路、伤势和网络采样约束。

单局修正只在当前对战生效。跨局由 Python 从双方真实动作和结果重算，不重复奖励。旧记录缺少视野或坐标时只参加原先适用的分析。Assets/Data/Processed/Duel/live_learning.json 按已完成对局汇总横移误差，baseline 为本局修正前，corrected 为修正后，单位米，越低越好。没有有效新对局时不显示平均值。原始 CSV 的 sentry_checks 递增代表又完成了预测核对。


## 机器人循环训练

在 Unity 编辑器中点 BOT VS BOT / AUTO TRAIN。每局结束将双方决策合并训练一次。训练进程把已训练文件名和新参数一起原子写入策略。Unity 核对文件名、代数和推理测试向量，下一局才会开始。双方从同一份权重各自采样和决策。

自战更新 PLAYER VS BOT 使用的共享网络。真人习惯、真人复盘与胜率仍只统计 DuelRounds。自战训练跳过重复生成真人报告。机器人自战记录和旧局都保留，长时间运行会持续占用硬盘。

战斗中 Esc 暂停，选择 MAIN MENU 结束循环。等待时点 STOP 或按 Esc 回菜单，已提交的 Python 训练可继续完成。等待超过 45 秒会出现重试入口，请检查 Python/output/last.log。返回主菜单恢复原来的后台运行设置。发布版没有编辑器的 Python 桥接，仍为单局观战。
