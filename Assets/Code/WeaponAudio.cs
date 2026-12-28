// 不依赖外部音频文件。需要时生成一小段波形，分别模拟开枪声和命中提示音。

using UnityEngine;

internal sealed class WeaponAudio
{
    // AudioSource 像扬声器，AudioClip 是交给它播放的数据。shot 和 ping 分开缓存。
    readonly AudioSource speaker;
    AudioClip shot, ping;

    // 初始化时关闭自动播放，等实际开枪或命中才播放。
    public WeaponAudio(AudioSource source)
    {
        speaker = source;
        speaker.playOnAwake = false;
    }

    // metal 为 true 生成命中音，否则生成开枪声。
    static AudioClip Sound(bool metal)
    {
        // 每秒 24000 个采样点。7200 个数能存 0.3 秒的单声道声音。
        var samples=new float[7200];
        // 固定随机种子 32，每次重新生成的噪声序列一致，也不会改变后坐力的随机数。
        var noise=new System.Random(32);
        for(int i=0;i<samples.Length;i++){
            // 数组下标除以采样率得到当前秒数。Exp 让声音逐渐减弱，Sin 产生周期振动。
            float t=i/24000f;
            samples[i]=Mathf.Exp(-t*(metal?19:31))*(metal?
                .35f*Mathf.Sin(t*6500):.52f*((float)noise.NextDouble()*2-1)+.42f*Mathf.Sin(t*520));
        }
        // 创建音频容器后还要用 SetData 把刚算出的波形写进去。
        var clip=AudioClip.Create(metal?"Hit":"Burst",samples.Length,1,24000,false);
        // 如果创建或写入失败，释放残留对象并返回 null，后面会跳过播放。
        if(!clip || !clip.SetData(samples,0))
        {
            if(clip) Object.Destroy(clip);
            return null;
        }
        return clip;
    }


    // hit 决定用哪种声音，gain 是枪声的音量系数，没传时默认是 1。
    public void Play(bool hit,float gain=1f)
    {
        // 音源被删除或禁用时直接退出，防止对不可用的组件播放。
        if(!speaker || !speaker.isActiveAndEnabled) return;
        // Runtime clips can disappear after an editor reload or audio reset.
        // ref 让 clip 成为 ping 或 shot 的别名，给它赋值也会更新对应缓存。
        ref AudioClip clip = ref (hit ? ref ping : ref shot);
        // 首次使用或缓存丢失时才生成。生成成功后才调用 PlayOneShot，避免空音频警告。
        if(!clip) clip = Sound(hit);
        if(clip) speaker.PlayOneShot(clip, hit ? 1f : .5f*gain);
    }

    // 退出场景时先停播，再销毁代码动态创建的两个音频片段。
    public void Dispose()
    {
        if(speaker) speaker.Stop();
        if(shot) Object.Destroy(shot);
        if(ping) Object.Destroy(ping);
    }
}





