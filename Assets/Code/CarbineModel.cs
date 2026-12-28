using UnityEngine;

internal sealed partial class RangeBuilder
{
    Material AtlasMaterial(int first)
    {
        var m=Paint("FFFFFF");
        Texture2D Map(int offset) => Resources.Load<Texture2D>("Atlas/T"+(first+offset));
        m.SetTexture("_BaseMap",Map(0));
        m.SetTexture("_BumpMap",Map(1));
        m.SetTexture("_MetallicGlossMap",Map(2));
        m.SetTexture("_OcclusionMap",Map(2));
        m.SetFloat("_OcclusionStrength",.55f);
        m.SetFloat("_Smoothness",.8f);
        m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.EnableKeyword("_OCCLUSIONMAP");
        m.EnableKeyword("_NORMALMAP");
        return m;
    }

    void BuildCarbine(Camera view)
    {
        Gun=new GameObject("Atlas M4A1").transform;
        Gun.SetParent(view.transform,false);
        var metal=AtlasMaterial(3);
        void Mount(string name,string asset)
        {
            var obj=new GameObject(name);
            obj.transform.SetParent(Gun,false);
            obj.AddComponent<MeshFilter>().sharedMesh=Resources.Load<Mesh>("Atlas/"+asset+"0");
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=metal;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Mount("Receiver","Body");

        Mount("Handle","ChargingHandleGeometry");
        Mount("Magazine","MagazineGeometry");
        Mount("Spare","MagazineGeometry");
        var grip=Paint("262629");
        Part(Gun,"Vertical grip",new(0,-.03f,.146f),new(.037f,.065f,.04f),grip,false,PrimitiveType.Cylinder);
        for(int i=0;i<9;i++)
            Part(Gun,"Grip ring",new(0,-.09f+i*.011f,.146f),new(.04f,.002f,.043f),grip,false,PrimitiveType.Cylinder);
        BuildArms();
        Flash=Part(Gun,"Flash",new(0,.055f,.452f),new(.054f,.054f,.11f),Paint("FFAC42",4),false,PrimitiveType.Sphere);
    }
}






