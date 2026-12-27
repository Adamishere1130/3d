using UnityEngine;

internal sealed class WeaponAudio
{
    readonly AudioSource speaker;
    AudioClip shot, ping;

    public WeaponAudio(AudioSource source)
    {
        speaker = source;
        speaker.playOnAwake = false;
    }

    static AudioClip Sound(bool metal)
    {
        var samples=new float[7200];
        var noise=new System.Random(32);
        for(int i=0;i<samples.Length;i++){
            float t=i/24000f;
            samples[i]=Mathf.Exp(-t*(metal?19:31))*(metal?
                .35f*Mathf.Sin(t*6500):.52f*((float)noise.NextDouble()*2-1)+.42f*Mathf.Sin(t*520));
        }
        var clip=AudioClip.Create(metal?"Hit":"Burst",samples.Length,1,24000,false);
        if(!clip || !clip.SetData(samples,0))
        {
            if(clip) Object.Destroy(clip);
            return null;
        }
        return clip;
    }


    public void Play(bool hit)
    {
        if(!speaker || !speaker.isActiveAndEnabled) return;
        // Runtime clips can disappear after an editor reload or audio reset.
        ref AudioClip clip = ref (hit ? ref ping : ref shot);
        if(!clip) clip = Sound(hit);
        if(clip) speaker.PlayOneShot(clip, hit ? 1f : .5f);
    }

    public void Dispose()
    {
        if(speaker) speaker.Stop();
        if(shot) Object.Destroy(shot);
        if(ping) Object.Destroy(ping);
    }
}

