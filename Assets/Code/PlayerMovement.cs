using UnityEngine;

internal sealed class PlayerMovement
{
    readonly CharacterController motor;
    readonly Transform eyes;
    readonly Vector3 center;
    float pitch, vertical, lean;

    public PlayerMovement(CharacterController body, Transform camera)
    {
        motor = body;
        eyes = camera;
        center = eyes.localPosition;
    }

    public void Reset()
    {
        motor.enabled = false;
        motor.transform.SetPositionAndRotation(new(0,.02f,-3),Quaternion.identity);
        motor.enabled = true;
        eyes.localRotation = Quaternion.identity;
        eyes.localPosition = center;
        pitch = vertical = lean = 0;
    }

    public void Tick(PlayerControls input, float speed, float sensitivity, float dt)
    {
        var delta = input.Look * sensitivity * (input.Aim ? .55f : 1f);
        motor.transform.Rotate(0,delta.x,0);
        pitch = Mathf.Clamp(pitch-delta.y,-85,85);

        if(motor.isGrounded) vertical = input.Jump ? 7 : -2;
        vertical -= 20 * dt;
        var velocity = motor.transform.TransformDirection(input.Move) * speed;
        motor.Move((velocity * (input.Sprint ? 1.6f : 1f) + Vector3.up * vertical) * dt);
        Lean(input.Lean,dt);
    }

    void Lean(float direction,float dt)
    {
        const float reach = .41f;
        lean = Mathf.MoveTowards(lean,direction*reach,dt*2.45f);
        var body = motor.transform;
        var origin = body.TransformPoint(center);
        var offset = new Vector3(lean,-.055f*Mathf.Abs(lean)/reach,0);
        float distance = offset.magnitude;
        if(distance > .0001f && Physics.SphereCast(origin,.105f,body.TransformDirection(offset.normalized),
            out var hit,distance+.015f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            offset *= Mathf.Clamp01((hit.distance-.015f)/distance);
            lean = offset.x;
        }
        eyes.localPosition = center + offset;
        eyes.localRotation = Quaternion.Euler(pitch,0,-12*lean/reach);
    }
}



