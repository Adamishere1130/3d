using System.Collections.Generic;
using UnityEngine;

// 在 Dock 07 的可走区域找路。用场景实际的箱子和防弹板计算通行宽度，不给机器人瞬移。
internal sealed class DuelRoute
{
    const int Width=45, Height=55, Count=Width*Height;
    readonly List<Bounds> walls=new();
    readonly List<Bounds> shields=new();
    readonly bool[] blocked=new bool[Count];
    readonly int[] previous=new int[Count], queue=new int[Count];
    readonly Vector3[] points=new Vector3[Count];

    public DuelRoute(Transform field,float radius)
    {
        foreach(var collider in field.GetComponentsInChildren<BoxCollider>(true))
        {
            if(!collider.enabled || (collider.name!="Shield" && collider.name!="Cover")) continue;
            // 此处地图创建时单挑节点可能未激活，直接由局部尺寸计算世界包围盒。
            var t=collider.transform;
            var b=new Bounds(t.TransformPoint(collider.center),Vector3.Scale(collider.size,t.lossyScale));
            if(collider.name=="Shield") shields.Add(b);
            b.Expand(new Vector3(2*radius+.22f,0,2*radius+.22f));
            walls.Add(b);
        }
        for(int i=0;i<Count;i++)
        {
            points[i]=new Vector3((i%Width)*.5f-11,.6f,(i/Width)*.5f-4.5f);
            foreach(var b in walls) if(b.Contains(points[i])) blocked[i]=true;
        }
    }

    // 中线在 z=9。保留两侧安全距离，使用与寻路相同的扩展障碍物。
    public Vector3 Spawn(bool north)
    {
        for(int i=0;i<80;i++)
        {
            var p=new Vector3(Random.Range(-9.8f,9.8f),.6f,9+(north?1:-1)*Random.Range(6f,12.5f));
            bool clear=true;
            foreach(var box in walls)
                if(box.SqrDistance(p)<.36f){clear=false;break;}
            if(clear) return new Vector3(p.x,.02f,p.z);
        }
        return new Vector3(0,.02f,north?19:-1);
    }

    public Vector3 Cover(Vector3 from,Vector3 threat)
    {
        Vector3 best=from;
        float cost=float.PositiveInfinity;
        foreach(var box in shields)
        {
            var p=box.center;
            p.z+=threat.z<p.z?1.1f:-1.1f;
            float score=(p-from).sqrMagnitude;
            if(score<cost){cost=score;best=p;}
        }
        return best;
    }

    bool Clear(Vector3 a,Vector3 b)
    {
        var d=b-a;
        if(d.sqrMagnitude<.001f) return true;
        var ray=new Ray(a,d);
        foreach(var wall in walls)
            if(!wall.Contains(a) && wall.IntersectRay(ray,out float hit) && hit<=d.magnitude) return false;
        return true;
    }

    public Vector3 Next(Vector3 from,Vector3 goal)
    {
        from.y=goal.y=.6f;
        goal.x=Mathf.Clamp(goal.x,-11,11);
        goal.z=Mathf.Clamp(goal.z,-4.5f,22.5f);
        if(Clear(from,goal)) return goal;
        int start=-1;
        float nearest=float.PositiveInfinity;
        for(int i=0;i<Count;i++)
        {
            if(blocked[i]) continue;
            previous[i]=-1;
            float dist=(points[i]-from).sqrMagnitude;
            if(dist<nearest){nearest=dist;start=i;}
        }
        if(start<0) return from;
        int head=0,tail=1,best=start;
        previous[start]=start;
        queue[0]=start;
        // 四邻域搜索后拉直路径，实际输入可沿任意角度走。
        while(head<tail)
        {
            int i=queue[head++];
            if((points[i]-goal).sqrMagnitude<(points[best]-goal).sqrMagnitude) best=i;
            if((points[best]-goal).sqrMagnitude<.13f) break;
            if(i%Width!=0) Visit(i,i-1);
            if(i%Width!=Width-1) Visit(i,i+1);
            if(i>=Width) Visit(i,i-Width);
            if(i<Count-Width) Visit(i,i+Width);
        }
        while(best!=start && !Clear(from,points[best])) best=previous[best];
        return points[best];

        void Visit(int parent,int child)
        {
            if(blocked[child]||previous[child]!=-1) return;
            previous[child]=parent;
            queue[tail++]=child;
        }
    }
}
