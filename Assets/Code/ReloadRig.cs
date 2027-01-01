// 换弹与手部动画。用一个从 0 到 1 的进度，同时控制弹匣、手指、手腕和衣袖。

using UnityEngine;

internal sealed class ReloadRig
{
    // Transform 保存物体的位置和旋转，SkinnedMeshRenderer 让手部网格能随骨骼和手势变形。
    readonly Transform gun,left,forearm,right,triggerHand;
    readonly SkinnedMeshRenderer hands;
    // current 和 spare 分别指向正在使用和备用的弹匣。grip 是手模型局部坐标中的抓握参考点。
    Transform current,spare;
    readonly Vector3 grip=new(0,-.028f,.146f);
    readonly Loadout kit;

    // 初始化时一次性找到各个节点，模型里的名字必须和 Find 使用的字符串相同。
    public ReloadRig(Transform weapon,Loadout loadout)
    {
        gun=weapon;
        kit=loadout;
        hands=gun.GetComponentInChildren<SkinnedMeshRenderer>();
        forearm=gun.Find("Left sleeve");
        right=gun.Find("Right sleeve");
        left=gun.Find("Support");
        triggerHand=gun.Find("Trigger hand");
        current=gun.Find("Magazine");
        spare=gun.Find("Spare");
    }

    // 换弹完成时交换两个引用。刚插入的弹匣会成为下一次要拔出的旧弹匣。
    public void Commit() => (current,spare)=(spare,current);
    // InverseLerp 把时间段 a 到 b 换算为 0 到 1，SmoothStep 让动作起步和结束更柔和。
    public static float Blend(float t,float a,float b) =>
        Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

    // 让袖子的一端跟住手腕，另一端朝向预定肘部位置。
    void Sleeve(Transform bone,Vector3 wrist,Vector3 elbow,Vector3 target,Vector3 end)
    {
        // 先把目标从相机坐标转到世界，再转回枪身坐标，确保相减的两个点使用同一坐标系。
        Vector3 direction=gun.InverseTransformPoint(gun.parent.TransformPoint(end))-target;
        // 算出把原来手臂方向转向目标方向所需的旋转，再平移使手腕准确落在目标点上。
        bone.localRotation=Quaternion.FromToRotation(elbow-wrist,direction);
        bone.localPosition=target-bone.localRotation*wrist;
    }

