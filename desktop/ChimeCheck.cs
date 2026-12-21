using System.Diagnostics;
using System.Text.Json;
using Sv2AudioCapture;
namespace WindowSill;

static class ChimeCheck {
    static void Verify(bool ok,string name){if(!ok)throw new InvalidDataException(name);}
    static object CheckSamples(bool? open){
        short[] Sample(int level)=>open is bool up?Chime.Samples(up,level):Chime.PokeSamples(level);
        var samples=Sample(55);
        var full=Sample(100);
        int peak=samples.Max(v=>Math.Abs(v));
        double rms=Math.Sqrt(samples.Average(v=>v*(double)v));
        Verify(samples[0]==0&&samples[1]==0&&samples[^1]==0&&samples[^2]==0,"endpoint clicks");
        Verify(peak>2200&&peak<4900&&rms>300,"default level");
        Verify(full.Max(x=>Math.Abs(x))<8400&&Sample(0).All(x=>x==0),"volume range");
        return new{open,ms=samples.Length*500/Chime.Rate,peakDb=Math.Round(20*Math.Log10(peak/32768d),2),rmsDb=Math.Round(20*Math.Log10(rms/32768),2)};
    }
    static object CheckRig(string name){
        using Core model=new("models",name,name=="Shian"?2:1);
        var hair=model.springs.First(s=>s.kind=="ahoge").id;
        var plain=new Motion(31);var fx=new Motion(31);
        float lift=0,turn=0,bounce=0,lipDiff=0,delta=0;
        for(int i=-30;i<=130;i++){
            if(i==0)fx.NoticeReceipt(true,-.73f,.86f);
            if(i==63)fx.NoticeReceipt(false,0,0);
            void Step(Motion drive)=>drive.Step(model,1/60f,Mood.Focus,.41f,-.35f,false,false,.23f+.21f*MathF.Sin(i*.47f),-.12f,false,true);
            Step(plain);
            float hair0=model.Get(hair),lip=model.Get("ParamMouthOpenY"),shape=model.Get("ParamMouthForm");
            Step(fx);
            lift=Math.Max(lift,fx.EyeDirY-plain.EyeDirY);
            turn=Math.Max(turn,plain.EyeDirX-fx.EyeDirX);
            bounce=Math.Max(bounce,Math.Abs(model.Get(hair)-hair0));
            lipDiff=Math.Max(lipDiff,Math.Max(Math.Abs(model.Get("ParamMouthOpenY")-lip),Math.Abs(model.Get("ParamMouthForm")-shape)));
            delta=Math.Abs(fx.EyeDirY-plain.EyeDirY);
        }
        Verify(lift>1&&turn>.57f&&bounce>.11f&&delta<.0001f&&lipDiff<.0001f&&!fx.ReceiptActive,name+" rig check: "+new{lift,turn,bounce,delta,lipDiff});
        return new{name,lift,turn,bounce,lipDiff,delta};
    }
    static object CheckPoke(string name){
        using Core model=new("models",name,name=="Shian"?2:1);
        float maxLipDiff=0;
        int trials=0;
        foreach(int fps in new[]{15,30,60,144}){
            var drive=new Motion(31);
            var plain=new Motion(31);
            float first=0,second=0,rebound=0;
            int closed=0;
            int next=fps/2;
            for(int i=-fps;i<fps*3;i++){
                if(i==0||i==next)drive.BeginPoke(i==0?-1:1);
                bool active=i>=0&&i<next+Motion.PokeLength*fps;
                void Step(Motion d,Mood m)=>d.Step(model,1f/fps,m,0,0,false,false,.32f,.44f,false,true);
                Step(plain,Mood.Idle);
                float lip=model.Get("ParamMouthOpenY"),round=model.Get("ParamMouthRound"),form=model.Get("ParamMouthForm");
                Step(drive,active?Mood.Poke:Mood.Idle);
                maxLipDiff=Math.Max(maxLipDiff,Math.Max(Math.Abs(model.Get("ParamMouthOpenY")-lip),
                    Math.Max(Math.Abs(model.Get("ParamMouthRound")-round),Math.Abs(model.Get("ParamMouthForm")-form))));
                if(!active)continue;
                float angle=model.Get("ParamAngleZ");
                if(i<next)first=Math.Max(first,angle);
                else if(i<next+fps*.28f)second=Math.Min(second,angle);
                if(model.Get("ParamEyeLOpen")<.3f)closed|=i<next?1:2;
                rebound=Math.Max(rebound,drive.Bounce);
            }
            Verify(first>4&&second< -4&&closed==3&&rebound>.25f&&drive.PokeAge>1&&drive.SmallBump<.001f&&maxLipDiff<.0001f,
                name+" poke "+new{fps,first,second,closed,rebound,maxLipDiff});
            trials++;
        }
        return new{name,trials,maxLipDiff};
    }
    static int CheckPose(){
        int checks=0;
        foreach(var frameRate in new[]{15,24,30,60,90,144}){
            var a=new CardMotion();a.Set(true,0,true);
            Verify(a.TakeNotice()&&!a.TakeNotice(),"duplicated cue");
            for(int i=0;i<=frameRate;i++){
                var pose=a.At(i/(double)frameRate);
                Verify(pose.Amount is >=0 and <=1.04f&&pose.Zoom is >.7f and <1.02f,"unbounded motion");checks++;
            }
            Verify(a.At(1).Settled,"duration");
            a.Set(false,1,true);
            var v=a.At(1.069);
            a.Set(true,1.069,true);
            Verify(Math.Abs(v.Amount-a.At(1.069).Amount)<.0001f,"abrupt reversal");
            a.Set(false,1.16,true);Verify(!a.At(1.31).Visible,"linger");
            a.Set(true,2,false);Verify(a.At(2).Settled,"no-motion mode");
            a.Set(false,2.1,false);Verify(!a.At(2.1).Visible,"no-motion close");
        }
        return checks;
    }
    static void Live(){
        using Chime effect=new();
        using var ready=new ManualResetEventSlim();
        using var stop=new CancellationTokenSource();
        int hits=0;float peak=0;string error="";
        var capture=Task.Run(()=>{
            try{
                Wasapi.Follow(Environment.ProcessId,(x,_)=>{if(x>.01f)Interlocked.Increment(ref hits);peak=Math.Max(peak,x);},()=>!stop.IsCancellationRequested,ready.Set);
            }catch(Exception e){error=e.Message;ready.Set();}
        });
        try{
            Verify(ready.Wait(9000)&&error=="","process audio check "+error);
            effect.Play(true,0);effect.PlayPoke(0);Thread.Sleep(70);Verify(effect.Played==0&&hits==0,"mute");
            effect.Play(true,22);effect.Play(true,22);
            Thread.Sleep(580);int up=hits;
            effect.Play(false,22);Thread.Sleep(520);int down=hits-up;
            Verify(up>=3&&down>=3&&effect.Played==2&&effect.Active==0,"process loopback "+new{up,down,effect.Error,effect.Played});
            effect.PlayPoke(25);effect.PlayPoke(25);
            Thread.Sleep(450);int pop=hits-up-down;
            Verify(pop>=2&&effect.Played==3&&effect.Active==0,"poke loopback "+new{pop,effect.Error,effect.Played});
            // Play a quiet excerpt through the same output class used by the lip-sync player.
            using var speech=VoiceFile.Demo();
            for(int i=0;i<speech.pcm.Length;i++)speech.pcm[i]=(short)(speech.pcm[i]*.02f);
            speech.Play();Thread.Sleep(180);var before=speech.Position;effect.Play(true,16);effect.PlayPoke(16);
            Thread.Sleep(492);
            var after=speech.Position;
            Verify(speech.Playing&&after>before+.25&&effect.Played==5&&effect.Error=="","concurrent voice");
            var s=JsonSerializer.Serialize(new{isolatedProcess=true,up,down,pop,peak,voiceAdvanced=after-before,muted=true,debounce=true,played=effect.Played});
            Console.WriteLine(s);File.WriteAllText("qa/chime-live.json",s);
        }finally{stop.Cancel();capture.Wait(1500);}
    }
    public static int Run(bool live){
        Directory.CreateDirectory("qa");
        var result=new{sounds=new[]{CheckSamples(true),CheckSamples(false),CheckSamples(null)},poke=new[]{CheckPoke("ShianQ"),CheckPoke("Shian")},frames=CheckPose(),rigs=new[]{CheckRig("ShianQ"),CheckRig("Shian")}};
        string data=JsonSerializer.Serialize(result);
        File.WriteAllText("qa/chime-check.json",data);
        Console.WriteLine(data);
        if(live)Live();
        return 0;
    }
}
