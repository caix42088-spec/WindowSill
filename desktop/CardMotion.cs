namespace WindowSill;

// Time-based, reversible transition. A half-closed card reopens at its current size.
readonly record struct CardPose(float Amount,float Shine){
    public bool Visible=>Amount>0;
    public bool Settled=>Amount==1&&Shine==1;
    public byte Alpha=>(byte)Math.Clamp((int)MathF.Round(255*Amount*1.25f),0,255);
    public float Zoom=>1-.26f*(1-Amount);
    public PointF Anchor(bool flip,float scale,Page page)=>new((flip?63:273)*scale,(Thought.DesignHeight(page)-14)*scale);
    public static CardPose Full=>new(1,1);
}
sealed class CardMotion {
    double started=-1;
    float from;
    bool animate,notify;
    public bool Wanted {get;private set;}
    public bool Pending=>notify;
    public void Reset(){Wanted=notify=animate=false;started=-1;from=0;}
    public void Set(bool open,double now,bool motion,bool announce=true){
        if(open==Wanted)return;
        float current=At(now).Amount;
        notify=announce&&(open||current>.24f);
        from=current;started=now;Wanted=open;animate=motion;
    }
    public void Finish(){animate=false;}
    public bool TakeNotice(){bool play=notify;notify=false;return play;}
    public CardPose At(double now){
        if(!animate)return Wanted?CardPose.Full:default;
        float age=(float)Math.Max(0,now-started);
        if(!Wanted){
            float t=Math.Clamp(age/.143f,0,1);
            return t>=1?default:new(from*(1-t*t*(3-2*t)),1);
        }
        if(age>=.56f)return CardPose.Full;
        float t1=Math.Clamp(age/.31f,0,1);
        float amount=1-(1-from)*MathF.Pow(1-t1,3)*(1-2.18f*t1);
        return new(amount,Math.Clamp((age-.075f)/.485f,0,1));
    }
}
