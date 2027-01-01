using UnityEngine;
using System.Collections.Generic;

// 独立的单挑规则。决策与执行分开，控制器和武器规则与玩家一致。
internal sealed class DuelMatch
{
    readonly DuelRobot bot;
    readonly CharacterController player;
    readonly ActorActions human;
    readonly DuelBrain brain,brainA;
    DuelPolicy planA;
    public bool ModelsReady=>Plan?.network!=null && planA?.network?.generation==Plan.network.generation;
    public bool SelfPlay {get; private set;}
    readonly DuelRoute route;
    readonly ActorActions actor;

    public readonly List<Transform> Targets = new();
    public int Health => human.Health;
    public int Enemy => actor.Health;
    public int Hits {get; private set;}
    public bool Confirmed => marker>0;
    float marker, hurt, elapsed;
    public DuelPolicy Plan { get; private set; }
    public string Equipped { get; private set; }
    public string GunName=>actor.Kit.Profile.Name;
    public int Shots => actor.Gun.Shots;
    bool headshot;

    public DuelMatch(RangeBuilder map, CharacterController player,FPSRange settings,ActorActions human)
    {
        this.player=player;
        this.human=human;
        bot=new DuelRobot(map,player);
        route=new DuelRoute(map.Field,bot.Motor.radius);
        brain=new DuelBrain(route);
        brainA=new DuelBrain(new DuelRoute(map.Field,player.radius));
        actor=new ActorActions(bot.Motor,settings,bot.Kit);
        bot.Zones=actor.Zones;
        Targets.Add(actor.Head);
    }

    // 两方使用各自的网络实例、采样器、伤势和实时学习缓存。
    static DuelPolicy Configure(DuelPolicy plan,ActorActions fighter,DuelBrain controller,Vector3 spawn,bool north,out string parts)
    {
        if(plan.network!=null && !plan.network.Check(fighter.Kit))
        {
            Debug.LogWarning("模型校验失败，本局使用规则策略。");
            plan.network=null;
        }
        plan.network?.Observe(plan,null,spawn,0,0,0,false,0,0);
        parts=plan.Equip(fighter.Kit);
        fighter.Gun.Reset(fighter.Kit.Stats.Capacity);
        controller.Reset(plan,new Vector3(0,1.2f,north?0:18));
        return plan;
    }

    public void Reset(bool active,bool selfPlay=false,DuelPolicy snapshot=null)
    {
        SelfPlay=active && selfPlay;
        planA=null;
        human.Opponent=active?actor:null;
        actor.Opponent=active?human:null;
        human.EnableHead(active);
        bot.Arena.gameObject.SetActive(active);
        if(!active) return;
        bot.Root.gameObject.SetActive(true);
        bool north=Random.value<.5f;
        var home=route.Spawn(north);
        var away=route.Spawn(!north);
        human.Spawn(home,Quaternion.Euler(0,north?180:0,0));
        actor.Spawn(away,Quaternion.Euler(0,north?0:180,0));
        actor.EnableHead(true);
        // 两边从同一份快照开局。深拷贝隔离网络的采样器、隐层和轨迹缓冲。
        snapshot??=DuelPolicy.Read();
        if(SelfPlay)
        {
            var copy=JsonUtility.FromJson<DuelPolicy>(JsonUtility.ToJson(snapshot));
            planA=Configure(copy,human,brainA,home,north,out _);
        }
        Plan=Configure(snapshot,actor,brain,away,!north,out string parts);
        Equipped=parts;
        bot.ShowKit();
        bot.Reset();
        Hits=0;
        marker=hurt=elapsed=0;
        headshot=false;
        Physics.SyncTransforms();
    }

    public bool ShowHit()
    {
        if(!human.ConfirmedHit) return false;
        headshot=human.HitHead;
        Hits++;
        marker=.18f;
        if(Enemy>0) brain.SeekCover(Plan.style==1?1.35f:.82f);
        else bot.Root.gameObject.SetActive(false);
        return true;
    }

