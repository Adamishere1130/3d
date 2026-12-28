using System;
using UnityEngine;
using Object=UnityEngine.Object;

internal sealed class AttachmentSystem
{
    readonly Transform mount;
    readonly WeaponAttachment[] catalog;
    readonly string key;
    readonly GameObject[] instances;
    int selected;
    public WeaponAttachment Active => catalog[selected];

    public AttachmentSystem(Transform weapon,string slot)
    {
        mount=new GameObject(slot).transform;
        mount.SetParent(weapon,false);
        key="Atlas.M4A1."+slot;
        catalog=Array.FindAll(Resources.LoadAll<WeaponAttachment>("Attachments/"+slot),x=>x.slot==slot);
        Array.Sort(catalog,(a,b)=>string.CompareOrdinal(a.name,b.name));
        instances=new GameObject[catalog.Length];
        string saved=PlayerPrefs.GetString(key,"02_Holo");
        Equip(Mathf.Max(0,Array.FindIndex(catalog,x=>x.name==saved)),false);
    }

    public void Equip(int index,bool save=true)
    {
        if(index<0 || index>=catalog.Length) return;
        if(instances[selected]) instances[selected].SetActive(false);
        selected=index;
        if(!instances[index])
        {
            var item=Object.Instantiate(Active,mount,false);
            item.transform.localPosition=Active.mount;
            instances[index]=item.gameObject;
        }
        instances[index].SetActive(true);
        if(save)
        {
            PlayerPrefs.SetString(key,Active.name);
            PlayerPrefs.Save();
        }
    }

    public bool Draw()
    {
        float scale=Mathf.Min(1.35f,Screen.width/800f,Screen.height/(240+catalog.Length*54f));
        var old=GUI.matrix;
        GUI.matrix=Matrix4x4.TRS(new Vector3(32*scale,Screen.height*.5f-(110+catalog.Length*27)*scale,0),Quaternion.identity,Vector3.one*scale);
        GUI.color=new Color(.024f,.046f,.065f,.96f);
        GUI.DrawTexture(new Rect(0,0,286,220+catalog.Length*54),Texture2D.whiteTexture);
        GUI.color=Color.white;
        var label=new GUIStyle(GUI.skin.label){fontSize=24,fontStyle=FontStyle.Bold};
        GUI.Label(new Rect(22,22,250,42),"M4A1   /   OPTICS",label);
        label.fontSize=13;
        label.normal.textColor=new Color(.34f,.96f,.84f);
        GUI.Label(new Rect(24,66,246,26),"TOP RAIL     /     "+catalog.Length+" OPTIONS",label);
        var row=new GUIStyle(GUI.skin.button){fontSize=16,alignment=TextAnchor.MiddleLeft};
        for(int i=0;i<catalog.Length;i++)
        {
            GUI.backgroundColor=i==selected?new Color(.15f,1,.8f):Color.white;
            if(GUI.Button(new Rect(22,108+54*i,242,44),(i==selected?"   +    ":"         ")+catalog[i].title,row)) Equip(i);
        }
        GUI.backgroundColor=Color.white;
        GUI.Label(new Rect(24,112+54*catalog.Length,250,26),"EQUIPPED   /   "+Active.title,label);
        bool close=GUI.Button(new Rect(22,154+54*catalog.Length,242,42),"DONE    [ T ]");
        GUI.matrix=old;
        return close;
    }
}
