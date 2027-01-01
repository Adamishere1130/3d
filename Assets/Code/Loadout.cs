// 整把枪的配件管理器。每个槽由 AttachmentSystem 管理，换件后统一更新实战属性和预览。

using UnityEngine;

internal sealed class Loadout
{
    // 五个页签按下标对应瞄具、枪口、握把、弹匣和侧导轨。调整顺序时需要同步检查下方索引。
    internal static readonly string[] SlotNames={"TopRail","Muzzle","Grip","Magazine","Side"};
    public string OptionId(int slot,int index)=>slots[slot].Item(index).name;
    public string ItemId(int slot) => slots[slot].Active.name;
    public int Find(int slot,string id)
    {
        for(int i=0;i<OptionCount(slot);i++)
            if(slots[slot].Item(i).name==id) return i;
        return -1;
    }
    readonly string[] tabs={"OPTICS","MUZZLE","GRIP","MAG","SIDE"};
    readonly AttachmentSystem[] slots;
    // spare 是换弹时手里拿的新弹匣。lamp 是真正照亮场景的灯光组件。
    readonly AttachmentSystem spare;
    readonly Light lamp;
    // tab 表示当前打开的页签。Stats 随装备更新，factory 保存各槽第 0 项组成的基础值。
    int tab;
    public WeaponStats Stats { get; private set; }
    WeaponStats factory;
    readonly Transform root;
    readonly GameObject[] bodies=new GameObject[GunProfile.All.Length];
    readonly bool player;
    int gunIndex, playerGun;
    public GunProfile Profile=>GunProfile.All[gunIndex];
    public Vector3 SightEye=>Optics.Active.eye-Profile.Offset(0);
    // 短护木上的斜握把向后错开，避免松指时手背撞到前端护圈。
    public Vector3 GripPoint=>Grip.contact+GripMount;
    Vector3 GripMount=>Profile.Offset(2)+(Profile.Asset=="mp5a5" && Grip.contactPitch<0?new Vector3(0,-.010f,-.004f):Vector3.zero);
    public Vector3 FlashPoint=>new Vector3(0,.055f,Muzzle.tip)+Profile.Barrel;

    // 选枪只改变自己的装备，绝不重置本局弹量和射击记录。
    public void SelectGun(int index,bool save=false)
    {
        if(index<0 || index>=bodies.Length) return;
        var next=GunProfile.All[index];
        if(root)
        {
            if(!bodies[index])
            {
                var prefab=Resources.Load<GameObject>("Armory/"+next.Asset);
                if(!prefab) return;
                bodies[index]=Object.Instantiate(prefab,root,false);
            }
            bodies[gunIndex].SetActive(false);
            bodies[index].SetActive(true);
            for(int i=0;i<slots.Length;i++) slots[i].Align(next.Offset(i));
        }
        gunIndex=index;
        slots[2].Align(GripMount);
        factory=StatFormula.Calculate(Profile,slots,true);
        Stats=StatFormula.Calculate(Profile,slots);
        if(lamp) RefreshLight();
        if(save && player && playerSlots==null)
        {
            PlayerPrefs.SetInt("Atlas.Primary",index);
            PlayerPrefs.Save();
        }
    }
    bool lit;
    // 这些简写属性给其他脚本提供直接入口，例如 kit.Mag 就是当前弹匣的数据。
    public AttachmentSystem Optics=>slots[0];
    public WeaponAttachment Muzzle=>slots[1].Active;
    public WeaponAttachment Grip=>slots[2].Active;
    public WeaponAttachment Mag=>slots[3].Active;
    public float LightSide=>slots[4].Active.mount.x;
    public bool HasLight=>slots[4].Active.lamp;
    public int Tab=>tab;

    // 只读取已装备的编号。顺序为瞄具、枪口、握把、弹匣和侧导轨。
    // 机器人试算属性只读取预制体数据，不生成模型，也不保存到 PlayerPrefs。
    public int SlotCount => slots.Length;
    public int OptionCount(int slot) => slots[slot].Count;
    public WeaponStats PreviewStats(int slot, int index)
        => StatFormula.Calculate(Profile,slots, false, slot, slots[slot].Item(index));

    int[] playerSlots;
    int playerTab;
    bool playerLight;

    // 连续试玩只在进入时保存一次。退出机器人模式后恢复玩家的配件、页签和灯光。
    public void SetBotMode(bool active)
    {
        if (active == (playerSlots != null)) return;
        if (active)
        {
            playerSlots = new int[slots.Length];
            for (int i = 0; i < slots.Length; i++) playerSlots[i] = slots[i].Index;
            playerGun=gunIndex;
            playerTab = tab;
            playerLight = lit;
            return;
        }
        for (int i = 0; i < slots.Length; i++)
            if (slots[i].Index != playerSlots[i]) ActorActions.Equip(this,i,playerSlots[i]);
        SelectGun(playerGun);
        tab = playerTab;
        lit = playerLight;
        playerSlots = null;
        RefreshLight();
    }

    public int SlotIndex(int slot) => slots[slot].Index;

    // 创建整套配件和灯光。Transform gun 是所有配件共用的枪身父节点。
    public Loadout(Transform gun,bool player=true)
    {
        root=gun;
        this.player=player;
        slots=System.Array.ConvertAll(SlotNames,slot=>new AttachmentSystem(gun,slot,null,player));
        if(gun) bodies[0]=gun.Find("M4A1").gameObject;
        SelectGun(0);
        if(player && gun) SelectGun(PlayerPrefs.GetInt("Atlas.Primary",0));
        if(!gun) return;
        spare=new AttachmentSystem(gun,"Magazine","Spare",player);
        lamp=new GameObject("Weapon light").AddComponent<Light>();
        lamp.transform.SetParent(gun,false);
        // Spot 是锥形聚光灯。先设置默认值，再由 RefreshLight 应用实际侧配件的参数。
        lamp.type=LightType.Spot;
        lamp.range=24;
        lamp.spotAngle=32;
        lamp.innerSpotAngle=17;
        lamp.intensity=35;
        lamp.color=new Color(1,.96f,.89f);
        RefreshLight();
    }

