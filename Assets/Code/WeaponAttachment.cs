using UnityEngine;

// Prefab root is the mounting point. Children carry the model and materials.
public sealed class WeaponAttachment : MonoBehaviour
{
    public enum Reticle { Iron, Dot, Circle, Chevron, Cross }
    public string slot="TopRail";
    public string title;
    public Reticle pattern;
    [Range(10,65)] public float aimFov=46;
    public Vector3 mount;
    public Vector3 eye=new(0,-.14f,.44f);
}