    // 双方使用相同的可见性判断，遮挡后只能记住上次看见的位置。
    static ActionInput Decide(DuelBrain mind,ActorActions self,ActorActions other,Transform root,Transform target,float dt)
    {
        Physics.SyncTransforms();
        Vector3 chest=target.position+Vector3.up*(1.2f-other.Zones.Drop)+other.LeanOffset*.8f;
        bool inView=Vector3.Dot(root.forward,(chest-self.Eye).normalized)>.32f;
        bool visible=inView && self.Trace(new Ray(self.Eye,chest-self.Eye))==target;
        if(inView && !visible && self.Trace(new Ray(self.Eye,other.Head.position-self.Eye))==other.Head)
        {
            chest=other.Head.position;
            visible=true;
        }
        if(visible)
        {
            Vector3 lean=target.right*other.LeanOffset.x;
            bool shot=other.Result==FireControl.Result.Shot;
            mind.Learning.Compare(target.position,root.position,lean,other.Crouch,shot,other.Health,self.Health,dt);
            mind.Observe(target.position,root.position,lean,other.Crouch,shot,dt);
        }
        return mind.Read(root,self.Eye,chest,visible,self,dt);
    }

    bool loadingA;
    public ActionInput ReadBotA(float dt)
    {
        loadingA=human.Gun.Reloading;
        return Decide(brainA,human,actor,player.transform,bot.Root,dt);
    }

    public void Tick(float dt)
    {
        marker-=dt;
        hurt-=dt;
        elapsed+=dt;
        if(SelfPlay)
        {
            if(human.Result==FireControl.Result.Shot) brainA.OnShot();
            if(!loadingA && human.Gun.Reloading) brainA.SeekCover(human.Kit.Stats.Reload/human.Body.ReloadRate);
        }
        var input=Decide(brain,actor,human,bot.Root,player.transform,dt);
        bool wasLoading=actor.Gun.Reloading;
        actor.Tick(input,dt);
        if(!wasLoading && actor.Gun.Reloading) brain.SeekCover(actor.Kit.Stats.Reload/actor.Body.ReloadRate);
        if(actor.Result==FireControl.Result.Shot)
        {
            brain.OnShot();
            bot.PlayShot(actor.Kit.Stats.Volume*.01f);
            if(actor.ConfirmedHit)
            {
                hurt=.26f;
                if(SelfPlay && Health>0) brainA.SeekCover(planA.style==1?1.35f:.82f);
            }
        }
        // 使用真实的开镜和换弹进度。暂停时不会单独推进动画。
        bot.Pose(actor.Pitch,actor.LeanOffset,bot.Motor.velocity.x,dt,
            actor.Gun.Progress(actor.Kit.Stats.Reload),actor.Zoom);
    }

    // 只写单挑附加字段，不改变原来的 37 个模型输入或 10 个玩家动作。
    public const string Columns="sentry_mode,sentry_x,sentry_z,sentry_move_x,sentry_move_z,sentry_sprint,sentry_jump,sentry_lean,sentry_ads,sentry_trigger,sentry_reload,sentry_visible,sentry_ammo,rl_generation,rl_steps,player_hp_head,player_hp_chest,player_hp_pelvis,player_hp_arm_l,player_hp_arm_r,player_hp_leg_l,player_hp_leg_r,sentry_hp_head,sentry_hp_chest,sentry_hp_pelvis,sentry_hp_arm_l,sentry_hp_arm_r,sentry_hp_leg_l,sentry_hp_leg_r,player_crouch,sentry_crouch,player_lean_m,sentry_pred_dx,sentry_pred_fire,sentry_checks,sentry_expected_x,sentry_actual_x,sentry_expected_fire,sentry_actual_fire,sentry_expected_peek,sentry_actual_peek,sentry_expected_duck,sentry_actual_duck,sentry_live_mae,sentry_base_mae,sentry_response,sentry_advantage,sentry_preference,duel_mode,bot_a_generation,bot_a_steps," ;
    // 关闭场景时机器人可能先被销毁，结束行沿用最后已知位置。
    Vector3 lastRecordedPosition;
    public void AppendState(System.Text.StringBuilder row)
    {
        var a=brain.Input;
        if (bot.Root) lastRecordedPosition=bot.Root.position;
        var p=lastRecordedPosition;
        row.Append(System.FormattableString.Invariant($",{Plan.combat},{p.x:F3},{p.z:F3},{a.Move.x:F3},{a.Move.z:F3},{a.Sprint},{a.Jump},{a.Lean},{actor.Zoom:F3},{a.Fire},{actor.Gun.Reloading},{brain.Visible},{actor.Gun.Ammo}"));
        row.Append(',').Append(Plan.network?.generation??-1).Append(',');
        Plan.network?.Flush(row);
        human.Body.Append(row);
        actor.Body.Append(row);
        row.Append(System.FormattableString.Invariant($",{human.Crouch:F3},{actor.Crouch:F3},{human.LeanOffset.x:F3},{brain.PredictedX:F3},{brain.PredictedFire:F3}"));
        brain.Learning.Append(row);
        row.Append(SelfPlay?",self_play,":",human,").Append(planA?.network?.generation??-1).Append(',');
        planA?.network?.Flush(row);
    }

