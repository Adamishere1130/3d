using UnityEngine;
using System.Text;

// 只在当前对局内更新。局后由 Python 从原始帧重新统计，不将在线修正重复叠加到历史模型。
internal sealed class LiveLearning
{
    // x=横移米数，y=开火概率，z=探头方向期望，w=蹲姿概率。
    struct Pending
    {
        public float time;
        public int context,hp,enemy;
        public bool shot;
        public Vector3 player,bot,right;
        public Vector4 baseline,guess;
    }
    // 每约 0.1 秒预测一次，同时等待约 0.24 秒，固定数组足够容纳重叠窗口。
    readonly Pending[] queue=new Pending[5];
    readonly Vector4[] adjust=new Vector4[12];
    readonly int[] counts=new int[12];
    readonly float[] scores=new float[36];
    int pending,hp,enemy,checks,response;
    float error,originalError,recentError,advantage;
    Vector4 expected,actual;
    public float Trust=>Mathf.Clamp(1.15f-recentError,.28f,1);
    public bool KnowsCrouch {get;private set;}
    public bool Familiar {get;private set;}
    public int Preference {get;private set;}=-1;
    public bool Replan;

    public void Begin()
    {
        Interrupt();
        checks=0;
        response=-1;
        error=originalError=recentError=advantage=0;
        actual=expected=Vector4.zero;
        System.Array.Clear(adjust,0,adjust.Length);
        System.Array.Clear(counts,0,counts.Length);
        System.Array.Clear(scores,0,scores.Length);
    }

    // 离开视野只取消未结算的预测，已学到的习惯保留到本局结束。
    public void Interrupt()
    {
        pending=0;
        Preference=-1;
        Familiar=KnowsCrouch=Replan=false;
    }

    public void Compare(Vector3 player,Vector3 bot,Vector3 lean,float crouch,bool shot,int health,int botHealth,float dt)
    {
        hp=health;
        enemy=botHealth;
        if(dt>.18f){Interrupt();return;}
        int keep=0;
        for(int i=0;i<pending;i++)
        {
            var p=queue[i];
            p.time+=dt;
            p.shot|=shot;
            if(p.time<.24f){queue[keep++]=p;continue;}
            if(p.time>.32f) continue;
            // 固定预测时的坐标轴，转身不能改变已记录的左右。
            float lateral=Vector3.Dot(player-p.player,p.right);
            float peek=Vector3.Dot(lean,p.right);
            actual=new Vector4(Mathf.Clamp(lateral,-1.6f,1.6f),p.shot?1:0,
                Mathf.Abs(peek)>.12f?Mathf.Sign(peek):0,crouch>=.5f?1:0);
            expected=p.guess;
            checks++;
            float miss=Mathf.Abs(actual.x-expected.x);
            error+=miss;
            originalError+=Mathf.Abs(actual.x-p.baseline.x);
            recentError=Mathf.Lerp(recentError,miss,.22f);
            // 学习相对历史预测的偏差，近期变化逐步替代旧偏差，避免累计漂移。
            int c=p.context;
            counts[c]++;
            adjust[c]=Vector4.Lerp(adjust[c],actual-p.baseline,.26f);
            float own=Vector3.Dot(bot-p.bot,p.right);
            response=own<-.16f?0:own>.16f?2:1;
            advantage=Mathf.Clamp((p.hp-hp-p.enemy+enemy)/25f,-1f,1f);
            int index=c*3+response;
            scores[index]=Mathf.Lerp(scores[index],advantage,.26f);
        }
        pending=keep;
    }

    public Vector4 Predict(MotionForecast model,MotionForecast.Bin b,int key,int own,
                           Vector3 player,Vector3 bot,Vector3 right)
    {
        int c=key%6+6*(key/36);
        var basis=b==null?Vector4.zero:new Vector4(b.dx,b.fire,b.leanRight-b.leanLeft,b.crouch);
        var table=model.joint;
        bool joint=table!=null && table.Length==36;
        var cell=joint?table[c*3+own]:null;
        if(cell!=null && cell.n>=6 && float.IsFinite(cell.dx+cell.fire))
        {
            // 精确姿态样本多时少改动，缺姿态数据时优先参考双方移动组合。
            float weight=b==null?1:Mathf.Min(.55f,cell.n/(float)(cell.n+b.exact+12));
            basis.x=Mathf.Lerp(basis.x,cell.dx,weight);
            basis.y=Mathf.Lerp(basis.y,cell.fire,weight);
        }
        Familiar=counts[c]>=4;
        KnowsCrouch=(b!=null && b.crouchCount>=8) || Familiar;
        var guess=basis+adjust[c]*.8f;
        guess.x=Mathf.Clamp(guess.x,-1.6f,1.6f);
        guess.y=Mathf.Clamp01(guess.y);
        guess.z=Mathf.Clamp(guess.z,-1,1);
        guess.w=Mathf.Clamp01(guess.w);
        if(pending<queue.Length)
            queue[pending++]=new Pending {context=c,hp=hp,enemy=enemy,player=player,bot=bot,
                right=right,baseline=basis,guess=guess};

        // 比较左移、小幅移动、右移的净换血收益。差距太小时交给原策略。
        float best=float.NegativeInfinity,second=best;
        int choice=-1;
        for(int i=0;i<3;i++)
        {
            int index=c*3+i;
            float prior=joint && table[index]!=null?table[index].utility:0;
            float score=.55f*prior+.45f*scores[index];
            if(score>best){second=best;best=score;choice=i;}
            else second=Mathf.Max(second,score);
        }
        int next=best-second>.045f?choice:-1;
        if(next>=0 && next!=Preference) Replan=true;
        Preference=next;
        return guess;
    }

    // 只在 checks 递增时产生新的比较，其他行保留最近结果，便于恢复中断记录。
    public void Append(StringBuilder row)
    {
        float n=Mathf.Max(1,checks);
        row.Append(System.FormattableString.Invariant($",{checks},{expected.x:F4},{actual.x:F4},{expected.y:F4},{actual.y:F0},{expected.z:F4},{actual.z:F0},{expected.w:F4},{actual.w:F0},{error/n:F4},{originalError/n:F4},{response},{advantage:F4},{Preference}"));
    }
}
