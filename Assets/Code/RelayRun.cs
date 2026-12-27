using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(Camera)), DisallowMultipleComponent]
public sealed class RelayRun : MonoBehaviour
{
    CharacterController body;
    Transform field;
    readonly Transform[] cores = new Transform[3];
    readonly Vector3 exit = new Vector3(0,0,14);
    Material slate, ice, amber, mint, metal;
    float yaw, pitch, vertical, elapsed;
    int count;
    bool won, active;
    string hint;
    GUIStyle label;

    Material Paint(string hex, float glow = 0)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = new Material(shader);
        ColorUtility.TryParseHtmlString("#" + hex, out var c);
        m.color = c;
        if (glow > 0) {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * glow);
        }
        return m;
    }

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
        for(int i=-14;i<=14;i+=2) {
            Box("Seam",new Vector3(i,.005f,0),new Vector3(.025f,.01f,32),metal,false);
            Box("Seam",new Vector3(0,.005f,i),new Vector3(32,.01f,.025f),metal,false);
        }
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
        var sites = new[]{new Vector3(0,0,-6),new Vector3(-12,0,1),new Vector3(11,0,11)};
        for(int i=0;i<sites.Length;i++) {
            Box("Pad",sites[i]+Vector3.up*.04f,new Vector3(2,.08f,2),amber,false);
            cores[i]=Box("Cell",sites[i]+Vector3.up*1.3f,Vector3.one*.75f,amber,false);
        }
        body = new GameObject("Runner").AddComponent<CharacterController>();
        body.height=1.8f;
        body.radius=.35f;
        body.center=Vector3.up*.9f;
        Restart();
    }

    void Capture(bool state)
    {
        active=state;
        Cursor.lockState=state ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible=!state;
    }
    void OnDisable() => Capture(false);
    void OnApplicationFocus(bool focus) { if(!focus && active) Capture(false); }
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
    void View() => transform.SetPositionAndRotation(body.transform.position+Vector3.up*1.6f, Quaternion.Euler(pitch,yaw,0));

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
        if(reset) { Restart(); return; }
        if(won) return;
        if(pause || (active && Cursor.lockState!=CursorLockMode.Locked)) { Capture(false); return; }
        if(!active) { if(click) Capture(true); return; }
        float dt=Time.deltaTime;
        elapsed+=dt;
        yaw+=look.x;
        pitch=Mathf.Clamp(pitch-look.y,-85,85);
        if(body.isGrounded) vertical=jump?7:-2;
        vertical-=22*dt;
        var direction=Quaternion.Euler(0,yaw,0)*Vector3.ClampMagnitude(new Vector3(x,0,z),1);
        body.Move((direction*(run?8:4.8f)+Vector3.up*vertical)*dt);
        View();
        hint="";
        foreach(var core in cores) {
            if(!core.gameObject.activeSelf) continue;
            core.rotation=Quaternion.Euler(35,elapsed*80,45);
            if(Vector3.Distance(core.position,transform.position)>2.3f) continue;
            hint="[ E ]   Collect cell";
            if(use) { core.gameObject.SetActive(false); count++; hint=""; }
        }
        if(Vector3.Distance(body.transform.position,exit)<2) {
            if(count==3) { won=true; Capture(false); }
            else hint="Gate locked   /   Find all 3 cells";
        }
    }

    void OnGUI()
    {
        if(!body) return;
        if(label==null) label=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
        float w=Screen.width,h=Screen.height;
        label.fontSize=Mathf.Clamp(Screen.height/38,13,26);
        GUI.Box(new Rect(0,0,w,46),"");
        GUI.Label(new Rect(0,0,w,46),$"RELAY   /   03      |      CELLS   {count} / 3      |      {elapsed:0.0} s",label);
        if(!active) {
            GUI.Box(new Rect(0,h*.5f-58,w,116),"");
            GUI.Label(new Rect(0,h*.5f-48,w,96),won ? $"EXTRACTED    /    {elapsed:0.0} s\nR   Restart" :
                "CLICK TO PLAY\nCollect 3 orange cells, then reach the green gate\nWASD   Move     Shift   Run     Space   Jump     E   Collect",label);
            return;
        }
        GUI.Label(new Rect(w/2-16,h/2-16,32,32),"+",label);
        GUI.Label(new Rect(0,h-60,w,48),string.IsNullOrEmpty(hint) ?
            (count==3?"Return to the green gate":"Find orange cells    /    E to collect") : hint,label);
        for(int i=0;i<=3;i++) {
            if(i==3 ? count!=3 : !cores[i].gameObject.activeSelf) continue;
            Vector3 d=(i==3?exit:cores[i].position)-body.transform.position;
            d.y=0;
            float angle=Mathf.DeltaAngle(yaw,Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg);
            GUI.color=i==3?Color.cyan:new Color(1,.68f,.23f);
            GUI.Label(new Rect((w-100)*(.5f+angle/360),48+i*25,100,32),
                (angle < -35?"< ":"")+Mathf.RoundToInt(d.magnitude)+" m"+(angle>35?" >":""),label);
        }
        GUI.color=Color.white;
    }
    void OnDestroy()
    {
        foreach(var mat in new[]{slate,metal,ice,amber,mint}) if(mat) Destroy(mat);
        if(field) Destroy(field.gameObject);
        if(body) Destroy(body.gameObject);
    }
}