    // 和现有英文战斗界面一致。颜色表示伤势，右列显示当前限制。
    static readonly string[] names={"HEAD","CHEST","PELVIS","L ARM","R ARM","L LEG","R LEG"};
    static readonly string[] low={"ADS","KICK","LEAN","ADS / MAG","KICK / MAG","SLOW","SLOW"};
    static readonly string[] broken={"DOWN","DOWN","NO RUN","ADS / MAG","KICK / MAG","NO RUN","NO RUN"};
    void DrawHealth()
    {
        var previous=GUI.matrix;
        float scale=Mathf.Min(1f,Screen.width/880f,Screen.height/460f);
        GameUI.SetOrigin(18*scale,Screen.height-238*scale,scale);
        GameUI.Bar(0,0,250,164,new Color(.02f,.06f,.1f,.87f));
        var style=GameUI.Bold(12);
        for(int i=0;i<names.Length;i++)
        {
            var part=(BodyPart)i;
            int level=human.Body.Stage(part);
            int hp=human.Body[part], max=BodyHealth.Max(part);
            float y=5+22*i;
            var color=level==2?new Color(1,.32f,.22f):level==1?new Color(1,.74f,.22f):new Color(.27f,.95f,.81f);
            style.normal.textColor=color;
            GUI.Label(new Rect(9,y,56,22),names[i],style);
            GameUI.Bar(66,y+8,54,5,new Color(.22f,.28f,.3f));
            if(hp>0) GameUI.Bar(66,y+8,54f*hp/max,5,color);
            GUI.Label(new Rect(126,y,51,22),hp+"/"+max,style);
            if(level>0) GUI.Label(new Rect(175,y,74,22),level==2?broken[i]:low[i],style);
        }
        GUI.matrix=previous;
    }

    public void Draw()
    {
        DrawHealth();
        float x=Screen.width*.5f;
        var green=new Color(.21f,1,.85f);
        var red=new Color(1,.32f,.16f);
        GameUI.Bar(x-166,14,332,54,new Color(.02f,.06f,.1f,.91f));
        var font=GameUI.Bold(16,TextAnchor.MiddleCenter);
        font.normal.textColor=Color.white;
        GUI.Label(new Rect(x-164,16,328,33),$"{(SelfPlay?"BOT A":"YOU")}   {Health}       {(int)elapsed/60:00}:{(int)elapsed%60:00}       {Enemy}   {(SelfPlay?"BOT B":"BOT")}",font);
        GameUI.Bar(x-153,51,1.4f*Health,7,green);
        GameUI.Bar(x+153-1.4f*Enemy,51,1.4f*Enemy,7,red);
        if(marker>0) GUI.Label(new Rect(x-80,72,160,26),headshot?"HEADSHOT":names[(int)human.HitPart],font);
        else if(elapsed<2.5f)
        {
            GameUI.Bar(x-166,68,332,28,new Color(.02f,.06f,.1f,.8f));
            GUI.Label(new Rect(x-166,68,332,28),$"{GunName}  /  {Plan.Label}  /  {Plan.CombatLabel}",font);
        }
        if(elapsed<2.5f && Plan.network!=null)
            GUI.Label(new Rect(x-160,96,320,26),"RL  /  GEN "+Plan.network.generation,font);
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