    // t 表示换弹进度，kick 是开枪时的瞬时强度。没有换弹时 t 为 0。
    public void Pose(float t,float kick)
    {
        var magazine=kit.Mag;
        // socket 是弹匣上的接触点。弹鼓较宽，需要单独的手势和运动路径。
        triggerHand.localPosition=WeaponFit.Trigger(kit.Profile,false);
        Vector3 socket=WeaponFit.Contact(magazine,false);
        bool drum=magazine.drum;
        // 进度到 49% 时切换到备用弹匣，利用手移向画面下方的阶段隐藏新旧交替。
        bool inserting=t>=.49f;
        current.gameObject.SetActive(!inserting);
        spare.gameObject.SetActive(inserting);
        var mag=inserting?spare:current;
        bool extended=magazine.handPose=="Long";
        // slide 控制拔出和插入，away 控制离开枪身的幅度，tap 表示装好后的轻拍。
        float slide=Blend(t,.225f,extended?.378f:.36f)-Blend(t,extended?.62f:.65f,.765f);
        float away=Blend(t,.34f,.485f)-Blend(t,.49f,.67f);
        float tap=Blend(t,.765f,.79f)-Blend(t,.79f,.82f);
        // 两条路径分别用于取下和装入。长弹匣额外向侧面让出空间，减少碰到枪身的机会。
        var path=inserting?new Vector3(-.09f,-.41f,-.06f):new Vector3(-.19f,-.43f,-.095f);
        if(extended) path.x-=.05f;
        var displacement=WeaponFit.Extract(kit.Profile,magazine.releaseDistance,slide,0)-Vector3.up*(.004f*tap)
            +Quaternion.Inverse(gun.localRotation)*path*away;
        mag.localRotation=Quaternion.Euler(away*18,away*15,-away*18);
        // 旋转会带着接触点偏移。减掉旋转后的接触点，就能让弹匣围绕手抓住的位置转动。
        mag.localPosition=socket+displacement-mag.localRotation*socket;
        // reach 为 0 时手在握把，为 1 时手在弹匣。open 控制松开手指的时机。
        float reach=Blend(t,.033f,.196f)-Blend(t,.835f,.975f);
        float open=Blend(t,.005f,.065f)-Blend(t,.165f,.225f)
            +Blend(t,.785f,.85f)-Blend(t,.945f,1);
        // 宽弹匣保持拇指张开，弹鼓完全落座再从左侧松手。
        if(drum)
        {
            reach=Blend(t,.033f,.196f)-Blend(t,.826f,.975f);
            open=Blend(t,.005f,.065f)-Blend(t,.165f,.225f)+Blend(t,.803f,.86f)-Blend(t,.945f,1);
            // 弹鼓比直弹匣更宽，张开拇指时先向外让出空间。
            displacement.x-=.007f*(Blend(t,.12f,.17f)-Blend(t,.19f,.225f));
            displacement.x-=.035f*Blend(t,.795f,.85f)*(1-Blend(t,.86f,.94f));
        }
        float relax=magazine.name=="12_Carbine"?.23f:magazine.name=="06_CURVED__30"?.07f:0;
        float loosen=Mathf.Lerp(kit.Grip.gripCurl,relax,reach);
        // BlendShape 是模型预先保存的变形。权重 0 表示不使用，100 表示完全采用这套手势。
        hands.SetBlendShapeWeight(0,100*(open+(1-open)*loosen));
        float closed=100*(1-open);
        bool customMag=!string.IsNullOrEmpty(magazine.handPose);
        // 普通弹匣使用默认握姿。弹鼓或自带手势的配件改用专门的变形。
        hands.SetBlendShapeWeight(1,drum||customMag?0:closed*reach);
        // 前四个编号留给通用变形，其余按名称匹配握把或弹匣，再按手当前伸到的位置混合。
        for(int i=4;i<hands.sharedMesh.blendShapeCount;i++)
        {
            string name=hands.sharedMesh.GetBlendShapeName(i);
            float weight=name==kit.Grip.handPose?1-reach:name==magazine.handPose?reach:0;
            hands.SetBlendShapeWeight(i,weight*closed);
        }
        hands.SetBlendShapeWeight(3,drum?100*reach*(1-open):0);
        hands.SetBlendShapeWeight(2,100*kick);
        // Sin 在动作两端为零、中间最大，给手加一段绕开的弧线，减少直线穿过模型的情况。
        float arc=Mathf.Sin(reach*Mathf.PI);
        // Slerp 平滑过渡手腕旋转，Lerp 平滑过渡手的位置。减去抓握点偏移，保持手指贴近配件。
        left.localRotation=Quaternion.Slerp(Quaternion.Euler(kit.Grip.contactPitch,0,0),mag.localRotation*Quaternion.Euler(magazine.contactPitch,1,drum?22:-3),reach);
        left.localPosition=Vector3.Lerp(kit.GripPoint,socket+displacement,reach)
            +new Vector3(drum?-.155f:extended?-.143f:-.118f,drum?-.098f:extended?-.086f:-.065f,-.015f)*arc-left.localRotation*grip;
        // 左袖跟随移动的左手，右袖跟随扳机侧的手。腕部坐标根据当前手臂模型确定。
        Vector3 wrist=new(-.0767f,-.0428f,.0845f);
        Sleeve(forearm,wrist,new(-.191f,-.058f,-.088f),
            left.localPosition+left.localRotation*wrist,new(-.16f,-.44f,.37f));
        Vector3 trigger=new(.044f,-.0067f,-.232f);
        Sleeve(right,trigger,new(.22f,-.04f,-.30f),trigger+triggerHand.localPosition,new(.38f,-.39f,.16f));
    }
}










