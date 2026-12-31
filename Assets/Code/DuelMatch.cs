using UnityEngine;
using System.Collections.Generic;

// 独立的单挑规则。机器人守住后排，打短点射，在弹匣耗尽或受击时向防弹板移动。
internal sealed class DuelMatch
{
    readonly DuelRobot bot;
    readonly CharacterController player;
    readonly ActorActions human;
    readonly DuelBrain brain=new();
    readonly ActorActions actor;

    public readonly List<Transform> Targets = new();
    public int Health => human.Health;
    public int Enemy => actor.Health;
    public int Hits {get; private set;}
    public bool Confirmed => marker>0;
    float marker, hurt, elapsed;
    public DuelPolicy Plan { get; private set; }
    public string Equipped { get; private set; }
    public int Shots => actor.Gun.Shots;
    bool headshot;

    public DuelMatch(RangeBuilder map, CharacterController player,FPSRange settings,ActorActions human)
    {
        this.player=player;
        this.human=human;
        bot=new DuelRobot(map,player);
        actor=new ActorActions(bot.Motor,settings,new Loadout(null));
        Targets.Add(actor.Head);
    }

    public void Reset(bool active)
    {
        human.EnableHead(active);
        bot.Arena.gameObject.SetActive(active);
        if(!active) return;
        bot.Root.gameObject.SetActive(true);
        actor.Spawn(new Vector3(0,.02f,14),Quaternion.Euler(0,180,0));
        Plan=DuelPolicy.Read();
        actor.EnableHead(true);
        Equipped=Plan.Equip(actor.Kit);
        bot.ShowKit(actor.Kit);
        actor.Gun.Reset(actor.Kit.Stats.Capacity);
        bot.Reset();
        brain.Reset(Plan,player.transform.position+Vector3.up*1.2f);

        Hits=0;
        marker=hurt=elapsed=0;
        headshot=false;
        Physics.SyncTransforms();
    }

    public bool Hit(Transform part)
    {
        if(!actor.TakeHit(part,human)) return false;
        headshot=human.HitHead;
        Hits++;
        marker=.18f;
        if(Enemy>0) brain.SeekCover(bot.Root.position.x,Plan.style==1?1.35f:.82f);
        else bot.Root.gameObject.SetActive(false);
        return true;
    }

    public void Tick(float dt)
    {
        marker-=dt;
        hurt-=dt;
        elapsed+=dt;
        // 机器人只生成输入；执行和玩家一样，既不额外散布，也不单独计算伤害。
        Physics.SyncTransforms();
        Vector3 chest=player.transform.position+Vector3.up*1.2f;
        bool visible=actor.Trace(new Ray(actor.Eye,chest-actor.Eye))==player.transform;
        if (!visible && actor.Trace(new Ray(actor.Eye,human.Head.position-actor.Eye))==human.Head)
        {
            chest=human.Head.position;
            visible=true;
        }
        var input=brain.Read(bot.Root,actor.Eye,chest,visible,actor,dt);
        bool wasLoading=actor.Gun.Reloading;
        var hit=actor.Tick(input,dt);
        if(!wasLoading && actor.Gun.Reloading) brain.SeekCover(bot.Root.position.x,actor.Kit.Stats.Reload);
        if(actor.Result==FireControl.Result.Shot)
        {
            brain.OnShot();
            bot.PlayShot(actor.Kit.Stats.Volume*.01f);
            if(human.TakeHit(hit,actor)) hurt=.26f;
        }
        // 使用真实的开镜和换弹进度。暂停时不会单独推进动画。
        bot.Pose(actor.Pitch,actor.LeanOffset,bot.Motor.velocity.x,dt,
            actor.Gun.Progress(actor.Kit.Stats.Reload),actor.Zoom);
    }

    public void Draw()
    {
        float x=Screen.width*.5f;
        var green=new Color(.21f,1,.85f);
        var red=new Color(1,.32f,.16f);
        GameUI.Bar(x-166,14,332,54,new Color(.02f,.06f,.1f,.91f));
        var font=GameUI.Bold(16,TextAnchor.MiddleCenter);
        font.normal.textColor=Color.white;
        GUI.Label(new Rect(x-164,16,328,33),$"YOU   {Health}       {(int)elapsed/60:00}:{(int)elapsed%60:00}       {Enemy}   SENTRY",font);
        GameUI.Bar(x-153,51,1.4f*Health,7,green);
        GameUI.Bar(x+153-1.4f*Enemy,51,1.4f*Enemy,7,red);
        if(marker>0 && headshot) GUI.Label(new Rect(x-80,72,160,26),"HEADSHOT",font);
        else if(elapsed<2.5f)
        {
            GameUI.Bar(x-166,68,332,28,new Color(.02f,.06f,.1f,.8f));
            GUI.Label(new Rect(x-166,68,332,28),$"N {Plan.games}  /  {Plan.Label}  /  {actor.Kit.Stats.Capacity} RDS",font);
        }
        if(hurt>0)
        {
            red.a=hurt*2.8f;
            GameUI.Bar(0,0,Screen.width,9,red);
            GameUI.Bar(0,0,9,Screen.height,red);
            GameUI.Bar(Screen.width-9,0,9,Screen.height,red);
            GameUI.Bar(0,Screen.height-9,Screen.width,9,red);
        }
    }

    public void Dispose()=>bot.Dispose();
}
