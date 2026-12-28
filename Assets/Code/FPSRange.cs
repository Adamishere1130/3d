using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class FPSRange : MonoBehaviour
{
    public enum State { Menu, Running, Paused, Won, Lost }
    public const int Goal = 20;
    public float speed = 5, sensitivity = .09f, roundSeconds = 45;
    public Camera view;
    public State Current { get; private set; }
    public int Score { get; private set; }
    float remaining, hitTimer;
    readonly PlayerControls controls = new();
    RangeBuilder range;
    PlayerMovement movement;
    RangeWeapon weapon;
    WeaponAudio audioFx;

    void Start()
    {
        range = new RangeBuilder();
        range.Build(view);
        movement = new PlayerMovement(GetComponent<CharacterController>(),view.transform);
        audioFx = new WeaponAudio(gameObject.AddComponent<AudioSource>());
        weapon = new RangeWeapon(view,range.Gun,range.Flash,audioFx);
        ResetRound();
    }

    public void ResetRound()
    {
        movement.Reset();
        weapon.Reset();
        Score = 0;
        remaining = roundSeconds;
        hitTimer = 0;
        RestoreTargets();
        Change(State.Menu);
    }

    void RestoreTargets()
    {
        foreach(var target in range.targets) target.gameObject.SetActive(true);
    }

    void Change(State next)
    {
        Current = next;
        bool playing = next == State.Running;
        Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !playing;
        if(!playing) weapon.HoldFire();
    }

    public void BeginRound()
    {
        ResetRound();
        Change(State.Running);
    }

    void OnApplicationFocus(bool focused)
    {
        if(!focused && Current == State.Running) Change(State.Paused);
    }

    bool customizing;
    State previous;
    void ToggleOptics()
    {
        if(weapon.Reloading && Current==State.Running) return;
        if(!customizing)
        {
            previous=Current;
            Change(State.Paused);
        }
        else Change(previous);
        customizing=!customizing;
        weapon.Preview(customizing);
    }

    void Update()
    {
        controls.Read();
        if(controls.Attachments || (customizing && controls.Pause)) { ToggleOptics(); return; }
        if(customizing) return;
        if(controls.Restart) { BeginRound(); return; }
        if(Current != State.Running) return;
        if(controls.Pause || Cursor.lockState != CursorLockMode.Locked)
        {
            Change(State.Paused);
            return;
        }
        Step(controls,Time.deltaTime);
    }

    void Step(PlayerControls input, float dt)
    {
        remaining -= dt;
        if(remaining <= 0) { Change(State.Lost); return; }
        hitTimer -= dt;
        movement.Tick(input,speed,sensitivity,dt);
        var target = weapon.Tick(input,dt);
        if(!target || !range.targets.Contains(target)) return;
        target.gameObject.SetActive(false);
        audioFx.Play(true);
        hitTimer = .16f;
        Score++;
        if(Score >= Goal) Change(State.Won);
        else if(Score % range.targets.Count == 0) RestoreTargets();
    }

    void OnGUI()
    {
        if(weapon == null) return;
        if(customizing)
        {
            if(weapon.Optics.Draw()) ToggleOptics();
            return;
        }
        if(Current == State.Running)
        {
            RangeHud.Draw(Score,Goal,remaining,weapon,hitTimer>0);
            return;
        }
        switch(MainMenu.Draw(Current,Score,weapon.Shots,roundSeconds))
        {
            case MainMenu.Action.Optics: ToggleOptics(); break;
            case MainMenu.Action.Play: Change(State.Running); break;
            case MainMenu.Action.Restart: BeginRound(); break;
            case MainMenu.Action.Home: ResetRound(); break;
        }
    }

    void OnDestroy()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        audioFx?.Dispose();
        range?.Dispose();
    }
}


