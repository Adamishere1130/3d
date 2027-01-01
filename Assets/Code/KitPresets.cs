using UnityEngine;

// 从 DeltaGunTool 的地图与打法推荐表适配。只使用本工程有模型的槽位。
// 使用预制体资源名，不依赖文件排序。缺少某件时保留该槽当前选择。
internal static class KitPresets
{
    public static readonly string[] Labels={"CLOSE","BALANCED","FAR"};
    public static void Apply(Loadout kit,int style,bool save)
    {
        bool compact=kit.Profile.Asset=="mp5a5",heavy=kit.Profile.Asset=="scarl";
        string[] parts=style switch {
            0=>new[]{heavy?"02_Holo":"01_Micro","01_COMPACT_CAN","05_ANGLED",
                compact?"11_MP5":heavy?"10_SCAR":"06_CURVED__30","08_BARE_RAIL"},
            2=>new[]{compact?"06_CompactPrism":"04_Long","04_COMP","03_VERTICAL",
                compact?"11_MP5":"09_EXT","08_BARE_RAIL"},
            _=>new[]{compact?"02_Holo":"03_Scope","03_BRAKE",compact?"05_ANGLED":"03_VERTICAL",
                compact?"11_MP5":"09_EXT","12_SPOT"}
        };
        for(int i=0;i<parts.Length;i++)
        {
            int index=kit.Find(i,parts[i]);
            if(index>=0) ActorActions.Equip(kit,i,index,save);
        }
    }
}
