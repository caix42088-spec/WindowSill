using Sv2AudioCapture;
using System.Text.Json;
using System.Diagnostics;
namespace WindowSill;
static class AudioCheck{
    public static int FollowCheck(){
        string path=Path.GetTempFileName();
        try{
            var score=new ScoreReader(path);
            File.WriteAllText(path,"S1 1 1 940 -640 1 1\n");
            if(!score.Read(1000,out var value)||value.Open!=.94f||value.Form!=-.64f||!value.Mapped)return 1;
            if(score.Read(1250,out _))return 2;
            if(ScoreLip.Decode("S1 2 1 1001 0 2 1",out _)||ScoreLip.Decode("S1 2 1",out _))return 3;
            File.WriteAllText(path,"S1 2 0 0 0 0 0\n");
            File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddMilliseconds(-50));
            if(!score.Read(1300,out value)||value.State!=0||value.Open!=0||score.Read(1800,out _))return 4;
            var level=new SingingLevel();
            short[] buf=new short[960];
            float At(double gain){
                for(int k=0;k<480;k++){
                    buf[2*k]=(short)(Math.Sin(k*Math.PI/48)*32767*gain);
                    buf[2*k+1]=(short)-buf[2*k];
                }
                return level.Measure(buf).Item1;
            }
            float loud=At(.64),soft=At(.21),gap=At(0);
            if(loud<.9f||soft<.15f||soft>.62f||gap!=0)return 5;
            foreach(var name in new[]{"Shian","ShianQ"}){
                using Core rig=new("models",name);
                Motion drive=new();
                float Hold(float target){
                    for(int i=0;i<12;i++)drive.Step(rig,1/60f,Mood.Focus,0,0,false,false,target,.2f,false,true);
                    return rig.Get("ParamMouthOpenY");
                }
                if(Hold(loud)<.85f||Hold(soft)>.65f||Hold(0)>.015f)return 6;
            }
            Console.WriteLine(JsonSerializer.Serialize(new{loud,soft,gap,staleRejected=true,models=2}));
            return 0;
        }finally{File.Delete(path);}
    }
    public static int Run(bool live){
        using VoiceFile voice=VoiceFile.Demo();
        using Core rig=new("models","ShianQ");Motion d=new();
        var trace=new List<float[]>();
        for(int k=0;k<Math.Ceiling(voice.Length*60)+25;k++){
            var v=voice.At(k/60d+.018);
            d.Step(rig,1f/60,Mood.Idle,0,0,false,false,v.open,v.form,false,true);
            trace.Add([(float)(k/60d),v.open,v.form,rig.Get("ParamMouthOpenY"),rig.Get("ParamMouthForm")]);
        }
        var report=new{voice.rate,voice.Length,frames=trace.Count,peak=trace.Max(t=>t[3]),speaking=trace.Count(t=>t[3]>.1),quiet=trace.Count(t=>t[3]<.01),last=trace.Last()[3]};
        File.WriteAllText("qa/audio.json",JsonSerializer.Serialize(new{report,trace}));
        Console.WriteLine(JsonSerializer.Serialize(report));
        if(report.peak<.3f||report.last>.01f||report.quiet<2)return 1;
        if(!live)return 0;
        var source=Process.GetProcessesByName("synthv-studio").FirstOrDefault();
        int packets=0,active=0;float peak=0; string message="";
        using var ready=new ManualResetEventSlim();
        using var stop=new CancellationTokenSource();
        var capture=Task.Run(()=>{
            try{Wasapi.Follow(Environment.ProcessId,(v,f)=>{peak=Math.Max(v,peak);++packets;if(v>.01)active++;},()=>!stop.IsCancellationRequested,ready.Set);}
            catch(Exception e){message=e.GetType().Name+" "+e.Message;ready.Set();}
        });
        if(!ready.Wait(10000)){stop.Cancel();Console.WriteLine("WASAPI timed out.");return 2;}
        if(capture.IsCompleted&&message!=""){Console.WriteLine(message);return 2;}
        for(int i=0;i<voice.pcm.Length;i++)voice.pcm[i]=(short)Math.Round(voice.pcm[i]*.044f);
        voice.Play();var sw=Stopwatch.StartNew();
        double last=0;int samples=0;bool monotone=true;
        while(voice.Playing&&sw.Elapsed.TotalSeconds<voice.Length+2.5){
            double t=voice.Position;
            if(t+.002<last)monotone=false;
            if(t>last)samples++;
            last=t;Thread.Sleep(11);
        }
        Thread.Sleep(120);stop.Cancel();capture.Wait(2500);
        var res=new{processLoopback=true,peak,active,packets,message,last,samples,monotone,elapsed=sw.Elapsed.TotalSeconds,sv2Running=source!=null};
        Console.WriteLine(JsonSerializer.Serialize(res));
        File.WriteAllText("qa/audio-live.json",JsonSerializer.Serialize(res));source?.Dispose();
        return active>3&&samples>10&&monotone&&last>voice.Length-.34?0:3;
    }
}
