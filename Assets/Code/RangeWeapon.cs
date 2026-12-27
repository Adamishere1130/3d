using UnityEngine;

internal sealed class RangeWeapon
{
    public const int Capacity = 12;
    public int Ammo { get; private set; }
    public int Shots { get; private set; }
    public float Kick { get; private set; }
    public bool Reloading => reload > 0;
    readonly Camera view;
    readonly Transform gun, flash;
    readonly WeaponAudio audio;
    float reload, cooldown;
    bool waitForRelease;

    public RangeWeapon(Camera camera, Transform model, Transform muzzle, WeaponAudio sound)
    {
        view = camera;
        gun = model;
        flash = muzzle;
        audio = sound;
    }

    public void Reset()
    {
        Ammo = Capacity;
        Shots = 0;
        reload = cooldown = Kick = 0;
        view.fieldOfView = 72;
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
            if(!Reloading) Ammo = Capacity;
        }
        else if(Ammo == 0 || (input.Reload && Ammo < Capacity)) reload = 1.15f;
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
        Pose(input.Aim);
        return target;
    }

    void Pose(bool aim){
        view.fieldOfView=Mathf.MoveTowards(view.fieldOfView,aim?46:72,Time.deltaTime*180);
        gun.localPosition=new(aim?0:.17f,(aim?-.108f:-.16f)-(reload>0?.14f:0),.36f-Kick*.05f);
        gun.localRotation=Quaternion.Euler(-Kick*6,0,reload>0?-35:0);
        flash.gameObject.SetActive(Kick>.65f);
    }

}
