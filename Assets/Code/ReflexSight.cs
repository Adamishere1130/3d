using UnityEngine;

internal sealed partial class RangeBuilder
{
    Mesh hood;
    void BuildReflexSight()
    {
        var black=Paint("202226");
        var steel=Paint("45494C");
        steel.SetFloat("_Metallic",.62f);
        Part(Gun,"Riser",new(0,.098f,-.066f),new(.05f,.038f,.082f),black);
        Part(Gun,"Sight foot",new(0,.117f,-.066f),new(.068f,.012f,.071f),steel);
        Part(Gun,"Window base",new(0,.122f,-.066f),new(.072f,.009f,.047f),black);
        for(int i=-1;i<=1;i+=2)
        {
            var dial=Part(Gun,"Dial",new(.035f*i,.114f,-.067f),new(.017f,.005f,.017f),black,false,PrimitiveType.Cylinder);
            dial.localRotation=Quaternion.Euler(0,0,90);
        }
        // Sweep a rectangular rim around a rounded sight window.
        const int count=48;
        var vertices=new Vector3[count*4];
        var triangles=new int[count*24];
        for(int i=0;i<count;i++)
        {
            float angle=i*2*Mathf.PI/count;
            float Curve(float v)=>Mathf.Sign(v)*Mathf.Pow(Mathf.Abs(v),.56f);
            float x=Curve(Mathf.Cos(angle)),y=Curve(Mathf.Sin(angle));
            for(int j=0;j<4;j++)
            {
                bool outer=j==0||j==3;
                vertices[i*4+j]=new(x*(outer?.038f:.032f),.15f+y*(outer?.031f:.025f),j<2?-.082f:-.052f);
                int a=i*4+j,b=i*4+(j+1)%4,c=(a+4)%vertices.Length,d=(b+4)%vertices.Length;
                int k=(i*4+j)*6;
                triangles[k]=a;triangles[k+1]=b;triangles[k+2]=c;
                triangles[k+3]=c;triangles[k+4]=b;triangles[k+5]=d;
            }
        }
        hood=new Mesh{name="Reflex hood",vertices=vertices,triangles=triangles};
        hood.RecalculateNormals();
        var shell=new GameObject("Reflex sight");
        shell.transform.SetParent(Gun,false);
        shell.AddComponent<MeshFilter>().sharedMesh=hood;
        shell.AddComponent<MeshRenderer>().sharedMaterial=black;
    }
}
