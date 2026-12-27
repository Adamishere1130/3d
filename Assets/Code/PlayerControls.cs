using UnityEngine;
using UnityEngine.InputSystem;

internal sealed class PlayerControls
{
    public Vector2 Look;
    public Vector3 Move;
    public bool Aim, Fire, Reload, Jump, Sprint, Pause, Restart;

    public void Read()
    {
        var k = Keyboard.current;
        var m = Mouse.current;
        Look = m?.delta.ReadValue() ?? Vector2.zero;
        Aim = m != null && m.rightButton.isPressed;
        Fire = m != null && m.leftButton.isPressed;
        Move = k == null ? Vector3.zero : new Vector3(
            k.dKey.ReadValue()-k.aKey.ReadValue(), 0,
            k.wKey.ReadValue()-k.sKey.ReadValue()).normalized;
        Reload = k != null && k.rKey.wasPressedThisFrame;
        Jump = k != null && k.spaceKey.wasPressedThisFrame;
        Sprint = k != null && k.leftShiftKey.isPressed;
        Pause = k != null && k.escapeKey.wasPressedThisFrame;
        Restart = k != null && k.enterKey.wasPressedThisFrame;
    }
}

