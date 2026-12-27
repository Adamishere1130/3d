using UnityEngine;
using System.Collections.Generic;

internal sealed class RangeBuilder
{
    public readonly List<Transform> targets = new();
    readonly List<Material> paints = new();
    Transform field;
    public Transform Gun { get; private set; }
    public Transform Flash { get; private set; }

    Material Paint(string hex,float glow=0)
    {
        ColorUtility.TryParseHtmlString("#"+hex,out var color);
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){color=color};
        if(glow>0){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*glow);}
        paints.Add(m);
        return m;
    }

    Transform Part(Transform parent,string title,Vector3 pos,Vector3 size,Material mat,
        bool solid=false,PrimitiveType shape=PrimitiveType.Cube)
    {
        var obj=GameObject.CreatePrimitive(shape);
        obj.name=title;
        obj.transform.SetParent(parent,false);
        obj.transform.localPosition=pos;
        obj.transform.localScale=size;
        obj.GetComponent<Renderer>().sharedMaterial=mat;
        obj.GetComponent<Collider>().enabled=solid;
        return obj.transform;
    }

    public void Build(Camera view)
    {
        var ink=Paint("142336");
        var steel=Paint("425D71");
        var white=Paint("E0EBE8");
        var teal=Paint("17CFCD",1);
        var red=Paint("FF3814",1.4f);
        var gold=Paint("FFAE35",2);
        field=new GameObject("Dock 07").transform;
        Part(field,"Deck",new(0,-.2f,9),new(24,.4f,30),steel,true);
        for(int i=-4;i<=4;i++)
            Part(field,"Lane",new(i*2.5f,.005f,9),new(.04f,.01f,30),Mathf.Abs(i)==4?teal:ink);
        for(int i=-1;i<=7;i++)
            Part(field,"Seam",new(0,.006f,3*i),new(24,.01f,.04f),ink);
        foreach(int s in new[]{-1,1}){
            Part(field,"Side",new(s*12,2,9),new(.5f,4,30),ink,true);
            Part(field,"End",new(0,3,9+s*15),new(24,6,.5f),ink,true);
            for(int i=0;i<10;i++){
                float z=-4+i*3;
                Part(field,"Panel",new(s*11.7f,2,z),new(.2f,3,2.86f),steel,true);
                Part(field,"Strip",new(s*11.56f,3.4f,z),new(.08f,.09f,2.5f),teal);
                Part(field,"Tower",new(s*16,2,z),new(4,8+i*7%9,2.9f),steel);
            }
            for(int i=0;i<3;i++){
                var p=new Vector3(s*(i==1?4:8),.6f,2+i*7);
                Part(field,"Cover",p,new(2,1.2f,2),ink,true);
                Part(field,"Band",p+Vector3.up*.38f,new(2.02f,.12f,2.02f),white);
            }
        }
        for(int i=-4;i<=4;i++){
            Part(field,"Backstop",new(i*2.5f,3,23.6f),new(2.4f,5,.2f),steel,true);
            Part(field,"Beacon",new(i*2.5f,5,23.45f),new(1.8f,.12f,.1f),teal);
        }
        foreach(var p in new Vector3[]{new(0,1.6f,8),new(-4,2,6),new(4,2,6),new(-7,2.8f,14),new(7,2.8f,14),new(-2,2,18),new(2,2,18)}){
            var orb=Part(field,"Drone",p,Vector3.one*1.36f,ink,true,PrimitiveType.Sphere);
            Part(orb,"Shell",Vector3.zero,new(1.03f,.74f,1.03f),red,false,PrimitiveType.Sphere);
            Part(orb,"Core",Vector3.zero,new(1.05f,.23f,1.05f),white,false,PrimitiveType.Sphere);
            targets.Add(orb);
        }
        var gun=new GameObject("Carbine").transform;
        gun.SetParent(view.transform,false);
        Part(gun,"Body",Vector3.zero,new(.105f,.12f,.36f),ink);
        Part(gun,"Shroud",new(0,.012f,.15f),new(.113f,.09f,.18f),white);
        Part(gun,"Barrel",new(0,.01f,.26f),new(.06f,.06f,.12f),steel);
        Part(gun,"Sight",new(0,.072f,-.05f),new(.054f,.035f,.08f),steel);
        Part(gun,"Dot",new(0,.074f,-.092f),new(.024f,.012f,.006f),teal);
        for(int i=0;i<4;i++)Part(gun,"Vent",new(0,.06f,.09f+i*.04f),new(.09f,.012f,.018f),ink);
        Flash=Part(gun,"Flash",new(0,.01f,.37f),new(.09f,.09f,.18f),gold,false,PrimitiveType.Sphere);
        Gun = gun;
    }

    public void Dispose()
    {
        if(field) Object.Destroy(field.gameObject);
        if(Gun) Object.Destroy(Gun.gameObject);
        foreach(var material in paints) Object.Destroy(material);
    }
}

