// 早期收集关卡的独立脚本。这里的移动和界面只用于这个关卡，当前 FPS 靶场请从 FPSRange.cs 开始看。

using UnityEngine;
// #if 是编译条件。启用新输入系统时才引入这个命名空间，下面的 Update 也有对应分支。
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// 这个脚本所在的物体需要相机，而且同一物体上不能重复添加此脚本。
[RequireComponent(typeof(Camera)), DisallowMultipleComponent]
public sealed class RelayRun : MonoBehaviour
{
    // body 是可碰撞的角色，field 是场地父节点，cores 数组存放三个待收集物体。
    CharacterController body;
    Transform field;
    readonly Transform[] cores = new Transform[3];
    readonly Vector3 exit = new Vector3(0,0,14);
    Material slate, ice, amber, mint, metal;
    // yaw 和 pitch 控制左右和上下视角，vertical 存竖直速度，elapsed 记录累计游戏秒数。
    float yaw, pitch, vertical, elapsed;
    int count;
    // won 表示是否胜利，active 表示是否正在控制角色，hint 是屏幕底部的提示文字。
    bool won, active;
    string hint;
    GUIStyle label;

    // 把颜色字符串转成材质。优先找 URP 着色器，找不到才尝试 Standard。
    Material Paint(string hex, float glow = 0)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = new Material(shader);
        ColorUtility.TryParseHtmlString("#" + hex, out var c);
        m.color = c;
        // glow 大于零时启用材质自发光，让收集物或提示条更容易看见。
        if (glow > 0) {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * glow);
        }
        return m;
    }

    // 用立方体搭零件。solid 为真时有碰撞，装饰线条可以传 false。
    Transform Box(string title, Vector3 pos, Vector3 size, Material mat, bool solid = true)
    {
        var t = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
        t.name = title;
        t.SetParent(field);
        t.position = pos;
        t.localScale = size;
        t.GetComponent<Renderer>().sharedMaterial = mat;
        t.GetComponent<Collider>().enabled = solid;
        return t;
    }

    // Unity 开始运行时设置透视相机，再创建场地、收集物和玩家。
    void Start()
    {
        var cam = GetComponent<Camera>();
        cam.nearClipPlane = .05f;
        cam.fieldOfView = 76;
        cam.orthographic = false;
        field = new GameObject("Relay Station").transform;
        slate = Paint("26374A");
        metal = Paint("536D80");
        ice = Paint("B3C8CD");
        amber = Paint("FF8018",1.3f);
        mint = Paint("29FBD1",1.2f);
        Box("Deck", new Vector3(0,-.25f,0),new Vector3(32,.5f,32),slate);
        // 每隔两米画一组接缝。for 循环让相同的造型可以按不同位置重复生成。
        for(int i=-14;i<=14;i+=2) {
            Box("Seam",new Vector3(i,.005f,0),new Vector3(.025f,.01f,32),metal,false);
            Box("Seam",new Vector3(0,.005f,i),new Vector3(32,.01f,.025f),metal,false);
        }
        // side 分别取负一和正一，左右两边的墙、门柱和障碍物就能共用同一套代码。
        foreach(int side in new[]{-1,1}) {
            Box("Side",new Vector3(side*16,1,0),new Vector3(1,2,32),metal);
            Box("End",new Vector3(0,1,side*16),new Vector3(32,2,1),metal);
            Box("Guide",new Vector3(side*1.7f,.015f,0),new Vector3(.09f,.02f,28),mint,false);
            Box("Gate",exit+new Vector3(side*2,2,0),new Vector3(.45f,4,.6f),ice);
            Box("Signal",exit+new Vector3(side*2,2,-.32f),new Vector3(.13f,4,.06f),mint,false);
            foreach(int z in new[]{-4,6}) {
                var p = new Vector3(side*7,1,z);
                Box("Cargo",p,new Vector3(6,2,3),metal);
                Box("Trim",p+Vector3.up*.8f,new Vector3(6.03f,.16f,3.03f),ice,false);
            }
            for(int j=-3;j<=3;j++) {
                float h = 5+Mathf.Abs(j*7+side*2)%9;
                var p = new Vector3(24*side,h/2,j*8);
                Box("Tower",p,new Vector3(6,h,6),slate,false);
                Box("Beacon",p+Vector3.up*h/2,new Vector3(6,.2f,6),mint,false);
            }
        }
        Box("Exit",exit+Vector3.up*4,new Vector3(4.5f,.4f,.6f),mint,false);
        // sites 保存三个收集点的世界坐标，循环按照相同下标把生成的物体记入 cores。
        var sites = new[]{new Vector3(0,0,-6),new Vector3(-12,0,1),new Vector3(11,0,11)};
        for(int i=0;i<sites.Length;i++) {
            Box("Pad",sites[i]+Vector3.up*.04f,new Vector3(2,.08f,2),amber,false);
            cores[i]=Box("Cell",sites[i]+Vector3.up*1.3f,Vector3.one*.75f,amber,false);
        }
        // 角色使用胶囊形控制器。中心放在一半高度处，让物体坐标落在脚底。
        body = new GameObject("Runner").AddComponent<CharacterController>();
        body.height=1.8f;
        body.radius=.35f;
        body.center=Vector3.up*.9f;
        Restart();
    }

    // 点击开始时锁定并隐藏鼠标，暂停时解除锁定并显示鼠标。
    void Capture(bool state)
    {
        active=state;
        Cursor.lockState=state ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible=!state;
    }
    // 组件停用或窗口失去焦点时要释放鼠标，方便玩家操作其他界面。
    void OnDisable() => Capture(false);
    void OnApplicationFocus(bool focus) { if(!focus && active) Capture(false); }
    // 重开时传送回起点，重新显示已收集物品，并清空计时、计数和视角。
    void Restart()
    {
        body.enabled=false;
        body.transform.position=new Vector3(0,.05f,-12);
        body.enabled=true;
        foreach(var core in cores) core.gameObject.SetActive(true);
        count=0;
        won=false;
        elapsed=yaw=pitch=vertical=0;
        hint="";
        View();
        Capture(false);
    }
    // 相机位置等于脚底位置加 1.6 米眼高，旋转由俯仰和朝向决定。
    void View() => transform.SetPositionAndRotation(body.transform.position+Vector3.up*1.6f, Quaternion.Euler(pitch,yaw,0));

    // 每帧先读取操作。下面两个编译分支读取相同的动作，后续移动代码可以共用。
    void Update()
    {
#if ENABLE_INPUT_SYSTEM
        var k=Keyboard.current;
        var m=Mouse.current;
        if(k==null || m==null) return;
        bool reset=k.rKey.wasPressedThisFrame, pause=k.escapeKey.wasPressedThisFrame;
        bool click=m.leftButton.wasPressedThisFrame, jump=k.spaceKey.wasPressedThisFrame;
        bool run=k.leftShiftKey.isPressed, use=k.eKey.wasPressedThisFrame;
        Vector2 look=m.delta.ReadValue()*.12f;
        float x=k.dKey.ReadValue()-k.aKey.ReadValue(), z=k.wKey.ReadValue()-k.sKey.ReadValue();
#else
        bool reset=Input.GetKeyDown(KeyCode.R), pause=Input.GetKeyDown(KeyCode.Escape);
        bool click=Input.GetMouseButtonDown(0), jump=Input.GetKeyDown(KeyCode.Space);
        bool run=Input.GetKey(KeyCode.LeftShift), use=Input.GetKeyDown(KeyCode.E);
        Vector2 look=new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y"))*2;
        float x=Input.GetAxisRaw("Horizontal"), z=Input.GetAxisRaw("Vertical");
#endif
        // 优先处理重新开始、胜利和暂停。return 提前结束这一帧，所以暂停时不会累计游戏时间。
        if(reset) { Restart(); return; }
        if(won) return;
        if(pause || (active && Cursor.lockState!=CursorLockMode.Locked)) { Capture(false); return; }
        if(!active) { if(click) Capture(true); return; }
        // dt 是帧间隔秒数。将每秒的变化量乘 dt 得到本帧的变化量。
        float dt=Time.deltaTime;
        elapsed+=dt;
        yaw+=look.x;
        pitch=Mathf.Clamp(pitch-look.y,-85,85);
        // 接地才能起跳，之后每帧都受向下加速度影响。这里有独立于 FPS 靶场的重力参数。
        if(body.isGrounded) vertical=jump?7:-2;
        vertical-=22*dt;
        // 限制方向长度防止斜向加速，再按左右视角旋转，让前进方向跟随镜头。
        var direction=Quaternion.Euler(0,yaw,0)*Vector3.ClampMagnitude(new Vector3(x,0,z),1);
        body.Move((direction*(run?8:4.8f)+Vector3.up*vertical)*dt);
        View();
        hint="";
        // 依次检查尚未收集的物体。continue 会跳过当前物体，接着检查下一个。
        foreach(var core in cores) {
            if(!core.gameObject.activeSelf) continue;
            core.rotation=Quaternion.Euler(35,elapsed*80,45);
            // 距离相机不超过 2.3 米时显示拾取提示，按 E 后隐藏物体并给计数加一。
            if(Vector3.Distance(core.position,transform.position)>2.3f) continue;
            hint="[ E ]   Collect cell";
            if(use) { core.gameObject.SetActive(false); count++; hint=""; }
        }
        // 进入出口两米内还要集齐三件才算胜利，否则显示出口仍锁定。
        if(Vector3.Distance(body.transform.position,exit)<2) {
            if(count==3) { won=true; Capture(false); }
            else hint="Gate locked   /   Find all 3 cells";
        }
    }

    // Unity 调用这里绘制计时、收集进度、准星和提示文字。
    void OnGUI()
    {
        if(!body) return;
        if(label==null) label=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
        float w=Screen.width,h=Screen.height;
        label.fontSize=Mathf.Clamp(Screen.height/38,13,26);
        GUI.Box(new Rect(0,0,w,46),"");
        GUI.Label(new Rect(0,0,w,46),$"RELAY   /   03      |      CELLS   {count} / 3      |      {elapsed:0.0} s",label);
        // 没在控制角色时显示开始说明或通关成绩，随后返回，避免下面的游戏提示重叠。
        if(!active) {
            GUI.Box(new Rect(0,h*.5f-58,w,116),"");
            GUI.Label(new Rect(0,h*.5f-48,w,96),won ? $"EXTRACTED    /    {elapsed:0.0} s\nR   Restart" :
                "CLICK TO PLAY\nCollect 3 orange cells, then reach the green gate\nWASD   Move     Shift   Run     Space   Jump     E   Collect",label);
            return;
        }
        GUI.Label(new Rect(w/2-16,h/2-16,32,32),"+",label);
        GUI.Label(new Rect(0,h-60,w,48),string.IsNullOrEmpty(hint) ?
            (count==3?"Return to the green gate":"Find orange cells    /    E to collect") : hint,label);
        // 前三个编号代表收集物，第四个代表出口。收集完成后才显示出口方向。
        for(int i=0;i<=3;i++) {
            if(i==3 ? count!=3 : !cores[i].gameObject.activeSelf) continue;
            Vector3 d=(i==3?exit:cores[i].position)-body.transform.position;
            // 忽略高度差，用 Atan2 计算水平方向，再求它与角色当前朝向之间的角度差。
            d.y=0;
            float angle=Mathf.DeltaAngle(yaw,Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg);
            GUI.color=i==3?Color.cyan:new Color(1,.68f,.23f);
            GUI.Label(new Rect((w-100)*(.5f+angle/360),48+i*25,100,32),
                (angle < -35?"< ":"")+Mathf.RoundToInt(d.magnitude)+" m"+(angle>35?" >":""),label);
        }
        GUI.color=Color.white;
    }
    // 关卡结束时释放创建的材质、场地和角色，防止运行时生成的资源一直被占用。
    void OnDestroy()
    {
        foreach(var mat in new[]{slate,metal,ice,amber,mint}) if(mat) Destroy(mat);
        if(field) Destroy(field.gameObject);
        if(body) Destroy(body.gameObject);
    }
}
