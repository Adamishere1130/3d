using UnityEngine;

internal sealed class PlayerMovement
{
    readonly CharacterController motor;
    readonly Transform eyes;
    float pitch, vertical;

    public PlayerMovement(CharacterController body, Transform camera)
    {
        motor = body;
        eyes = camera;
    }

    public void Reset()
    {
        motor.enabled = false;
        motor.transform.SetPositionAndRotation(new(0,.02f,-3),Quaternion.identity);
        motor.enabled = true;
        eyes.localRotation = Quaternion.identity;
        pitch = vertical = 0;
    }

    public void Tick(PlayerControls input, float speed, float sensitivity, float dt)
    {
        var delta = input.Look * sensitivity * (input.Aim ? .55f : 1f);
        motor.transform.Rotate(0,delta.x,0);
        pitch = Mathf.Clamp(pitch-delta.y,-85,85);
        eyes.localRotation = Quaternion.Euler(pitch,0,0);
        if(motor.isGrounded) vertical = input.Jump ? 7 : -2;
        vertical -= 20 * dt;
        var velocity = motor.transform.TransformDirection(input.Move) * speed;
        motor.Move((velocity * (input.Sprint ? 1.6f : 1f) + Vector3.up * vertical) * dt);
    }
}

