namespace WindowSill;
static class Program{
    [STAThread]
    public static int Main(string[] args){
        try {
            if(args.Length>0&&args[0].EndsWith(".wav",StringComparison.OrdinalIgnoreCase))args[0]=Path.GetFullPath(args[0]);
            // Never search the launch directory for a DLL or helper executable.
            bool check=args.Length>0&&(args[0].EndsWith("-test")||args[0] is "render" or "bake" or "probe" or "hits" or "smoke" or "check" or "perf" or "ledger-scan");
            if(check)Directory.CreateDirectory("qa");
            else Directory.SetCurrentDirectory(AppContext.BaseDirectory);
            if(check&&!Core.UseCubism&&(args[0]=="check"||args[0]=="bake"))
                throw new InvalidOperationException("请先指定 WINDOWSILL_CORE 和 WINDOWSILL_MODELS。内置小雀可用 hits 和 probe 验证。");
            if(args.Length==1&&args[0] is "startup-on" or "startup-off" or "startup-status"){
                if(args[0]!="startup-status")LoginStartup.Set(args[0]=="startup-on");
                bool? enabled=LoginStartup.Enabled;
                Console.WriteLine(enabled switch {true=>"enabled",false=>"disabled",null=>"unavailable"});
                return enabled.HasValue?0:1;
            }
            if(args.Length==1&&args[0]=="chat-bind")return ChatBridge.Bind().GetAwaiter().GetResult();
            if(args.Length>0&&args[0]=="ledger-test")return QuotaChecks.Run();
            if(args.Length>0&&args[0]=="ledger-scan")return QuotaChecks.Scan();
            if(args.Length>0&&args[0]=="card-test")return Thought.Preview(args.Length>1&&args[1]=="live");
            if(args.Length>0&&args[0]=="hits")return TouchCheck.Verify();
            if(args.Length>0&&args[0]=="perf")return Perf.Check(args.Length>1);
            if(args.Length>1&&args[0]=="render")return RenderShow.Run(args[1]);
            if(args.Length!=0&&args[0]=="voice-test")return AudioCheck.Run(args.Length>1&&args[1]=="live");
            if(args.Length==1&&args[0]=="follow-test")return AudioCheck.FollowCheck();
            if(args.Length!=0&&args[0] is "check" or "bake"){
                Directory.CreateDirectory("qa");
                foreach(var name in args.Length>1?args.Skip(1):new[]{"ShianQ","Shian"}){using Core m=new("models",name);if(args[0]=="check")m.Audit();else m.BakeLayers();}
                return 0;
            }
            if(args.Length!=0&&args[0]=="probe")return Probe(args.Skip(1).ToArray());
            ApplicationConfiguration.Initialize();
            if(args.Length==1&&args[0]=="portrait-test")return ChatCheck.CheckPortrait();
            if(args.Length>0&&args[0]=="chat-test")return ChatCheck.Run(args);
            if(args.Length>0&&args[0]=="peek-test")return PeekCheck.Run();
            if(args.Length>0&&args[0]=="dock-test")return GptWindow.Check();
            if(args.Length>0&&args[0]=="dock-flow-test")return DockFlowCheck.Run();
            if(args.Length>0&&args[0]=="chime-test")return ChimeCheck.Run(args.Length>1&&args[1]=="live");
            if(args.Length!=0&&args[0]=="smoke"){
                using var test=new Pet(true);Application.Run(test);return 0;
            }
            return Host.Serve(args);
        }catch(Exception ex){
            try{Directory.CreateDirectory("qa");File.WriteAllText("qa/error.txt",ex.ToString());}catch{}
            Console.WriteLine(ex);return 1;
        }
    }
    static int Probe(string[] args){
        string name=args.Length>0?args[0]:"Shian";
        using Core rig=new("models",name);
        int w=(int)rig.size.X,h=(int)rig.size.Y;
        uint[] buffer=new uint[w*h]; var stats=new List<string>();
        void snap(string label, params (string,float)[] d){
            rig.Reset();foreach(var pair in d)rig.Set("Param"+pair.Item1,pair.Item2);
            rig.Update();rig.Render(buffer,w,h,1,w/2,0);Core.Save(buffer,w,h,$"qa/{name}-{label}.png");
            for(int n=0;n<rig.count;n++){
                var pt=rig.Points(n);stats.Add($"{label} {rig.ids[n]} opacity={rig.Opacity(n):0.00} x={pt[0]} y={pt[1]}");
            }
        }
        snap("rest");
        if(name!="Test"){
            snap("blink",("EyeLOpen",0),("EyeROpen",0),("Smile",1),("MouthForm",1),("MouthOpenY",.75f),("Bounce",1),("AngleZ",10));
            snap("tilt",("EyeLOpen",.53f),("EyeROpen",.53f),("Tired",1),("AngleX",23),("AngleY",-16),("AngleZ",-17),("EyeBallX",.78f),("EyeBallY",.4f),("MouthForm",-0.22f));
            snap("night",("Night",1),("AngleX",-15),("AngleY",13),("EyeBallY",.75f),("EyeBallX",-.9f),("AngleZ",16),("MouthOpenY",.36f));
        }
        if(name!="Test"){
            foreach(var mood in Enum.GetValues<Mood>()){
                Motion drive=new(817);
                int frames=mood==Mood.Done?30:mood==Mood.QQ?25:67;
                for(int n=0;n<frames;n++)drive.Step(rig,1/60f,mood,-.18f,.07f,false,false,autoBlink:false);
                int div=name=="Shian"?3:2;
                int iw=w/div,ih=h/div;uint[] pix=new uint[iw*ih];
                rig.Render(pix,iw,ih,1f/div,iw/2,0);Core.Save(pix,iw,ih,$"qa/{name}-{mood}.png");
            }
        }
        File.WriteAllLines($"qa/{name}-stats.txt",stats);
        return 0;
    }
}
