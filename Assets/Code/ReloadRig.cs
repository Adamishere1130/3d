using UnityEngine;

internal sealed class ReloadRig
{
    readonly Transform gun,left,forearm,right;
    readonly SkinnedMeshRenderer hands;
    Transform current,spare;
    readonly Vector3 grip=new(0,-.028f,.146f);
    readonly Vector3 socket=new(-.002f,-.076f,-.004f);

    public ReloadRig(Transform weapon)
    {
        gun=weapon;
        hands=gun.GetComponentInChildren<SkinnedMeshRenderer>();
        forearm=gun.Find("Left sleeve");
        right=gun.Find("Right sleeve");
        left=gun.Find("Support");
        current=gun.Find("Magazine");
        spare=gun.Find("Spare");
    }

    public void Commit() => (current,spare)=(spare,current);
    public static float Blend(float t,float a,float b) =>
        Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

    void Sleeve(Transform bone,Vector3 wrist,Vector3 elbow,Vector3 target,Vector3 end)
    {
        Vector3 direction=gun.InverseTransformPoint(gun.parent.TransformPoint(end))-target;
        bone.localRotation=Quaternion.FromToRotation(elbow-wrist,direction);
        bone.localPosition=target-bone.localRotation*wrist;
    }

    public void Pose(float t,float kick)
    {
        bool inserting=t>=.49f;
        current.gameObject.SetActive(!inserting);
        spare.gameObject.SetActive(inserting);
        var mag=inserting?spare:current;
        float slide=Blend(t,.225f,.36f)-Blend(t,.65f,.765f);
        float away=Blend(t,.34f,.485f)-Blend(t,.49f,.67f);
        float tap=Blend(t,.765f,.79f)-Blend(t,.79f,.82f);
        var path=inserting?new Vector3(-.09f,-.41f,-.06f):new Vector3(-.19f,-.43f,-.095f);
        var displacement=new Vector3(0,-.152f*slide-.004f*tap,.012f*slide)
            +Quaternion.Inverse(gun.localRotation)*path*away;
        mag.localRotation=Quaternion.Euler(away*18,away*15,-away*18);
        mag.localPosition=socket+displacement-mag.localRotation*socket;
        float reach=Blend(t,.048f,.196f)-Blend(t,.835f,.975f);
        float open=Blend(t,.005f,.065f)-Blend(t,.165f,.225f)
            +Blend(t,.785f,.85f)-Blend(t,.945f,1);
        hands.SetBlendShapeWeight(0,100*open);
        hands.SetBlendShapeWeight(1,100*reach*(1-open));
        hands.SetBlendShapeWeight(2,100*kick);
        float arc=Mathf.Sin(reach*Mathf.PI);
        left.localRotation=Quaternion.Slerp(Quaternion.identity,mag.localRotation*Quaternion.Euler(-8,1,-3),reach);
        left.localPosition=Vector3.Lerp(grip,socket+displacement,reach)
            +new Vector3(-.118f,-.065f,-.015f)*arc-left.localRotation*grip;
        Vector3 wrist=new(-.0767f,-.0428f,.0845f);
        Sleeve(forearm,wrist,new(-.191f,-.058f,-.088f),
            left.localPosition+left.localRotation*wrist,new(-.16f,-.44f,.37f));
        Vector3 trigger=new(.044f,-.0067f,-.232f);
        Sleeve(right,trigger,new(.22f,-.04f,-.30f),trigger,new(.38f,-.39f,.16f));
    }
}




