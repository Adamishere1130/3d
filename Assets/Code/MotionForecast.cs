using UnityEngine;

// Python 根据历史窗口统计的条件分布。left/right 始终按观察者的左右解释。
[System.Serializable]
internal sealed class MotionForecast
{
    [System.Serializable]
    public sealed class Bin
    {
        public int count,exact,crouchCount;
        public float dx,left,right,fire,leanLeft,leanRight,crouch;
    }
    [System.Serializable]
    public sealed class Joint
    {
        public int n,trials;
        public float dx,fire,utility;
    }
    public Joint[] joint;
    public int version;
    public float horizon;
    public Bin[] bins;

    public Bin Lookup(int key)
    {
        if(version!=1 || bins==null || bins.Length!=72 || horizon!=.24f) return null;
        var b=bins[key];
        if(b==null || b.count<8 || !float.IsFinite(b.dx+b.fire+b.leanLeft+b.leanRight+b.crouch)) return null;
        return b;
    }
}

// 每次连续看见约 0.1 秒才估计速度。丢失目标后不会用遮挡后的真实位置更新。
internal sealed class PlayerTrack
{
    public readonly LiveLearning Learning=new();
    Vector3 start,botStart;
    float age;
    bool fired,ready;
    public Vector3 Lead {get;private set;}
    public float Dx {get;private set;}
    public float Fire {get;private set;}
    public bool ExpectPeek {get;private set;}
    public bool Confident {get;private set;}

    public void Reset()
    {
        ready=fired=ExpectPeek=Confident=false;
        Lead=Vector3.zero;
        age=Dx=Fire=0;
    }

    static int Side(float v,float limit)=>v< -limit?0:v>limit?2:1;

    public void See(MotionForecast model,Vector3 player,Vector3 bot,Vector3 lean,float crouch,bool shot,float dt)
    {
        if(model==null) return;
        if(!ready || dt>.18f)
        {
            Reset();
            ready=true;
            start=player;
            botStart=bot;
            return;
        }
        age+=dt;
        fired|=shot;
        if(age<.10f) return;
        var flat=Vector3.ProjectOnPlane(player-bot,Vector3.up);
        Vector3 right=Vector3.Cross(Vector3.up,flat.normalized);
        float speed=Vector3.Dot(player-start,right)/age;
        float offset=Vector3.Dot(lean,right);
        int key=Side(speed,.85f)+(flat.magnitude>=12?3:0)+6*Side(offset,.12f)
            +(crouch>=.5f?18:0)+(fired?36:0);
        var b=model.Lookup(key);
        int own=Side(Vector3.Dot(bot-botStart,right)/age,.85f);
        age=0;
        fired=false;
        start=player;
        botStart=bot;
        var guess=Learning.Predict(model,b,key,own,player,bot,right);
        Dx=guess.x;
        Fire=guess.y;
        Confident=(b!=null && b.exact>=8) || Learning.Familiar;
        ExpectPeek=Confident && Mathf.Abs(guess.z)>.35f;
        // 即时命中武器只补偿一部分跟枪延迟，不能直接将整段预测距离加到准星上。
        float peek=Confident ? .3f*guess.z-.7f*offset : 0;
        float drop=Learning.KnowsCrouch ? ActorActions.CrouchDrop*(crouch-guess.w) : 0;
        float lateral=Mathf.Clamp((Dx+peek)*Learning.Trust*(Confident?.48f:.22f),-.48f,.48f);
        Lead=right*lateral+Vector3.up*(drop*.42f);
    }
}
