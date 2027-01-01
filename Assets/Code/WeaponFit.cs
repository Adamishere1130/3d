using UnityEngine;

// IRONLINE GripFit 与 MagWell 的接触点和插槽约束移植。这里使用 Unity 本地轴、米和本工程实测偏移。
internal static class WeaponFit
{
    // 玩家手套与机器人硬壳手的指节厚度不同，因此同一把枪有两个右手修正值。
    public static Vector3 Trigger(GunProfile gun,bool robot) => .001f*(gun.Asset switch {
        "scarl"=>robot?new Vector3(6,-3,0):new Vector3(3,-9,-6),
        "mp5a5"=>robot?new Vector3(6,-3,0):new Vector3(0,-3,-6),
        _=>robot?new Vector3(0,-6,0):Vector3.zero
    });

    public static Vector3 Contact(WeaponAttachment mag,bool robot)
    {
        if(robot && mag.drum) return new Vector3(-.079f,-.13f,.006f);
        var offset=mag.name switch {
            "06_CURVED__30"=>robot?new Vector3(10,0,4):new Vector3(-3,3,3),
            "08_FAST"=>robot?new Vector3(0,3,0):Vector3.zero,
            "11_MP5"=>robot?Vector3.zero:new Vector3(0,9,-9),
            "12_Carbine"=>robot?new Vector3(0,0,3):new Vector3(0,-10,-7),
            _=>Vector3.zero
        };
        return mag.contact+.001f*offset;
    }

    // 在弹匣顶部离开插槽前仅沿插入轴运动，脱离后才能横移和旋转。
    public static Vector3 Extract(GunProfile gun,float travel,float fraction,float lateral)
    {
        float depth=gun.Asset switch {"mp5a5"=>.057f,"scarl"=>.067f,_=>.066f};
        float distance=travel*fraction;
        float clear=Mathf.SmoothStep(0,1,Mathf.InverseLerp(depth+.012f,travel,distance));
        float slope=gun.Asset=="mp5a5"?Mathf.Tan(3*Mathf.Deg2Rad):0;
        return new Vector3(lateral*clear,-distance,distance*slope);
    }
}
