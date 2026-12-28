using UnityEngine;
using System.Collections.Generic;

internal sealed partial class RangeBuilder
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

    Material Surface(Material m,string id,float x=1,float y=1,float strength=.65f)
    {
        var path="Surfaces/"+id;
        m.SetTexture("_BaseMap",Resources.Load<Texture2D>(path+"_Color"));
        m.SetTextureScale("_BaseMap",new(x,y));
        m.SetTexture("_BumpMap",Resources.Load<Texture2D>(path+"_NormalGL"));
        m.SetFloat("_BumpScale",strength);
        m.EnableKeyword("_NORMALMAP");
        m.SetFloat("_Smoothness",.24f);
        return m;
    }

    public void Build(Camera view)
    {
        var ink=Surface(Paint("838982"),"Concrete033");
        var steel=Surface(Paint("B5B6AD"),"Concrete023");
        var white=Paint("E0EBE8");
        var teal=Paint("FFAC32",.2f);
        var red=Paint("FF3814",1.4f);
        var floor=Surface(Paint("DCDDD6"),"Concrete033",6,7.5f);
        var back=Surface(Paint("A6A79E"),"Concrete023",6,1.5f);
        field=new GameObject("Dock 07").transform;
        Part(field,"Deck",new(0,-.2f,9),new(24,.4f,30),floor,true);
        for(int i=-4;i<=4;i++)
            Part(field,"Lane",new(i*2.5f,.005f,9),new(.04f,.01f,30),Mathf.Abs(i)==4?teal:ink);
        for(int i=-1;i<=7;i++)
            Part(field,"Seam",new(0,.006f,3*i),new(24,.01f,.04f),ink);
        foreach(int s in new[]{-1,1}){
            Part(field,"Side",new(s*12,2,9),new(.5f,4,30),ink,true);
            Part(field,"End",new(0,3,9+s*15),new(24,6,.5f),back,true);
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
        BuildCarbine(view);

    }

    public void Dispose()
    {
        if(field) Object.Destroy(field.gameObject);
        if(Gun) Object.Destroy(Gun.gameObject);

        foreach(var material in paints) Object.Destroy(material);
    }
}











