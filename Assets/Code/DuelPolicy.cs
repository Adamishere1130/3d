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
        public float ads=0, bias=0, strafe=0, automatic=0, lean=0, push=0;
    }
    public int version=0, games=0, style=0, combat=0;
    public string[] processed=null;
    public string[] trainedSelfPlay=null;

    // processed 只代表解析过。自战必须确认本局进入强化学习，且版本已经前进。
    public bool Trained(string name,int previous)
        => !string.IsNullOrEmpty(name) && trainedSelfPlay!=null &&
           Array.IndexOf(trainedSelfPlay,name)>=0 && network!=null && network.generation>previous;
    public Profile profile=new Profile();

    public DuelNetwork network;
    public MotionForecast prediction;
    public string weapon;
    public string[] parts=null;

    // 与玩家改枪面板走同一入口。推荐缺失或失效时只回退对应槽位，绝不复制玩家设置。
    public string Equip(Loadout kit)
    {
        // 旧版策略没有武器字段，按战术回退。不会读取玩家的偏好设置。
        int preferred=Array.FindIndex(GunProfile.All,g=>g.Name==weapon);
        int baseline=preferred>=0?preferred:style;
        kit.SelectGun(network?.Pick(4,baseline)??baseline);
        // Python 还没有有效配装时才用预设。已学习的各槽选择优先。
        KitPresets.Apply(kit,style==1?2:style==2?0:1,false);
        network?.ConditionOnGun(kit);
        var actual=new string[kit.SlotCount];
        for(int slot=0;slot<kit.SlotCount;slot++)
        {
            int index=parts!=null && slot<parts.Length ? kit.Find(slot,parts[slot]) : -1;
            if(index<0) index=kit.SlotIndex(slot);
            ActorActions.Equip(kit,slot,network?.Pick(5+slot,index)??index,false);
            actual[slot]=kit.ItemId(slot);
        }
        return string.Join("|",actual);
    }

    public string CombatLabel=>combat==1?"PUSH":combat==2?"RANGE":"FLEX";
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
                if(p!=null && (p.version==3 || p.version==4) && p.combat>=0 && p.combat<3 && p.style>=0 && p.style<3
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

