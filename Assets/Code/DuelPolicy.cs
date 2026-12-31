using UnityEngine;
using System;
using System.IO;

// 与 Python 的 STYLES 按序号对应。只在局间读取，不在交火中读取玩家输入。
[Serializable]
internal sealed class DuelPolicy
{
    [Serializable]
    public sealed class Profile
    {
        public float bias=0, strafe=0, automatic=0, lean=0, push=0;
    }
    public int version=0, games=0, style=0;
    public string[] processed=null;
    public Profile profile=new Profile();

    public string[] parts=null;

    // 与玩家改枪面板走同一入口。推荐缺失或失效时只回退对应槽位，绝不复制玩家设置。
    public string Equip(Loadout kit)
    {
        var actual=new string[kit.SlotCount];
        for(int slot=0;slot<kit.SlotCount;slot++)
        {
            int index=parts!=null && slot<parts.Length ? kit.Find(slot,parts[slot]) : -1;
            ActorActions.Equip(kit,slot,Mathf.Max(0,index),false);
            actual[slot]=kit.ItemId(slot);
        }
        return string.Join("|",actual);
    }

    public int Burst => style==1?2:3;
    public string Label => style==0?"STRAFE":style==1?"ANCHOR":"JUKE";

    public static DuelPolicy Read()
    {
#if UNITY_EDITOR
        try
        {
            string path=Path.Combine(Application.dataPath,"Data/Processed/Duel/policy.json");
            if(File.Exists(path))
            {
                var p=JsonUtility.FromJson<DuelPolicy>(File.ReadAllText(path));
                if(p!=null && p.version==3 && p.style>=0 && p.style<3
                    && p.profile!=null) return p;
            }
        }
        catch(IOException) { }
        catch(UnauthorizedAccessException) { }
        catch(ArgumentException) { }
#endif
        return new DuelPolicy();
    }

    public static bool Ready(string name)
    {
        if (!Application.isEditor || string.IsNullOrEmpty(name)) return true;
        var files=Read().processed;
        return files!=null && Array.IndexOf(files,name)>=0;
    }
}
