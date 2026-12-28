// 单件配件的数据表。挂在预制体根节点上，子物体保存模型和材质。已有配件的值可以在 Inspector 里查看。

using UnityEngine;

// Prefab root is the mounting point. Children carry the model and materials.
public sealed class WeaponAttachment : MonoBehaviour
{
    // enum 限制准星形状只能从这些选项中挑选，具体绘制在 RangeHud。
    public enum Reticle { Iron, Dot, Circle, Chevron, Cross }
    // slot 决定装在哪个槽位，title 是面板显示的名字，pattern 是瞄准时的图案。
    public string slot="TopRail";
    public string title;
    public Reticle pattern;
    // Range 限制 Inspector 滑块范围。aimFov 是开镜视野角度，数值越小，画面看上去越放大。
    [Range(10,65)] public float aimFov=46;
    // mount 是模型相对安装节点的位置，contact 是动画使用的手部接触点，两者用途不同。
    public Vector3 mount;
    public Vector3 contact;
    // 依次为手掌接触角度、弹匣拔出距离和换弹总秒数。容量由下一行单独指定。
    public float contactPitch, releaseDistance=.152f, reloadDuration=2.05f;
    public int capacity=12;
    // gripCurl 调整握把上的手指姿势，tip 决定枪口火光在枪身前后方向的位置。
    public float gripCurl, tip=.452f;
    // drum 标记弹鼓手势，lamp 表示侧配件是否支持灯光。
    public bool drum, lamp;
    // Header 只负责在 Inspector 里给字段分组。以下增减量由 StatFormula 汇总。
    [Header("Handling modifiers (additive)")]
    // 开镜时间以毫秒计，后坐力、移速和音量按百分点相加。例如移速加 5 就从 100 变为 105。
    public int adsMs, recoilPercent, speedPercent, volumePercent;
    // 横向偏移修正、每分钟射速变化量和换弹毫秒修正，负数表示降低数值。
    public int horizontalPercent, rpmDelta, reloadMs;
    // suppressFlash 为 true 时不显示枪口火光。下面三个数控制灯的范围、角度和亮度。
    public bool suppressFlash;
    public float lightRange=24, beamAngle=32, brightness=35;
    // handPose 要和手部网格中的变形名称一致，ReloadRig 才能找到专用手势。
    public string handPose;
    // lightOffset 是灯相对安装点的额外偏移，eye 是开镜对齐时枪相对相机的位置。
    public Vector3 lightOffset;
    public Vector3 eye=new(0,-.14f,.44f);
}








