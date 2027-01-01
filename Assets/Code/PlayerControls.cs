using UnityEngine;
using UnityEngine.InputSystem;

// 玩家只绑定按键。isPressed 表示按住，wasPressedThisFrame 表示刚按下。
internal sealed class PlayerControls : ActionInput
{
    public bool Attachments, Pause, Restart;

    public void Read()
    {
        var k=Keyboard.current;
        var m=Mouse.current;
        // 移动、冲刺、跳跃、探头
        Move=k==null ? Vector3.zero : new Vector3(k.dKey.ReadValue()-k.aKey.ReadValue(),0,
            k.wKey.ReadValue()-k.sKey.ReadValue()).normalized;
        Sprint=k?.leftShiftKey.isPressed==true;
        Crouch=k?.leftCtrlKey.isPressed==true;
        Jump=k?.spaceKey.wasPressedThisFrame==true;
        Lean=k==null ? 0 : k.eKey.ReadValue()-k.qKey.ReadValue();

        // 视角和武器
        Look=m?.delta.ReadValue() ?? Vector2.zero;
        Aim=m?.rightButton.isPressed==true;
        Fire=m?.leftButton.isPressed==true;
        Reload=k?.rKey.wasPressedThisFrame==true;
        Light=k?.fKey.wasPressedThisFrame==true;

        // 本地界面
        Attachments=k?.tKey.wasPressedThisFrame==true;
        Pause=k?.escapeKey.wasPressedThisFrame==true;
        Restart=k?.enterKey.wasPressedThisFrame==true;
    }
}
