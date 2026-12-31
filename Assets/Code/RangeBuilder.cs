// 在游戏开始时搭建靶场。这就是编辑场景里物体不多，点击 Play 后却能看到完整场地的原因。

using UnityEngine;
// 这个命名空间提供 List，可以在运行时不断往里面添加对象。
using System.Collections.Generic;

// Build 生成靶场，BuildCarbine 生成枪身，BuildArms 创建手臂。
internal sealed class RangeBuilder
{
    // targets 记录哪些物体算靶子，paints 记录创建了哪些材质，退出时要释放它们。
    public readonly List<Transform> targets = new();
    readonly List<Material> paints = new();
    Transform field;
    internal Transform Field => field;
    // Gun 和 Flash 生成后提供给 RangeWeapon，用来移动枪身和显示火光。
    public Transform Gun { get; private set; }
    public Transform Flash { get; private set; }

    // 把六位十六进制颜色转换成材质。glow 没传时默认为 0，正数则开启自发光。
    internal Material Paint(string hex,float glow=0)
    {
        // out var color 用来接收颜色解析的输出。着色器决定表面如何响应光线。
        ColorUtility.TryParseHtmlString("#"+hex,out var color);
        var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){color=color};
        if(glow>0){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*glow);}
        paints.Add(m);
        return m;
    }

    // 通用零件工厂。传入父节点、名字、局部位置、尺寸和材质，返回生成物体的 Transform。
    internal Transform Part(Transform parent,string title,Vector3 pos,Vector3 size,Material mat,
        bool solid=false,PrimitiveType shape=PrimitiveType.Cube)
    {
        var obj=GameObject.CreatePrimitive(shape);
        obj.name=title;
        // false 表示挂到父物体下时保留本地变换，后面的 localPosition 相对于父物体。
        obj.transform.SetParent(parent,false);
        obj.transform.localPosition=pos;
        obj.transform.localScale=size;
        obj.GetComponent<Renderer>().sharedMaterial=mat;
        // Collider 控制是否参与碰撞。装饰条默认没有碰撞，地板和墙会传入 true。
        obj.GetComponent<Collider>().enabled=solid;
        return obj.transform;
    }

    // 给材质加贴图。x 和 y 控制纹理重复次数，strength 控制凹凸细节强度。
    Material Surface(Material m,string id,float x=1,float y=1,float strength=.65f)
    {
        var path="Surfaces/"+id;
        // Resources.Load 的路径相对于 Resources 目录，不需要文件扩展名。
        m.SetTexture("_BaseMap",Resources.Load<Texture2D>(path+"_Color"));
        m.SetTextureScale("_BaseMap",new(x,y));
        // 法线贴图改变表面的光照细节，不会改变碰撞体的形状。
        m.SetTexture("_BumpMap",Resources.Load<Texture2D>(path+"_NormalGL"));
        m.SetFloat("_BumpScale",strength);
        m.EnableKeyword("_NORMALMAP");
        m.SetFloat("_Smoothness",.24f);
        return m;
    }

    // FPSRange.Start 调用这里。先准备可共用的材质，再依次建立地板、墙、掩体和靶子。
    public void Build(Camera view)
    {
        var ink=Surface(Paint("838982"),"Concrete033");
        var steel=Surface(Paint("B5B6AD"),"Concrete023");
        var white=Paint("E0EBE8");
        var teal=Paint("FFAC32",.2f);
        var red=Paint("FF3814",1.4f);
        var floor=Surface(Paint("DCDDD6"),"Concrete033",6,7.5f);
        var back=Surface(Paint("A6A79E"),"Concrete023",6,1.5f);
        // Dock 07 是场景物体共同的父节点。地板中心低于零点半个厚度，所以顶面正好在零高度。
        field=new GameObject("Dock 07").transform;
        Part(field,"Deck",new(0,-.2f,9),new(24,.4f,30),floor,true);
        // 循环改变位置，重复生成地面纵线和横线。i++ 表示每轮把 i 加一。
        for(int i=-4;i<=4;i++)
            Part(field,"Lane",new(i*2.5f,.005f,9),new(.04f,.01f,30),Mathf.Abs(i)==4?teal:ink);
        for(int i=-1;i<=7;i++)
            Part(field,"Seam",new(0,.006f,3*i),new(24,.01f,.04f),ink);
        // s 分别取 -1 和 1，使用同一套坐标公式在左右两侧对称布置物体。
        foreach(int s in new[]{-1,1}){
            Part(field,"Side",new(s*12,2,9),new(.5f,4,30),ink,true);
            Part(field,"End",new(0,3,9+s*15),new(24,6,.5f),back,true);
            for(int i=0;i<10;i++){
                float z=-4+i*3;
                Part(field,"Panel",new(s*11.7f,2,z),new(.2f,3,2.86f),steel,true);
                Part(field,"Strip",new(s*11.56f,3.4f,z),new(.08f,.09f,2.5f),teal);
                Part(field,"Tower",new(s*16,2,z),new(4,8+i*7%9,2.9f),steel);
            }
            // 每一侧放三个掩体，白色装饰带只是视觉标记，不会阻挡角色。
            for(int i=0;i<3;i++){
                var p=new Vector3(s*(i==1?4:8),.6f,2+i*7);
                Part(field,"Cover",p,new(2,1.2f,2),ink,true);
                Part(field,"Band",p+Vector3.up*.38f,new(2.02f,.12f,2.02f),white);
            }
        }
        // 沿靶场后墙排列背板和指示灯。
        for(int i=-4;i<=4;i++){
            Part(field,"Backstop",new(i*2.5f,3,23.6f),new(2.4f,5,.2f),steel,true);
            Part(field,"Beacon",new(i*2.5f,5,23.45f),new(1.8f,.12f,.1f),teal);
        }
        // 数组里的每个 Vector3 都是一个靶心位置。增加或移除坐标会改变每组靶子的数量。
        foreach(var p in new Vector3[]{new(0,1.6f,8),new(-4,2,6),new(4,2,6),new(-7,2.8f,14),new(7,2.8f,14),new(-2,2,18),new(2,2,18)}){
            // 只有主体球启用碰撞，外壳和中间亮条跟随它显示，避免射线打到装饰却无法计分。
            var orb=Part(field,"Drone",p,Vector3.one*1.36f,ink,true,PrimitiveType.Sphere);
            Part(orb,"Shell",Vector3.zero,new(1.03f,.74f,1.03f),red,false,PrimitiveType.Sphere);
            Part(orb,"Core",Vector3.zero,new(1.05f,.23f,1.05f),white,false,PrimitiveType.Sphere);
            // 把主体加入命中清单，FPSRange 会用同一份清单判断命中和恢复靶子。
            targets.Add(orb);
        }
        // 调用下方的 BuildCarbine，把第一人称武器挂到相机下。
        BuildCarbine(view);

    }

    // 清理运行时生成的场地、枪身和材质。删除父物体时它下面的子物体也会被删除。
    public void Dispose()
    {
        if(field) Object.Destroy(field.gameObject);
        if(Gun) Object.Destroy(Gun.gameObject);

        foreach(var material in paints) Object.Destroy(material);
    }

    // first 是一组贴图的起始编号。手臂从 0 开始，枪身从 3 开始。
    Material AtlasMaterial(int first)
    {
        var m=Paint("FFFFFF");
        // Map 是局部方法。比如 first 为 3 时，Map(1) 读取 Resources/Atlas/T4。
        Texture2D Map(int offset) => Resources.Load<Texture2D>("Atlas/T"+(first+offset));
        // 基础色决定表面颜色，法线模拟细节，金属和遮蔽信息共用第三张贴图。
        m.SetTexture("_BaseMap",Map(0));
        m.SetTexture("_BumpMap",Map(1));
        m.SetTexture("_MetallicGlossMap",Map(2));
        m.SetTexture("_OcclusionMap",Map(2));
        m.SetFloat("_OcclusionStrength",.55f);
        m.SetFloat("_Smoothness",.8f);
        // 给着色器启用对应功能，让它在渲染时实际使用刚设置的贴图。
        m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.EnableKeyword("_OCCLUSIONMAP");
        m.EnableKeyword("_NORMALMAP");
        return m;
    }

    // 枪身挂在相机下面，所以转头时整把枪、手臂和配件会一起跟随。
    void BuildCarbine(Camera view)
    {
        Gun=new GameObject("Atlas M4A1").transform;
        Gun.SetParent(view.transform,false);
        var metal=AtlasMaterial(3);
        // Mount 每调用一次都创建一个零件。name 是层级面板中的名字，asset 用于找到资源文件。
        void Mount(string name,string asset)
        {
            var obj=new GameObject(name);
            obj.transform.SetParent(Gun,false);
            // MeshFilter 保存几何形状，MeshRenderer 负责用指定材质把它画出来。
            obj.AddComponent<MeshFilter>().sharedMesh=Resources.Load<Mesh>("Atlas/"+asset+"0");
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=metal;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        // 组装固定零件。可更换的瞄具和其他配件由 Loadout 单独创建。
        Mount("Receiver","Body");

        Mount("Handle","ChargingHandleGeometry");
        // BuildArms 创建双手。最后生成一个发光小球，开枪时短暂显示。
        BuildArms();
        Flash=Part(Gun,"Flash",new(0,.055f,.452f),new(.054f,.054f,.11f),Paint("FFAC42",4),false,PrimitiveType.Sphere);
    }

    // BuildCarbine 创建好枪身后调用这里，所有节点都相对枪身放置。
    void BuildArms()
    {
        // Support 是控制支撑手的节点，Gloved arms 才是显示手套和手臂网格的物体。
        var hand=new GameObject("Support").transform;
        hand.SetParent(Gun,false);
        var obj=new GameObject("Gloved arms");
        obj.transform.SetParent(Gun,false);
        // 蒙皮渲染器根据骨骼位置和权重让网格弯曲。普通静态模型只会整体移动。
        var skin=obj.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh=Resources.Load<Mesh>("Atlas/FieldHands");
        skin.sharedMaterial=AtlasMaterial(0);
        // 局部方法 Joint 创建并返回一根骨骼对应的 Transform，方便后面按名字找到它。
        Transform Joint(string name)
        {
            var t=new GameObject(name).transform;
            t.SetParent(Gun,false);
            return t;
        }
        // 骨骼顺序要与网格里保存的权重编号一致，随意换序可能使左手跟着右袖移动。
        skin.bones=new[]{Gun,hand,Joint("Left sleeve"),Joint("Right sleeve")};
        // Bone2 表示每个顶点最多受两根骨骼影响，并不限制整个模型只有两根骨骼。
        skin.quality=SkinQuality.Bone2;
        // 手臂换弹时可能暂时离开画面。允许屏幕外更新并设置包围盒，降低动画被提前裁掉的机会。
        skin.updateWhenOffscreen=true;
        skin.rootBone=Gun;
        skin.localBounds=new Bounds(Vector3.zero,Vector3.one*2);
        skin.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}
