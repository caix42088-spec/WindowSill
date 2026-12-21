namespace WindowSill;
using static System.MathF;

enum Mood { Idle,Focus,Think,Done,Poke,Tired,QQ,Wink,Surprise,Shy,Cry,Sleep,Glad,Oops,Question }
sealed class Motion {
    sealed class Spring {
        public float X,V;
        public float Go(float target,float hz,float damping,float dt){
            // Stable under long frames and while the display is waking from sleep.
            float w=Tau*hz;
            int steps=Math.Max(1,(int)Ceiling(dt*135));
            dt/=steps;
            for(int i=0;i<steps;i++){
                V+=(target-X)*w*w*dt;
                V/=1+2*damping*w*dt;
                X+=V*dt;
            }
            return X;
        }
    }
    readonly Dictionary<Mood,Spring> states=Enum.GetValues<Mood>().ToDictionary(i=>i,_=>new Spring());
    readonly Spring gx=new(),gy=new(),yaw=new(),pitch=new(),roll=new(),body=new(),peek=new(),jump=new(),lip=new(),form=new(),night=new(),purse=new(),lean=new(),rise=new();
    readonly Dictionary<string,(Spring center,Spring tip,int index)> strands=new();
    readonly Random rng;
    float receiptTime=5,receiptX,receiptY;
    bool showingReceipt;
    public bool ReceiptActive=>receiptTime<(showingReceipt?.86f:.41f);
    public void NoticeReceipt(bool open,float x,float y){
        showingReceipt=open;receiptTime=0;
        receiptX=Math.Clamp(x,-.9f,.9f);receiptY=Math.Clamp(y,-.81f,.88f);
    }
    public void CancelReceipt()=>receiptTime=5;
    float time,blinkNext,blinkAt=-1,blinkLength=.18f,saccade,dx,dy,phase,since,light,follow,prevX=0,prevY=0;
    public float Now=>time;
    public float PeekAge{get;private set;}
    public float PeekDip=>PeekAge<.1f?0:Gauss(PeekAge%11.3f,4.3f,.28f)*.67f+Gauss(PeekAge%11.3f,8.5f,.77f)*.31f;
    public float Peek=>Math.Clamp(peek.X,0,1);
    public float Bounce=>jump.X;
    public float ActionTime=>since;
    public float Mouth=>lip.X;
    public float EyeDirX=>gx.X;
    public float EyeDirY=>gy.X;
    public float SmallBump {get;private set;}
    readonly Spring flinch=new(),squeeze=new();
    public const float PokeLength=1.35f;
    public float PokeAge {get;private set;}=5;
    public int PokeSide {get;private set;}=1;
    public float PreviousPokeAge {get;private set;}=5;
    public int PreviousPokeSide {get;private set;}
    public void BeginPoke(int side){
        PreviousPokeAge=PokeAge;
        PreviousPokeSide=PokeSide;
        PokeSide=side<0?-1:1;
        PokeAge=0;
    }
    public const float QuestionLength=2.6f;
    public float QuestionAge {get;private set;}
    public float Question {get;private set;}
    public float Blink {get;private set;}
    public Mood Active {get;private set;}=Mood.Idle;
    public Motion(int seed=714,bool nightOn=false){
        rng=new Random(seed);blinkNext=1.82f+rng.NextSingle()*1.7f;night.X=nightOn?1:0;form.X=.42f;
    }
    static float Smooth(float t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
    static float Pulse(float t,float peak,float dur,float length)=>Smooth((t-peak)/dur)*(1-Smooth((t-peak-dur)/length));
    static float Gauss(float x,float center,float width)=>Exp(-((x-center)*(x-center))/(width*width));
    public void Step(Core r,float dt,Mood mood,float pointerX,float pointerY,bool peeking,bool isNight,float voice=0,float vowel=0,bool autoBlink=true,bool voiceActive=false){
        dt=Math.Clamp(dt,.001f,.09f);time+=dt;
        if(mood==Mood.Poke&&Active!=mood&&PokeAge>0)BeginPoke(1);
        PokeAge=Min(5,PokeAge+dt);
        PreviousPokeAge=Min(5,PreviousPokeAge+dt);
        if(mood!=Active){Active=mood;since=0;}since+=dt;
        float t=time,u=since;
        bool q=r.Name=="ShianQ";
        foreach(var p in states){
            bool entering=p.Key==mood;
            float hz=p.Key switch {Mood.Poke or Mood.QQ or Mood.Surprise=>6.6f,Mood.Done=>5.1f,Mood.Think=>2.4f,Mood.Sleep or Mood.Tired=>1.7f,_=>3.4f};
            p.Value.Go(entering?1:0,entering?hz:2.78f,.9f,dt);
        }
        float S(Mood a)=>Math.Clamp(states[a].X,0,1);
        // Alternate three held poses, with a short lead for the eyes and a soft return.
        if(mood==Mood.Question)QuestionAge=u;
        else QuestionAge+=dt;
        float ask=Question=S(Mood.Question)*(1-Smooth((QuestionAge-2.18f)/.35f));
        float askSide=Tanh(3.4f*Sin(Tau*(QuestionAge/1.58f+.06f)));
        float work=S(Mood.Focus),think=S(Mood.Think),done=S(Mood.Done),poke=S(Mood.Poke),tired=S(Mood.Tired),qq=S(Mood.QQ);
        float wink=S(Mood.Wink),startled=S(Mood.Surprise),shy=S(Mood.Shy),cry=S(Mood.Cry),sleep=S(Mood.Sleep),happy=S(Mood.Glad),oops=S(Mood.Oops);
        // This layer never takes control of the mouth or replaces the current task.
        receiptTime=Min(5,receiptTime+dt);
        float age=receiptTime;
        float weight=(1-.78f*tired)*(1-sleep)*(1-.74f*done)*(1-.58f*poke);
        float glance=showingReceipt?Smooth(age/.098f)*(1-Smooth((age-.416f)/.353f))*weight:0;
        float nod=showingReceipt?0:Pulse(age,0,.088f,.224f)*weight;
        float impulse=(showingReceipt?1:-.53f)*Pulse(age,0,.066f,.129f)*weight;
        bool move=Abs(prevX-pointerX)+Abs(prevY-pointerY)>.032f;
        if(move)follow=1;else follow=Max(0,follow-dt*.31f);
        prevX=pointerX;prevY=pointerY;
        if(t>saccade){saccade=t+.92f+rng.NextSingle()*2.4f;dx=(rng.NextSingle()-.5f)*.112f;dy=(rng.NextSingle()-.5f)*.084f;}
        if(t>=blinkNext){
            blinkAt=t;blinkLength=.16f+rng.NextSingle()*.075f+tired*.11f;
            blinkNext=t+(rng.NextDouble()<.096?.32f+rng.NextSingle()*.08f:2.78f+rng.NextSingle()*4.37f);
        }
        float bt=(t-blinkAt)/blinkLength;
        Blink=!autoBlink||bt>1?0:bt<.36f?Smooth(bt/.36f):1-Smooth((bt-.43f)/.57f);
        // A context menu or a host restore can stall one frame. Never spend that
        // whole interval on the new pose, or reset a live dip mid-transition.
        float step=Math.Min(dt,1f/40);
        if(peeking)PeekAge+=step;
        else if(Peek<.001f)PeekAge=0;
        float f=Math.Clamp(peek.Go(peeking?1:0,peeking?1.73f:1.91f,.91f,step),0,1);
        float speed=1+.11f*Sin(.38f*t)-.32f*sleep+.12f*work-.09f*tired;
        phase+=dt*speed*1.51f;
        float breath=.51f-.43f*Cos(phase)+.061f*Sin(phase*2-.7f);
        float j=done*(Gauss(u,.36f,.18f)+.39f*Gauss(u,.77f,.15f))+qq*.5f*Gauss(u,.31f,.20f)+startled*.56f*Gauss(u,.16f,.11f);
        // The impulse can restart while the held pout and the hair springs stay continuous.
        float tap=poke*Pulse(PokeAge,0,.070f,.137f);
        float springBack=poke*Pulse(PokeAge,.11f,.13f,.29f);
        float dip=squeeze.Go(tap,10,.80f,dt);
        float recoil=flinch.Go(PokeSide*(tap-.51f*springBack),6.1f,.63f,dt);
        jump.Go(j+.60f*springBack+.19f*Max(0,impulse)*(1-f),4.1f,.52f,dt);
        SmallBump=1.76f*dip+done*Gauss(u,.11f,.087f);
        float attention=(1-.91f*think-.72f*work-.92f*done-.91f*qq-.48f*shy-.84f*tired-.5f*cry)*(q?.73f:.69f);
        float track=attention*(.78f+.22f*follow);
        float aimX=track*pointerX+dx-.6f*think+.63f*qq+.13f*work-.26f*shy-.04f*poke;
        float aimY=track*pointerY+dy+.78f*think-.49f*work-.1f*tired+.46f*qq-.51f*shy+.31f*f+.09f*f*Sin(PeekAge*2);
        aimX+=(receiptX-aimX)*glance;
        aimY+=(receiptY-aimY)*glance-.23f*nod;
        aimX+=(.64f*askSide-aimX)*ask;
        aimY+=(.42f-aimY)*ask;
        gx.Go(Math.Clamp(aimX,-.94f,.94f),7.2f,.88f,dt);
        gy.Go(Math.Clamp(aimY,-.88f,.93f),6.55f,.89f,dt);
        float x=yaw.Go(gx.X*(q?10.3f:13.3f)+1.48f*Sin(t*.85f)+1.5f*Sin(phase*.41f)-3*think+3.8f*qq-11*recoil,2.35f,.81f,dt);
        float y=pitch.Go(gy.X*6.3f+1.25f*Sin(phase-.92f)-10.3f*work+4.8f*think-9.7f*tired-14*sleep+done*6.2f+3.7f*jump.X+2*poke+2.8f*f-4f*SmallBump+glance*(7*work+4*receiptY)-6.2f*nod,2.61f,.8f,dt);
        float z=roll.Go((1-ask)*(1.65f*Sin(t*.71f)+.98f*Cos(phase*.47f)+think*16.7f-work*3.5f+done*6.7f+tired*5.9f-qq*8.6f-3*poke-21*recoil+wink*10+sleep*13+shy*7.7f-cry*4+oops*7+f*(-3.2f+2.1f*Sin(PeekAge*1.3f)-gx.X*2.3f)-4.2f*receiptX*glance)+(q?23f:17f)*askSide*ask,2.3f+1.25f*ask,.72f,dt);
        float torso=body.Go(x*.45f-z*.16f+2.2f*Sin(t*.87f-.7f),1.42f,.83f,dt);
        light=Smooth((Sin(t*2.1f+.56f)+.1f)*1.09f)*.45f+Gauss(t%8,3,.27f)*.49f;
        float smile=Math.Clamp(done*(1-Smooth((u-.96f)/.37f))+happy*.91f+wink*.70f,0,1);
        float eyelid=1+.18f*ask-.18f*work-(q?.0f:.30f)*tired-.18f*poke+.056f*think+.16f*startled+.07f*qq-.27f*oops-.12f*shy+.05f*f;
        eyelid=(eyelid+.16f*glance-.27f*nod)*(1-Math.Max(sleep,Math.Max(smile, Blink)));
        eyelid*=1-Math.Clamp(dip*1.21f,0,1);
        float restLip=q?0:S(Mood.Idle)*.138f*(.84f+.16f*Sin(phase));
        float mouthTarget=voiceActive||voice>.015f?voice:restLip+done*(.56f+.085f*Sin(u*14))+qq*.22f+think*.055f+startled*.55f+wink*.23f+cry*.18f+happy*.55f;
        float shape=voiceActive||voice>.03f?.13f+.25f*done+.51f*vowel:.49f+.51f*(done+happy+wink)+.27f*shy-.75f*work-.50f*think-1.22f*poke-.49f*(tired+startled+sleep)-1.16f*cry-.86f*oops;
        if(!voiceActive&&voice<=.015f){
            mouthTarget+=(.45f-.19f*Cos(2*Tau*QuestionAge/1.58f)-mouthTarget)*ask;
            shape*=1-ask;
            mouthTarget+=.31f*springBack;
        }
        lip.Go(mouthTarget,8.3f,.81f,dt);form.Go(shape,6.2f,.9f,dt);
        r.Reset();
        r.Set("ParamAngleX",x);r.Set("ParamAngleY",y);r.Set("ParamAngleZ",z);
        r.Set("ParamBodyAngleX",torso);r.Set("ParamBreath",breath);
        float bodyLift=rise.Go(.32f*y-2.8f*work+3.2f*MathF.Sin(phase-.65f)-4.8f*SmallBump-2.1f*tired,1.8f,.74f,dt);
        float bodyTilt=lean.Go(.24f*z+.11f*x+.8f*MathF.Sin(.61f*phase-.38f),1.42f,.83f,dt);
        r.Set("ParamBodyAngleY",bodyLift);r.Set("ParamBodyAngleZ",bodyTilt);
        r.Set("ParamMouthRound",purse.Go(voiceActive||voice>.018f?-.86f*vowel+.13f:(!voiceActive?ask:0)+.61f*startled+.39f*poke+.22f*think-.39f*done-.28f*happy,5.6f,.86f,dt));
        r.Set("ParamBounce",jump.X);
        r.Set("ParamMessage",qq*Smooth(u/.35f)*(1-Smooth((u-1.51f)/.44f)));
        r.Set("ParamWave",qq*(.73f-.16f*Cos(u*15))*Smooth(u/.19f)*(1-Smooth((u-1.28f)/.31f)));
        r.Set("ParamEyeBallX",gx.X);r.Set("ParamEyeBallY",gy.X);
        r.Set("ParamEyeLOpen",eyelid*(1-.97f*wink));r.Set("ParamEyeROpen",eyelid+.66f*wink);
        float brow=think*.35f-.28f*tired+.38f*qq-.38f*poke+.81f*startled+.12f*Sin(phase-.31f)+.15f*voice+.30f*glance;
        r.Set("ParamBrowLY",brow+ask*(.62f+.2f*askSide)+.34f*think+.17f*wink);
        r.Set("ParamBrowRY",brow+ask*(.62f-.2f*askSide)-.42f*think-.26f*wink-.17f*work);
        r.Set("ParamBrowForm",poke*.99f+work*.29f-cry*.74f-shy*.34f-.49f*oops);
        r.Set("ParamBrowAngle",.6f*think-.29f*work+.3f*happy-.46f*tired);
        r.Set("ParamSmile",smile);
        r.Set("ParamEyeBallForm",-.85f*ask+.19f*think-.26f*work-.84f*startled+.29f*f-.31f*poke);
        r.Set("ParamEyeLid",.56f*work-.3f*think+.25f*poke);
        r.Set("ParamCheek",.23f*ask+.94f*poke+.85f*shy+.41f*done+.29f*cry+.14f*f+.36f*wink);
        r.Set("ParamPuff",voiceActive?0:poke*(1-.78f*springBack));r.Set("ParamTired",tired);
        r.Set("ParamSpark",startled*.32f+qq*.71f+wink*.58f+done*.80f*Smooth((u-.77f)/.27f));
        r.Set("ParamSoft",light+.5f*jump.X);
        r.Set("ParamEyeStar",light+qq+done-tired+.66f*glance+.73f*springBack);r.Set("ParamEyeLight",.68f*gx.X+.19f*Sin(phase*.9f));
        r.Set("ParamMouthOpenY",lip.X);r.Set("ParamMouthForm",form.X);
        r.Set("ParamSweat",oops+.36f*tired);r.Set("ParamTear",cry);
        r.Set("ParamNight",night.Go(isNight?1:0,3.75f,1,dt));
        float wind=Sin(.92f*t+.34f*Cos(t*1.79f))+.43f*Sin(t*1.86f+.74f);
        float acc=(yaw.V*.0047f-roll.V*.0039f);
        foreach(var s in r.springs){
            if(!strands.TryGetValue(s.id,out var pair)){pair=(new(),new(),strands.Count);strands[s.id]=pair;}
            int i=pair.index;float side=s.side;
            (float freq,float damp,float amp,float kick)=s.kind switch{
                "tail"=>(1.25f,.65f,.19f,.6f),"tip"=>(1.56f,.54f,.23f,.66f),
                "loop"=>(2.09f,.47f,.17f,.31f),"ribbon"=>(3.03f,.49f,.17f,.61f),
                "ahoge"=>(2.46f,.42f,.29f,1.1f),"frill"=>(1.89f,.62f,.15f,.43f),
                "charm"=>(3.5f,.48f,.08f,.51f),_=>(2.24f,.61f,.17f,.42f)
            };
            freq*=1+.086f*Sin(i*4.2f)+side*.031f;
            float breeze=wind*.62f+.37f*Sin(t*(1.2f+.018f*(i%11))+.73f*side+i*.223f);
            float wobble=(side==0?1:side)*(.06f*Sin(t*1.59f+i*.4f)+jump.V*.095f+peek.V*.046f);
            float drive=amp*breeze*(1-.64f*sleep)+acc*(.74f+amp)+kick*wobble+slide(s.kind,z,torso,x,side);
            drive+=impulse*(s.kind switch{"ahoge"=>.82f,"loop"=>side*.19f,"ribbon"=>side*.29f,"charm"=>.25f,_=>0f});
            float center=pair.center.Go(Math.Clamp(drive,-1.24f,1.24f),freq*1.41f,damp+.09f,dt);
            float tip=pair.tip.Go(center+pair.center.V*.023f,freq,damp,dt);
            r.Set(s.id,tip*s.gain);
        }
        r.Update();
    }
    static float slide(string style,float z,float k,float x,float s)=>style switch{
        "ahoge"=>-.011f*z+.012f*x,"tail" or "tip"=>-.011f*k-.008f*x,
        "charm"=>-.017f*z,"loop"=>-.025f*z,"ribbon"=>-.011f*z+s*.004f*x,_=>.017f*z-.009f*x
    };
}