    // 更换侧导轨或按 F 后都要更新灯的角度、位置、范围和开关。
    void RefreshLight()
    {
        var side=slots[4].Active;
        lamp.range=side.lightRange;
        lamp.spotAngle=side.beamAngle;
        lamp.innerSpotAngle=side.beamAngle*.52f;
        lamp.intensity=side.brightness;
        Vector3 p=side.mount+Profile.Side;
        // 如果配件没有额外指定光源偏移就用默认位置，否则使用预制体中的设置。
        lamp.transform.localPosition=p+(side.lightOffset==Vector3.zero
            ? new Vector3(Mathf.Sign(p.x)*.032f,0,.052f) : side.lightOffset);
        // 配件支持灯光且玩家打开了开关，灯才会亮。
        lamp.enabled=HasLight && lit;
    }
    // !lit 把开变关、关变开。改完状态要立即刷新场景中的灯。
    public void ToggleLight(){lit=!lit;RefreshLight();}

    // slot 表示哪个槽，index 表示这个槽里的第几件，编号都从零开始。
    internal void Install(int slot,int index,bool save)
    {
        if (save) tab = slot;
        slots[slot].Equip(index, save && player && playerSlots == null);
        if(slot==2) slots[slot].Align(GripMount);
        // 每次真正换件都重算整套属性，避免重复穿脱时数值不断累加。
        Stats=StatFormula.Calculate(Profile,slots);
        // 弹匣是第 4 个槽，索引为 3。备用件也要切成同一款，避免换弹中途模型突然改变。
        if(slot==3 && spare!=null) spare.Equip(index,false);
        if(slot==4 && lamp) RefreshLight();
    }

    // 绘制改枪面板。返回 true 表示点击了完成，FPSRange 会退出展示模式。
    public bool Draw()
    {
        // 暂存原来的界面变换，再根据屏幕宽高缩放，避免小窗口中按钮超出屏幕。
        var old=GUI.matrix;
        float scale=Mathf.Min(Screen.width/1030f,Screen.height/580f,2f);
        GameUI.SetOrigin(22*scale, Screen.height*.5f-245*scale, scale);
        GameUI.Bar(0,0,384,490,new Color(.024f,.046f,.065f,.97f));
        var label=GameUI.Bold(14);
        var button=new GUIStyle(GUI.skin.button){fontSize=13,fontStyle=FontStyle.Bold};
        Color accent=new(.29f,1,.82f);
        // 枪型增多后每页仍保留三把枪，避免按钮超出面板。
        int page=gunIndex/3*3;
        bool paged=GunProfile.All.Length>3;
        if(paged && GUI.Button(new Rect(334,13,32,42),">",button)) SelectGun(page+3<GunProfile.All.Length?page+3:0,true);
        float width=paged?104:117;
        for(int i=page;i<Mathf.Min(page+3,GunProfile.All.Length);i++)
        {
            GUI.backgroundColor=i==gunIndex?accent:Color.white;
            if(GUI.Button(new Rect(18+(i-page)*width,13,width-3,42),GunProfile.All[i].Name,button)) SelectGun(i,true);
        }
        for(int i=0;i<tabs.Length;i++)
        {
            GUI.backgroundColor=tab==i?accent:Color.white;
            if(GUI.Button(new Rect(18+i*70,66,68,40),tabs[i],button)) tab=i;
        }
        // 页签可能刚刚变化，因此重新取得该槽位。preview 为 null 表示没有正在预览的候选件。
        var group=slots[tab];
        WeaponAttachment preview=null;
        button.fontSize=16;
        for(int i=0;i<group.Count;i++)
        {
            GUI.backgroundColor=group.Index==i?accent:Color.white;
            var rect=new Rect(18,114+i*32,348,30);
            // 鼠标移到未装备的按钮上只预览数值，真正点击才会调用 Select 换件。
            if(i!=group.Index && rect.Contains(Event.current.mousePosition)) preview=group.Item(i);
            if(GUI.Button(rect,(group.Index==i?" +   ":"")+group.Title(i),button))
                ActorActions.Equip(this,tab,i,true);
        }
        GUI.backgroundColor=Color.white;
        label.fontSize=14;
        label.normal.textColor=accent;
        GUI.Label(new Rect(18,378,348,36),tab==4&&HasLight?"F   /   LIGHT    "+slots[4].Active.lightRange+" m    "+slots[4].Active.beamAngle+" deg":"EQUIPPED    /    "+group.Active.title,label);
        button.fontSize=12;
        for(int i=0;i<KitPresets.Labels.Length;i++)
            if(GUI.Button(new Rect(18+87*i,427,84,44),KitPresets.Labels[i],button))
            {
                int currentTab=tab;
                KitPresets.Apply(this,i,true);
                tab=currentTab;
            }
        bool close=GUI.Button(new Rect(279,427,87,44),"DONE [ T ]",button);
        GameUI.SetOrigin(Screen.width-592*scale, Screen.height-267*scale, scale);
        // 平常比较基础与已装备。悬停时比较已装备与候选配置，候选值只传给面板。
        if(preview==null) StatPanel.Draw(factory,Stats,null);
        else StatPanel.Draw(Stats,StatFormula.Calculate(Profile,slots,false,tab,preview),preview.title);
        // 恢复原来的绘图坐标，避免其他界面跟着偏移和缩放。
        GUI.matrix=old;
        return close;
    }
}

