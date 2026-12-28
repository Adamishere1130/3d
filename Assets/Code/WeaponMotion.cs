using UnityEngine;

// Visual motion only. The camera and shot ray stay on the player's aim.
internal sealed class WeaponMotion
{
    float stride, walk, run, strafe, breath;
    public void Reset() => stride = walk = run = strafe = breath = 0;

    public void Tick(CharacterController body, float dt)
    {
        var v = body.transform.InverseTransformDirection(body.velocity);
        float speed = body.isGrounded ? new Vector2(v.x,v.z).magnitude : 0;
        float blend = 1-Mathf.Exp(-11*dt);
        walk = Mathf.Lerp(walk,Mathf.Clamp01(speed/4.5f),blend);
        run = Mathf.Lerp(run,Mathf.InverseLerp(5.2f,7.8f,speed),blend);
        strafe = Mathf.Lerp(strafe,Mathf.Clamp(v.x/6,-1,1),blend);
        stride += Mathf.PI*dt*Mathf.Lerp(1.85f,2.95f,run)*Mathf.Clamp01(speed/4);
        breath += dt*1.95f;
    }

    public void Apply(Transform gun,float aim,float reload)
    {
        float strength=(1-.94f*aim)*(1-.87f*reload);
        float step=Mathf.Sin(stride);
        float rise=Mathf.Sin(2*stride-.8f);
        float amount=walk*(1+.8f*run);
        gun.localPosition += strength * new Vector3(
            .002f*Mathf.Sin(breath)+.011f*step*amount-.009f*strafe,
            .0024f*Mathf.Cos(breath*.85f)+.008f*rise*amount-.025f*run,
            -.005f*Mathf.Cos(2*stride)*amount-.02f*run);
        gun.localRotation *= Quaternion.Euler(strength*new Vector3(
            .75f*amount*Mathf.Cos(2*stride)+6*run,
            .8f*amount*Mathf.Cos(stride)-7*run,
            -1.35f*amount*step-3*strafe-9*run));
    }
}
