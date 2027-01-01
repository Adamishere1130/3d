using System;
using System.Globalization;
using System.Text;
using UnityEngine;

// Python 导出的两层神经网络。参数是按行展开的矩阵，和 PyTorch Linear 的顺序一致。
[Serializable]
internal sealed class DuelNetwork
{
    public int generation;
    public int[] sizes;
    public string[] ids;
    public float[] w1,b1,w2,b2,probe;
    // 基础矩阵保持原有尺寸，旧模型缺少伤势分支时，输出完全沿用原公式。
    public float[] injuryWeights, injuryProbe;
    const int N=20,H=32,Parts=7;
    readonly float[] injuries=new float[Parts];
    float[] hidden;
    float[] logits;
    System.Random rng;
    StringBuilder steps;
    float[] state;

    static bool Valid(float[] a,int length) => a!=null && a.Length==length &&
        Array.TrueForAll(a,x=>float.IsFinite(x) && Mathf.Abs(x)<1000);

    // 目录与测试输出必须匹配。失败则本局仍可使用原有的规则控制器。
    public bool Check(Loadout kit)
    {
        if(generation<0 || sizes==null || sizes.Length!=10 || ids==null ||
           sizes[0]!=5 || sizes[1]!=2 || sizes[2]!=3 || sizes[3]!=3 ||
           sizes[4]!=GunProfile.All.Length) return false;
        int j=0;
        for(int h=4;h<10;h++)
        {
            if(h>4 && sizes[h]!=kit.OptionCount(h-5)) return false;
            for(int i=0;i<sizes[h];i++)
            {
                string id=h==4?GunProfile.All[i].Name:kit.OptionId(h-5,i);
                if(j>=ids.Length || ids[j++]!=id) return false;
            }
        }
        int count=j+13;
        if(j!=ids.Length || !Valid(w1,N*H) || !Valid(b1,H) || !Valid(w2,H*count)
           || !Valid(b2,count) || !Valid(probe,count)) return false;
        if(injuryWeights!=null && injuryWeights.Length>0 &&
           (!Valid(injuryWeights,H*Parts) || !Valid(injuryProbe,count))) return false;
        Array.Clear(injuries,0,Parts);
        hidden=new float[H];
        state=new float[N];
        steps=new StringBuilder();
        rng=new System.Random();
        logits=new float[count];
        for(int i=0;i<N;i++) state[i]=(float)i/N;
        Forward();
        for(int i=0;i<count;i++) if(Mathf.Abs(logits[i]-probe[i])>.0003f) return false;
        if(injuryWeights!=null && injuryWeights.Length>0)
        {
            for(int i=0;i<Parts;i++) injuries[i]=(i+1)/8f;
            Forward();
            Array.Clear(injuries,0,Parts);
            for(int i=0;i<count;i++) if(Mathf.Abs(logits[i]-injuryProbe[i])>.0003f) return false;
            Forward();
        }
        return true;
    }

    void Forward()
    {
        for(int i=0;i<H;i++){
            float v=b1[i];
            for(int j=0;j<N;j++) v+=state[j]*w1[i*N+j];
            if(injuryWeights!=null && injuryWeights.Length>0)
                for(int j=0;j<Parts;j++) v+=injuries[j]*injuryWeights[i*Parts+j];
            hidden[i]=(float)Math.Tanh(v);
        }
        for(int i=0;i<logits.Length;i++){
            float v=b2[i];
            for(int j=0;j<H;j++) v+=hidden[j]*w2[i*H+j];
            logits[i]=v;
        }
    }

    // 只提供本人的状态、可见目标或最近目击点，以及以前对局的统计。
    public void Observe(DuelPolicy plan,ActorActions actor,Vector3 position,float distance,
        float yaw,float pitch,bool seen,float strafe,int burst)
    {
        // 只用自己当前的伤势。保留原来的 20 维决策日志，Python 按同帧部位列还原。
        for(int i=0;i<Parts;i++)
        {
            var part=(BodyPart)i;
            injuries[i]=actor==null?0f:1f-(float)actor.Body[part]/BodyHealth.Max(part);
        }
        var p=plan.profile;
        state[0]=position.x/12;state[1]=(position.z-9)/15;
        state[2]=Mathf.Clamp01(distance/30);state[3]=Mathf.Clamp(yaw/45,-1,1);
        state[4]=Mathf.Clamp(pitch/10,-1,1);state[5]=seen?1:0;
        state[6]=p.strafe;state[7]=p.push;state[8]=p.ads;state[9]=p.automatic;
        state[10]=strafe;state[11]=Mathf.Clamp01(burst/10f);
        state[12]=actor==null?1:actor.Health*.01f;
        state[13]=actor==null?1:(float)actor.Gun.Ammo/actor.Kit.Stats.Capacity;
        state[14]=actor?.Zoom??0;state[15]=actor?.Gun.Kick??0;
        state[16]=actor==null?0:actor.Kit.Stats.Recoil*.01f;
        state[17]=actor==null?0:actor.Kit.Stats.Horizontal*.01f;
        state[18]=actor==null?0:actor.Kit.Stats.Zoom/6;
        state[19]=actor==null?0:actor.Kit.Stats.Rpm/900f;
        Forward();
    }

    // 在每个动作头内单独采样。老策略只给初始偏好，新网络可以覆盖它。
    // 配件决策读取刚选中的枪械基础属性，避免不同枪型始终选择同一套配件。
    public void ConditionOnGun(Loadout kit)
    {
        state[16]=kit.Profile.Kick*.01f;
        state[17]=kit.Profile.Lateral*.01f;
        state[18]=kit.Profile.Speed*.01f;
        state[19]=kit.Profile.Rpm/900f;
        Forward();
    }
    public int Pick(int head,int prior)
    {
        int offset=0;
        for(int i=0;i<head;i++) offset+=sizes[i];
        int n=sizes[head];
        float Score(int k)=>logits[offset+k]+(k==prior?(head>=4?2.3f:1.15f):0);
        float max=Score(0),sum=0;
        for(int k=1;k<n;k++) max=Mathf.Max(max,Score(k));
        for(int k=0;k<n;k++) sum+=Mathf.Exp(Score(k)-max);
        float roll=(float)rng.NextDouble()*sum;
        int choice=0;
        for(;choice<n-1;choice++) if((roll-=Mathf.Exp(Score(choice)-max))<=0) break;
        float probability=Mathf.Exp(Score(choice)-max)/sum;
        if(steps.Length>0) steps.Append('|');
        steps.Append(head).Append(':').Append(choice).Append(':').Append(prior);
        steps.Append(':').Append(probability.ToString("R",CultureInfo.InvariantCulture));
        foreach(float v in state) steps.Append(':').Append(v.ToString("R",CultureInfo.InvariantCulture));
        return choice;
    }

    public void Flush(StringBuilder row)
    {
        row.Append(steps);
        steps.Clear();
    }
}

