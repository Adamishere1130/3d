# FPS 代码入口

| 文件 | 修改内容 |
| --- | --- |
| PlayerControls.cs | 键盘和鼠标绑定 |
| DuelBrain.cs | 单挑机器人每帧选择哪些动作 |
| RangePilot.cs | 自动打靶决策 |
| ActorActions.cs | 共用指令 ActionInput、移动、探头、视角、瞄准、射击、换弹、改装和受伤 |

三种输入都交给 ActorActions.Tick(input, dt)。每帧每个角色只执行一次。下面是写在 DuelBrain.Read 里的决策示例，返回 command 后游戏会自动执行。

```csharp
command.Move = Vector3.right;    // D
command.Lean = -1;               // Q
command.Aim = visible;           // 鼠标右键
command.Fire = visible && !loading && reaction <= 0 && pause <= 0;
command.Reload = actor.Gun.Ammo == 0;
```

输入对象会重复使用，松开按键时也要写入 false 或 0。Look 是鼠标增量，两边都乘以相同的 Sensitivity。

单挑双方各有一个 Loadout。玩家通过面板选件，机器人通过 DuelPolicy.Equip 读取推荐，两者都调用 ActorActions.Equip 和 StatFormula.Calculate。基础数值相同，最终属性取决于各自的配件。每人的生命值、弹量、后坐力和冷却独立。改基础伤害看 ActorActions 的常量，改基础速度和灵敏度看 FPSRange 的 Inspector。共用运动、射速和后坐力的公式在 Algorithms 目录。RangeWeapon 和 DuelRobot 分别负责第一人称和第三人称表现。

1v1 学习战术和五个槽位的配件选择。单独的自动打靶模式保留原来的配装探索，退出时会恢复玩家配件。
