# FPS 算法修改指南

建议先改 MovementAlgorithm.cs。Play 时从 FPSRange.Step 进入每帧逻辑。PlayerControls.Read 读取按键，PlayerMovement 处理角色碰撞，RangeWeapon 负责射线、音效和动画。这里的类由代码直接调用，无需挂到场景。

| 想改的效果 | 入口 | 输入和结果 |
| --- | --- | --- |
| 走路、跑步、跳跃 | MovementAlgorithm.Displacement | direction 为世界方向，speed 为配件修正后的米/秒，dt 为秒。返回本帧位移，外部不会再乘 dt |
| 灵敏度和 Q/E 探头 | LookAlgorithm.MouseDelta、LeanOffset、Roll | 鼠标增量换算成角度，探头位置用局部坐标，墙面检测会限制实际偏移 |
| 连射、空仓和手动换弹 | FireControl.Tick | 每帧返回 None、Shot 或 Reloaded。Progress 给动画提供换弹进度 |
| 枪口上跳、随机偏移和回正 | RecoilAlgorithm.Fire、Tick | Fire 收到两个随机样本，Tick 返回叠加了鼠标压枪的角度增量。先判定命中，再施加后坐力 |
| 配件叠加 | StatFormula.Calculate | 基础、预览和实战共用。射速为发/分钟，开镜时间为毫秒，换弹时长为秒 |
| 倒计时、命中、胜负 | RoundRules.Advance、Hit | 时间耗尽优先。达到目标分数时结束，否则每清完一组靶子刷新一次 |

## 第一个练习

给 MovementAlgorithm 增加一个 Vector3 horizontal 字段，Reset 时清零。在 Displacement 中用 Vector3.MoveTowards 让 horizontal 每帧向目标水平速度靠近，最大变化量为加速度乘 dt。返回水平速度和竖直速度之和乘 dt。保持重力和跳跃逻辑不变。

测试时比较直走、斜走、松键、跳跃落地和重新开局。斜走不应额外加速，重开后不应继承上局速度。需要让惯性在撞墙后消失时，可从 PlayerMovement 传入 motor.velocity 作为上一帧的实际速度。
