using System.Text.Json;
using System.Diagnostics;
namespace WindowSill;
using static System.MathF;
static class RenderShow {
    public static int Run(string mode){
        Directory.CreateDirectory("qa");
        if(mode=="chime")return ChimePreview.Render();
        if(mode=="card"){
            return Thought.Preview(false);
        }
        if(mode=="clips"){ExportClips();return 0;}
        using Core q=new("models","ShianQ",1);using Core bust=new("models","Shian",2);
        var dq=new Motion(616);var db=new Motion(829);
        var sq=new Stage();var sb=new Stage();
        int fps=30;
        var elapsed=Stopwatch.StartNew();
        if(mode=="speech"){
            using VoiceFile voice=VoiceFile.Demo();
            Directory.CreateDirectory("qa/speech");
            for(int frame=0;frame<(int)Ceiling((float)voice.Length*fps);frame++){
                for(int i=0;i<2;i++){
                    var t=(frame+i*.5f)/fps;
                    var (op,form)=voice.At(t+.015);
                    db.Step(bust,1f/60,Mood.Idle,.22f*Sin(t*2f),-.07f*Cos(t),false,false,op,form,voiceActive:true);
                }
                sb.Paint(bust,db,538,494,1,true);
                Core.Save(sb.pixels,sb.W,sb.H,$"qa/speech/{frame:D4}.png");
            }
            Console.WriteLine("speech frames in "+elapsed.Elapsed);return 0;
        }
        if(mode=="poke"){
            Directory.CreateDirectory("qa/poke");
            try{
                foreach(var (rig,drive,stage,w,h) in new[]{(q,dq,sq,345,300),(bust,db,sb,436,400)}){
                    stage.SetHardware(true);
                    for(int frame=-24;frame<88;frame++){
                        if(frame==9||frame==39)drive.BeginPoke(frame==9?-1:1);
                        for(int i=0;i<2;i++)drive.Step(rig,1f/60,frame is >=9 and <79?Mood.Poke:Mood.Idle,0,0,false,false,autoBlink:false);
                        if(frame<0)continue;
                        stage.Paint(rig,drive,w,h);
                        Core.Save(stage.pixels,w,h,$"qa/poke/{rig.Name}-{frame:D3}.png");
                    }
                    Console.WriteLine($"{rig.Name}: {stage.Backend}");
                }
                File.WriteAllBytes("qa/poke/pop.pcm",System.Runtime.InteropServices.MemoryMarshal.AsBytes(Chime.PokeSamples(55).AsSpan()).ToArray());
            }finally{sq.Dispose();sb.Dispose();}
            return 0;
        }
        if(mode=="question"){
            Directory.CreateDirectory("qa/question");
            sq.SetHardware(true);sb.SetHardware(true);
            try{
                foreach(var (rig,drive,stage,w,h) in new[]{(q,dq,sq,345,300),(bust,db,sb,436,400)}){
                    float left=0,right=0;int swings=0;
                    for(int frame=-20;frame<64;frame++){
                        for(int i=0;i<3;i++)drive.Step(rig,1f/60,frame>=0&&frame<52?Mood.Question:Mood.Idle,0,0,false,false);
                        if(frame<0)continue;
                        float tilt=rig.Get("ParamAngleZ");
                        if(tilt>10&&swings%2==0||tilt< -10&&swings%2==1)swings++;
                        left=Math.Min(left,tilt);right=Math.Max(right,tilt);
                        stage.Paint(rig,drive,w,h);
                        Core.Save(stage.pixels,w,h,$"qa/question/{rig.Name}-{frame:D3}.png");
                    }
                    Console.WriteLine($"{rig.Name}: {left:F2} to {right:F2} deg, {swings} poses, {stage.Backend}");
                    if(swings!=3||drive.Question>.01f)throw new InvalidDataException("Question motion");
                }
            }finally{sq.Dispose();sb.Dispose();}
            return 0;
        }
        var meta=new List<object>();
        bool sneak=mode=="sneak";
        var folder="qa/"+(sneak?"sneak":"sequence");
        Directory.CreateDirectory(folder);
        int count=sneak?186:510;
        for(int frame=-41;frame<count;frame++){
            float clock=frame/(float)fps;Mood m=Mood.Idle; bool peek=false,night=false;float gx=0,gy=0;
            for(int i=0;i<2;i++){
                float t=(frame+i*.5f)/fps;
                m=t switch {<1.85f=>Mood.Idle,<3.66f=>Mood.Think,<5.13f=>Mood.Focus,<6.82f=>Mood.Done,<8.44f=>Mood.Poke,<10.38f=>Mood.QQ,<11.94f=>Mood.Tired,<12.89f=>Mood.Shy,_=>Mood.Idle};
                night=t>=11.94f&&t<15.67f;
                peek=t>=13.28f&&t<15.68f;
                gx=Sin(2*PI*t/3.4f)*.75f-.12f;gy=Cos(t*2*PI/4.25f)*.61f;
                if(sneak){m=Mood.Idle;night=false;peek=t>.46f&&t<5.42f;gx=Sin(t*2.45f)*.79f;gy=.27f+Sin(t*.7f)*.48f;}
                dq.Step(q,1f/60,m,gx,gy,peek,night);
                if(!sneak)db.Step(bust,1f/60,m,gx+.06f,gy+.08f,peek,night);
            }
            if(frame<0)continue;
            sq.Paint(q,dq,sneak?440:414,sneak?382:360,1,true);
            Core.Save(sq.pixels,sq.W,sq.H,$"{folder}/q{frame:D4}.png");
            if(!sneak){
                sb.Paint(bust,db,680,624,1,true);Core.Save(sb.pixels,sb.W,sb.H,$"{folder}/b{frame:D4}.png");
            }
            meta.Add(new{frame,clock,mood=m.ToString(),night,peek,blend=q.Get("ParamNight"),scrunch=dq.Blink,edge=dq.Peek,x=dq.EyeDirX,y=dq.EyeDirY,
              qEye=new float[]{sq.center.X,sq.center.Y},bEye=new float[]{sb.center.X,sb.center.Y}});
        }
        File.WriteAllText(folder+"/meta.json",JsonSerializer.Serialize(meta));Console.WriteLine($"{mode} {count} frames · {elapsed.Elapsed}");return 0;
    }
    static void ExportClips(){
        int fps=30;
        foreach(string name in new[]{"ShianQ","Shian"}){
            using Core rig=new("models",name,2);
            var omit=rig.springs.Select(v=>v.id).ToHashSet();
            var ids=rig.parameters.Keys.Where(id=>!omit.Contains(id)).ToArray();
            var all=new Dictionary<string,object>();
            foreach(var action in Enum.GetNames<Mood>().Concat(new[]{"Peek","Pajama"})){
                var mood=Enum.TryParse<Mood>(action,out var m)?m:Mood.Idle;
                int length=action switch{"Idle"=>246,"Sleep"=>200,"Peek"=>166,"Think"=>123,"Pajama"=>118,"Done"=>65,"QQ"=>69,"Focus"=>155,"Wink"=>45,"Poke"=>68,"Tired"=>140,_=>92};
                var drive=new Motion(73);
                var list=new List<float[]>();
                for(int frame=-32;frame<=length;frame++){
                    float s=frame/(float)fps;
                    bool settle=frame>length-14;
                    bool eventOn=frame>=1&&!settle;
                    for(int j=0;j<2;j++){
                        drive.Step(rig,1f/60,eventOn?mood:Mood.Idle,.6f*Sin(2*PI*frame/length),.34f*Sin(4*PI*frame/length),action=="Peek"&&eventOn,action=="Pajama"&&eventOn,autoBlink:action is "Idle" or "Think" or "Focus" or "Peek");
                    }
                    if(frame>=0){
                        var data=ids.Select(id=>rig.Get(id)).ToArray();
                        if(action=="Peek")data[Array.IndexOf(ids,"ParamPeek")]=Math.Clamp(drive.Peek,0,1);
                        list.Add(data);
                    }
                }
                all[action]=new{fps,length,ids,list};
            }
            File.WriteAllText($"qa/{name}-clips.json",JsonSerializer.Serialize(all));
        }
    }
}
