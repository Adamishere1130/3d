// FPS 键鼠入口。想改按键先看这里，想改跑速和跳跃高度再看 Algorithms/MovementAlgorithm.cs。
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

internal sealed class PlayerControls
{
    // 这些值记录同一帧的输入，其他脚本不用再次查询设备。
    public Vector3 Move;
    public Vector2 Look;
    public float Lean;
    public bool Sprint, Jump, Aim, Fire, Reload, Light, Attachments, Pause, Restart;

    // FPSRange.Update 每帧只调用一次。即使拔掉键鼠也会用零值覆盖上一帧的输入。
    public void Read()
    {
        var keyboard = Keyboard.current;
        ReadMovement(keyboard);
        ReadWeapon(keyboard, Mouse.current);
        ReadMenu(keyboard);
    }

    // 下面是所有移动按键。每个动作都有自己的函数，换键时只改对应的一行。
    void ReadMovement(Keyboard k)
    {
        Move = ReadDirection(k);
        Sprint = ReadSprint(k);
        Jump = ReadJump(k);
        Lean = ReadLean(k);
    }

    // 相反方向相减，所以同时按 A 和 D 会抵消。y 轴留给跳跃和重力。
    static Vector3 ReadDirection(Keyboard k)
    {
        if (k == null) return Vector3.zero;
        float x = Axis(k.aKey, k.dKey);
        float z = Axis(k.sKey, k.wKey);
        // normalized 将非零方向长度变为 1，避免 W+D 比单按 W 更快。
        return new Vector3(x, 0, z).normalized;
    }

    // 按住左 Shift 才冲刺。=> 表示直接返回右侧表达式的值。
    static bool ReadSprint(Keyboard k) => Held(k?.leftShiftKey);

    // 空格只在刚按下时触发一次。能否起跳由移动算法根据是否接地判断。
    static bool ReadJump(Keyboard k) => Pressed(k?.spaceKey);

    // Q 向左为 -1，E 向右为 1，两个都不按或同时按为 0。
    static float ReadLean(Keyboard k) => k == null ? 0 : Axis(k.qKey, k.eKey);

    // 鼠标移动量用两个数记录。?. 表示有设备才读取，?? 在设备缺失时提供默认值。
    void ReadWeapon(Keyboard k, Mouse mouse)
    {
        Look = mouse?.delta.ReadValue() ?? Vector2.zero;
        Aim = Held(mouse?.rightButton);
        Fire = Held(mouse?.leftButton);
        Reload = Pressed(k?.rKey);
        Light = Pressed(k?.fKey);
    }

    // 这里只记录按钮，打开页面或重开游戏由 FPSRange 处理。
    void ReadMenu(Keyboard k)
    {
        Attachments = Pressed(k?.tKey);
        Pause = Pressed(k?.escapeKey);
        Restart = Pressed(k?.enterKey);
    }

    // 共用的三种读法。键盘按键和鼠标按钮都属于 ButtonControl。
    static bool Held(ButtonControl key) => key != null && key.isPressed;
    static bool Pressed(ButtonControl key) => key != null && key.wasPressedThisFrame;
    static float Axis(ButtonControl negative, ButtonControl positive)
        => positive.ReadValue() - negative.ReadValue();
}
