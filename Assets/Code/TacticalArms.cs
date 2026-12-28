using UnityEngine;

internal sealed partial class RangeBuilder
{
    void BuildArms()
    {
        var hand=new GameObject("Support").transform;
        hand.SetParent(Gun,false);
        var obj=new GameObject("Gloved arms");
        obj.transform.SetParent(Gun,false);
        var skin=obj.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh=Resources.Load<Mesh>("Atlas/GripArms");
        skin.sharedMaterial=AtlasMaterial(0);
        Transform Joint(string name)
        {
            var t=new GameObject(name).transform;
            t.SetParent(Gun,false);
            return t;
        }
        skin.bones=new[]{Gun,hand,Joint("Left sleeve"),Joint("Right sleeve")};
        skin.quality=SkinQuality.Bone2;
        skin.updateWhenOffscreen=true;
        skin.rootBone=Gun;
        skin.localBounds=new Bounds(Vector3.zero,Vector3.one*2);
        skin.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}




