namespace WindowSill;

static partial class ChatCheck {
    // Exercise the actual decoder and both rigs offline. The device test uses silent PCM.
    static int CheckSpokenReply(string path,Action<bool,string> test){
        using var icon=Seed.IconForPet();
        var stub=new Stub{Extra="\n![诗岸语音](<"+path.Replace('\\','/')+">)"};
        var options=new ChatOptions(VoiceReply:true);
        using var w=new ChatWindow(_=>{},icon,stub,options){Opacity=0,Location=new(-5000,-5000)};
        int starts=0;w.ReplyStarting=()=>starts++;
        w.Show();Until(()=>w.Connection=="ready");
        var feed=w.Controls.OfType<ChatWindow.Feed>().Single();
        w.Controls.OfType<TextBox>().Single().Text="给我回条语音吧";
        w.Controls.OfType<Button>().Single(b=>b.Text=="发送").PerformClick();
        Until(()=>!w.Waiting&&feed.Rendered==1);
        test(stub.Sent==1&&stub.Last==options.CodexText("给我回条语音吧")&&stub.Last.Contains("sv2-speech-tuning")
            &&!feed.Transcript.Contains("sv2-speech-tuning")&&!feed.Transcript.Contains("](")&&starts==0,"local voice prompt and playable answer without autoplay");
        Capture(w,"spoken");
        using var voice=Task.Run(()=>ChatMedia.Listen(path)).GetAwaiter().GetResult();
        foreach(var name in new[]{"Shian","ShianQ"}){
            using Core rig=new("models",name);Motion drive=new();
            var levels=new List<float>();
            for(int i=0;i<voice.Length*60+18;i++){
                var v=voice.At(i/60d+.018);
                drive.Step(rig,1/60f,Mood.Done,0,0,false,false,v.open,v.form,false,true);
                levels.Add(rig.Get("ParamMouthOpenY"));
            }
            test(levels.Max()>.3f&&levels[^1]<.01f&&levels.Count(f=>f>.08f)>10,
                $"{name} {voice.rate}Hz {voice.Length:F2}s peak={levels.Max():F3} active={levels.Count(f=>f>.08f)} end={levels[^1]:F3}");
        }
        string silent=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".wav");
        void Tap(){
            int p=30*feed.DeviceDpi/96|(28*feed.DeviceDpi/96<<16);
            SendMessage(feed.Handle,0x201,1,p);
            SendMessage(feed.Handle,0x202,0,p);
        }
        try{
            File.WriteAllBytes(silent,ChatRecorder.Wave(new byte[32000]));
            feed.Clear();w.Incoming("![语音](<"+silent+">)");Until(()=>feed.Rendered==1);
            Tap();Until(()=>w.ReplyPlaying);
            test(w.ReplyPose(out float op,out _)&&op==0&&starts==1,"silent passage takes precedence over SV2");
            Tap();test(!w.ReplyPlaying&&!w.ReplyPose(out _,out _),"second tap stops lip sync");
            Tap();Until(()=>w.ReplyPlaying);w.Hide();test(!w.ReplyPlaying,"hide releases output");
            w.Show();Tap();Until(()=>w.ReplyPlaying);Until(()=>!w.ReplyPlaying);
            test(!w.ReplyPose(out _,out _)&&starts==3,"replay and natural completion");
            feed.Clear();w.Outgoing("",[silent]);Until(()=>feed.Rendered==1);
            // Own bubble is aligned to the right.
            int xy=feed.Width/2|(28*feed.DeviceDpi/96<<16);
            SendMessage(feed.Handle,0x201,1,xy);SendMessage(feed.Handle,0x202,0,xy);
            Until(()=>w.Controls.OfType<Label>().Any(l=>l.Text.StartsWith("播放中")));
            test(!w.ReplyPose(out _,out _)&&starts==3,"own audio at same path does not animate");
            w.Hide();
        }finally{File.Delete(silent);}
        return 0;
    }
}
