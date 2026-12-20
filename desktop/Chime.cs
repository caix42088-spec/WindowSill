using static System.Math;
namespace WindowSill;

// A pair of short, damped mallet notes. Mix gain is applied to our samples only.
// Each cue has a separate output handle, never the WAV / lip-sync channel.
sealed class Chime : IDisposable {
    public const int Rate=48000;
    readonly CancellationTokenSource shutdown=new();
    int played,active;
    public int Played=>Volatile.Read(ref played);
    public int Active=>Volatile.Read(ref active);
    public volatile string Error="";
    long last=-1000;
    static readonly Lazy<short[]> Up=new(()=>Build(true));
    static readonly Lazy<short[]> Down=new(()=>Build(false));

    static short[] Build(bool open){
        int frames=(int)(Rate*(open?.385:.267));
        var mix=new double[frames*2];
        void Strike(double onset,double pitch,double gain,double decay,double pan){
            int start=(int)(onset*Rate);
            for(int i=start;i<frames;i++){
                double t=(i-start)/(double)Rate;
                double attack=1-Exp(-t/.0029);
                double a=Tau*pitch*(t+.00039*(1-Exp(-t/.012)));
                double tone=Sin(a)+.22*Exp(-t/.042)*Sin(2.006*a+.2)
                    +.098*Exp(-t/.024)*Sin(3.013*a+.42)+.065*Exp(-t/.012)*Sin(4.12*a)
                    +.17*Exp(-t/.039)*Sin(.5*a);
                double note=gain*attack*attack*Exp(-t/decay)*tone;
                // Subtle, short cross reflections keep the click centered on headphones.
                mix[i*2]+=note*(1-pan);mix[i*2+1]+=note*(1+pan);
                if(i+807<frames)mix[(i+807)*2]+=.076*note;
                if(i+997<frames)mix[(i+997)*2+1]+=.079*note;
            }
        }
        if(open){
            Strike(0,587.3295,.87,.052,-.051);
            Strike(.084,880,.81,.071,.046);
        }else{
            Strike(0,739.9888,.65,.042,.04);
            Strike(.056,493.8833,.79,.048,-.042);
        }
        var pcm=new short[mix.Length];
        double scale=(open?.245:.194)*32767/mix.Max(x=>Abs(x));
        for(int i=0;i<frames;i++){
            double fade=.5-.5*Cos(PI*Min(1,(frames-1-i)/(.037*Rate)));
            for(int channel=0;channel<2;channel++)pcm[i*2+channel]=(short)Round(mix[i*2+channel]*scale*fade);
        }
        return pcm;
    }
    public static short[] Samples(bool open,int percent){
        var master=(open?Up:Down).Value;
        double level=Clamp(percent,0,100)*.01;
        var pcm=new short[master.Length];
        for(int i=0;i<pcm.Length;i++)pcm[i]=(short)Round(master[i]*level);
        return pcm;
    }
    public void Play(bool open,int percent){
        long now=Environment.TickCount64;
        if(percent<=0||shutdown.IsCancellationRequested||now-last<95||Active>=2)return;
        last=now;
        var token=shutdown.Token;
        Interlocked.Increment(ref active);
        _=Task.Run(async ()=>{
            try{
                using var output=new VoiceFile(Samples(open,percent),Rate);
                if(token.IsCancellationRequested)return;
                output.Play();Error="";Interlocked.Increment(ref played);
                long until=Environment.TickCount64+1000;
                while(output.Playing&&Environment.TickCount64<until)await Task.Delay(16,token);
            }catch(OperationCanceledException){}catch(Exception e){Error=e.Message;}
            finally{Interlocked.Decrement(ref active);}
        });
    }
    public void Dispose(){shutdown.Cancel();shutdown.Dispose();}
}
