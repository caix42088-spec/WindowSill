namespace WindowSill;
public static class Signal {
    public static (float,float) Measure(ReadOnlySpan<short> pcm){
        var (rms,slope)=Features(pcm);
        if(rms<.0022f)return (0,0);
        float open=Math.Clamp(MathF.Log10(1+107f*(rms-.0022f))/1.31f,0,1);
        return Shape(open,slope);
    }
    internal static (float rms,float slope) Features(ReadOnlySpan<short> pcm){
        double energy=0,sharp=0;float prevL=0,prevR=0;
        for(int i=0;i+1<pcm.Length;i+=2){
            float l=pcm[i]/32768f,r=pcm[i+1]/32768f;
            energy+=l*l+r*r;sharp+=(l-prevL)*(l-prevL)+(r-prevR)*(r-prevR);
            prevL=l;prevR=r;
        }
        return ((float)Math.Sqrt(energy/Math.Max(1,pcm.Length)),(float)Math.Sqrt(sharp/(energy+1e-8)));
    }
    internal static (float,float) Shape(float open,float slope){
        float form=Math.Clamp((slope-.14f)*4.8f,-.65f,.72f);
        return (open*(1-Math.Clamp(slope-.37f,0,.66f)),form);
    }
}

// Estimate the singer's recent loud level before compression. A loud chorus
// should still have visible syllable boundaries. No PCM is retained.
sealed class SingingLevel {
    float peak=.075f;
    public (float,float) Measure(ReadOnlySpan<short> pcm){
        var (rms,slope)=Signal.Features(pcm);
        peak=Math.Max(.025f,Math.Max(rms,peak*MathF.Exp(-pcm.Length/(96000f*2.3f))));
        float floor=Math.Max(.0007f,peak*.048f);
        float ratio=Math.Clamp((rms-floor)/(peak-floor),0,1);
        return Signal.Shape(MathF.Pow(ratio,.74f),slope);
    }
}
