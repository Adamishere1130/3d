using UnityEngine;

// R7 的手是一个网格。按掌心到指尖的距离设置弯曲权重，腕部保持原位。
// 单独复制支撑手，避免修改项目中的 FBX 或另一名角色的手。
internal sealed class SupportFingers
{
    readonly Mesh mesh;
    readonly Vector3[] rest, posed;
    float previous=-1;
    public SupportFingers(Transform hand)
    {
        var filter=hand.GetComponent<MeshFilter>();
        if(!filter.sharedMesh.isReadable) return;
        mesh=filter.mesh;
        mesh.MarkDynamic();
        rest=mesh.vertices;
        posed=new Vector3[rest.Length];
    }
    public void Curl(float open)
    {
        if(!mesh || Mathf.Abs(previous-open)<.001f) return;
        previous=open;
        for(int i=0;i<rest.Length;i++)
        {
            Vector3 p=rest[i];
            // 拇指在掌后，其余四指在掌前。接近指尖的段展开更多。
            float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.037f,.027f,p.x));
            float sign=p.z<.006f?-1:1;
            p.z+=sign*open*weight*(sign<0?.052f:.041f);
            p.x-=open*weight*.009f;
            p.y-=open*weight*.013f;
            posed[i]=p;
        }
        mesh.vertices=posed;
        mesh.RecalculateBounds();
        mesh.RecalculateNormals();
    }
    public void Dispose()=>Object.Destroy(mesh);
}
