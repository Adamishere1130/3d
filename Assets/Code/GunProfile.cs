using UnityEngine;

// 一份枪型表供双方查询。位置以 M4 双手握持点为基准，单位是米。
internal sealed class GunProfile
{
    public static readonly GunProfile[] All={
        new("M4A1",null,480,153,100,100,100,0,0,0,0,0),
        new("SCAR-L","scarl",555,184,113,89,95,105,.016f,.008f,.015f,0),
        new("MP5A5","mp5a5",755,125,78,112,108,-115,.026f,-.172f,-.006f,-.012f)
    };
    public readonly string Name, Asset;
    public readonly int Rpm, Ads, Kick, Lateral, Speed, Reload;
    public readonly float Rail, Grip;
    public readonly Vector3 Barrel, Side;
    GunProfile(string name,string asset,int rpm,int ads,int kick,int lateral,int speed,int reload,
        float rail,float barrel,float height,float grip)
    {
        Name=name;Asset=asset;Rpm=rpm;Ads=ads;Kick=kick;Lateral=lateral;Speed=speed;Reload=reload;
        Rail=rail;Grip=grip;
        Barrel=new Vector3(0,asset=="mp5a5"?-.006f:0,barrel);
        Side=new Vector3(0,height,asset=="mp5a5"?-.083f:grip);
    }

    // 同一挂点偏移也用于准星、手掌和枪口火光。
    public Vector3 Offset(int slot)=>slot switch {
        0=>Vector3.up*Rail,1=>Barrel,2=>new Vector3(0,Asset==null?0:.011f,Grip),4=>Side,_=>Vector3.zero
    };
}

// 从 IRONLINE 的 Impulse.js 移植。仅平滑视觉回弹，不改变命中方向。
internal sealed class GunSpring
{
    const float Rate=42;
    float x,v;
    public void Clear()=>x=v=0;
    public void Shot(float scale)=>v+=scale*Rate*Mathf.Exp(1);
    public float Tick(float dt)
    {
        float decay=Mathf.Exp(-Rate*dt),step=(v+Rate*x)*dt;
        x=(x+step)*decay;
        v=(v-Rate*step)*decay;
        if(Mathf.Abs(x)+Mathf.Abs(v)<.000001f) Clear();
        return x;
    }
    // Klak 一维噪声给呼吸加入微小变化。开镜和换弹时由调用方淡出。
    public static float Drift(float phase)=>.0018f*Klak.Math.Perlin.Noise(phase*.7f);
}

