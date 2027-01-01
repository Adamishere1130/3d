// 一个对象管理一个配件槽位。它从资源目录建立清单，记住上次选择，并负责切换模型。

using System;
using UnityEngine;
// 给 UnityEngine.Object 起短名，避免和 System.Object 混淆。
using Object=UnityEngine.Object;

internal sealed class AttachmentSystem
{
    // mount 是配件挂靠的节点，catalog 是可选预制体的数组，key 是保存选择用的名字。
    readonly Transform mount;
    readonly WeaponAttachment[] catalog;
    readonly string key;
    // instances 保存已经生成的场景对象，数组下标和 catalog 一一对应。第一个下标是 0。
    readonly GameObject[] instances;
    int selected;
    // 外部用 Index 查当前编号，用 Item 查询指定配件，用 Active 读取已装备的数据。
    public int Index => selected;
    public WeaponAttachment Item(int index) => catalog[index];
    public int Count => catalog.Length;
    public string Title(int i) => catalog[i].title;
    public WeaponAttachment Active => catalog[selected];

    // 训练和实战都使用同样的资源名和顺序，避免新增配件导致旧编号错位。
    public static WeaponAttachment[] Catalog(string slot)
    {
        var items=Array.FindAll(Resources.LoadAll<WeaponAttachment>("Attachments/"+slot),x=>x.slot==slot);
        Array.Sort(items,(a,b)=>string.CompareOrdinal(a.name,b.name));
        return items;
    }

    // 构造时传入枪身和槽位名。node 可省略，备用弹匣则使用单独的节点名。
    public AttachmentSystem(Transform weapon,string slot,string node=null,bool player=true)
    {
        catalog=Catalog(slot);
        // 第三人称由 DuelRobot 显示，槽位仅持有数据。永远不读写玩家偏好。
        if(!weapon) return;
        mount=new GameObject(node??slot).transform;
        mount.SetParent(weapon,false);
        key="Atlas.M4A1."+slot;
        instances=new GameObject[catalog.Length];
        // PlayerPrefs 是本机简单存档。找不到上次保存的名称时回到第 0 项，每个槽至少需要一件资源。
        if(!player){ Equip(0,false); return; }
        string saved=PlayerPrefs.GetString(key,"02_Holo");
        Equip(Mathf.Max(0,Array.FindIndex(catalog,x=>x.name==saved)),false);
    }

    // index 是新配件编号。save 默认开启，预览或同步备用弹匣时可以关闭。
    public void Align(Vector3 offset) { if(mount) mount.localPosition=offset; }

    public void Equip(int index,bool save=true)
    {
        // 下标小于零或超过数组范围就直接退出，避免访问不存在的位置。
        if(index<0 || index>=catalog.Length) return;
        if(!mount) { selected=index; return; }
        if(instances[selected]) instances[selected].SetActive(false);
        selected=index;
        // 第一次选择才用 Instantiate 从预制体创建实例。下次再选只需重新显示。
        if(!instances[index])
        {
            var item=Object.Instantiate(Active,mount,false);
            item.transform.localPosition=Active.mount;
            instances[index]=item.gameObject;
        }
        instances[index].SetActive(true);
        // 保存资源名而非下标，增加配件导致排序变化后仍能按名字找回。
        if(save)
        {
            PlayerPrefs.SetString(key,Active.name);
            PlayerPrefs.Save();
        }
    }

}
