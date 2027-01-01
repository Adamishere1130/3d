// 将各槽配件合并为一组游戏数值。想修改加成规则时从 Calculate 开始。

using UnityEngine;

// 预览、基础值和实战共用这个公式。
internal static class StatFormula
{
    // factory 为真时比较基础配置。previewSlot 指定要临时替换的槽，candidate 是候选配件。
    public static WeaponStats Calculate(GunProfile gun, AttachmentSystem[] slots, bool factory = false,
        int previewSlot = -1, WeaponAttachment candidate = null)
    {
        // 先从武器自身的数值开始。ads 是开镜毫秒数，kick、speed、volume 用百分数表示。
        int ads=gun.Ads, kick=gun.Kick, speed=gun.Speed, volume=100;
        int ammo=12, horizontal=gun.Lateral, rpm=gun.Rpm, reloadMs=gun.Reload;
        float seconds=2.05f, magnification=1;
        // for 从下标 0 开始，每轮 i 加 1，到达数组长度时结束，所以每个槽只处理一次。
        for(int i=0;i<slots.Length;i++)
        {
            // 先判断是否正在预览这个槽，否则按 factory 选择该槽的第一个配件或当前装备。
            var item=i==previewSlot?candidate:factory?slots[i].Item(0):slots[i].Active;
            // += 把每件配件的修正加到累计值上。例如基础 100 加 5 再减 10，最终得到 95。
            ads+=item.adsMs;
            kick+=item.recoilPercent;
            horizontal+=item.horizontalPercent;
            rpm+=item.rpmDelta;
            reloadMs+=item.reloadMs;
            speed+=item.speedPercent;
            volume+=item.volumePercent;
            // 弹匣直接指定容量和基础换弹秒数。其他配件的时间增减先另存为毫秒，最后一起换算。
            if(item.slot=="Magazine")
            {
                ammo=item.capacity;
                seconds=item.reloadDuration;
            }
            // 用视野半角的正切之比估算相对 46 度视野的放大倍数。Deg2Rad 把角度换成弧度。
            if(item.slot=="TopRail")
                magnification=Mathf.Tan(23*Mathf.Deg2Rad)/Mathf.Tan(.5f*item.aimFov*Mathf.Deg2Rad);
        }
        // Clamp 把结果限制在最小值与最大值之间。按参数名传值，便于看清每项对应哪个属性。
        return new WeaponStats(
            adsMs: Mathf.Clamp(ads,60,500),
            recoil: Mathf.Clamp(kick,20,180),
            mobility: Mathf.Clamp(speed,50,130),
            volume: Mathf.Clamp(volume,0,100),
            capacity: ammo,
            // 1000 毫秒等于 1 秒，先把修正换成秒再与弹匣的基础时间相加。
            reload: Mathf.Clamp(seconds+reloadMs*.001f,.8f,4),
            horizontal: Mathf.Clamp(horizontal,20,180),
            rpm: Mathf.Clamp(rpm,240,900),
            // 先乘 10 再四舍五入，最后除以 10，保留一位小数。
            zoom: Mathf.Round(magnification*10)/10);
    }
}

// 一套配置在某一刻的计算结果。readonly struct 是创建后不能再改字段的值类型，换件时生成一份新结果。

internal readonly struct WeaponStats
{
    // Rpm 是每分钟发数，Horizontal 是水平后坐力百分比。AdsMs 是开镜毫秒数。
    public readonly int Rpm, Horizontal;
    public readonly int AdsMs, Recoil, Mobility, Volume, Capacity;
    // Reload 用秒表示，Zoom 是面板展示的相对放大倍数。
    public readonly float Reload, Zoom;

    internal WeaponStats(int adsMs, int recoil, int mobility, int volume, int capacity,
        float reload, int horizontal, int rpm, float zoom)
    {
        AdsMs = adsMs;
        Recoil = recoil;
        Mobility = mobility;
        Volume = volume;
        Capacity = capacity;
        Reload = reload;
        Horizontal = horizontal;
        Rpm = rpm;
        Zoom = zoom;
    }
}
