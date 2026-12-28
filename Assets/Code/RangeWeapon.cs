using UnityEngine;

internal sealed class RangeWeapon
{
    public const int Capacity = 12;
    public int Ammo { get; private set; }
    public int Shots { get; private set; }
    public float Kick { get; private set; }
    public bool Reloading => reload > 0;
    const float Duration = 2.05f;
    readonly ReloadRig rig;
    readonly WeaponMotion motion = new();
    readonly CharacterController body;
    public float Aim => zoom;
    public AttachmentSystem Optics { get; }
    readonly Camera view;
    readonly Transform gun, flash;
    readonly WeaponAudio audio;
    float reload, cooldown;
    bool waitForRelease;

    public RangeWeapon(Camera camera, Transform model, Transform muzzle, WeaponAudio sound)
    {
        view = camera;
        body = camera.GetComponentInParent<CharacterController>();
        gun = model;
        Optics = new AttachmentSystem(gun,"TopRail");
        rig = new ReloadRig(gun);
        flash = muzzle;
        audio = sound;
    }

    public void Reset()
    {
        Ammo = Capacity;
        Shots = 0;
        reload = cooldown = Kick = 0;
        motion.Reset(); zoom = 0; view.fieldOfView = 72;
        Pose(false);
    }

    public void HoldFire()
    {
        waitForRelease = true;
        flash.gameObject.SetActive(false);
    }

    public Transform Tick(PlayerControls input, float dt)
    {
        Transform target = null;
        if(!input.Fire) waitForRelease = false;
        cooldown -= dt;
        Kick = Mathf.Max(0, Kick - dt * 9);
        if(Reloading)
        {
            reload -= dt;
            if(!Reloading) { rig.Commit(); Ammo = Capacity; }
        }
        else if(Ammo == 0 || (input.Reload && Ammo < Capacity)) reload = Duration;
        else if(input.Fire && !waitForRelease && cooldown <= 0)
        {
            Ammo--;
            Shots++;
            cooldown = .125f;
            Kick = 1;
            audio.Play(false);
            if(Physics.Raycast(view.transform.position, view.transform.forward, out var hit, 80))
                target = hit.transform;
        }
        motion.Tick(body,dt);
        Pose(input.Aim);
        return target;
    }

    public void Preview(bool show)
    {
        zoom=0;
        view.fieldOfView=72;
        if(!show) { Pose(false); return; }
        HoldFire();
        gun.localPosition=new(.14f,-.105f,.54f);
        gun.localRotation=Quaternion.Euler(-6,-54,-12);
        rig.Pose(0,0);
    }

    float zoom;
    void Pose(bool aim)
    {
        zoom = Mathf.MoveTowards(zoom, aim && !Reloading ? 1 : 0, Time.deltaTime * 6);
        float t = Mathf.SmoothStep(0,1,zoom);
        float progress = Reloading ? 1-reload/Duration : 0;
        float tilt = ReloadRig.Blend(progress,0,.2f)-ReloadRig.Blend(progress,.8f,1);
        view.fieldOfView = Mathf.Lerp(72,Optics.Active.aimFov,t);
        gun.localPosition = Vector3.Lerp(new(.128f,-.195f,.504f),Optics.Active.eye,t)
            + new Vector3(.006f*tilt,.09f*tilt,-Kick*.036f);
        gun.localRotation = Quaternion.Euler(-Kick*4-tilt*5,-7*(1-t)-tilt*19,-tilt*31);
        motion.Apply(gun,t,tilt);
        rig.Pose(progress,Kick);
        flash.gameObject.SetActive(Kick>.65f);
    }
}










