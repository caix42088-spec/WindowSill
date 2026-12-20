using System.Runtime.InteropServices;
namespace WindowSill;
static partial class ChatCheck {
    sealed class SilentPlayer:IAudition {
        public bool Playing{get;private set;}
        public double Position=>1.6;
        public void Play()=>Playing=true;
        public void Dispose()=>Playing=false;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern nint SendMessage(nint window,int message,nint wParam,nint lParam);
    // Explicit opt-in, using synthetic PCM. No microphone or network traffic.
    static int CheckPreviewOutput(string? deviceId){
        if(deviceId!=null)KeyMap.Current.OutputId=deviceId;
        using var icon=Seed.IconForPet();
        foreach(var d in ChatOutput.Devices())Console.WriteLine($"{d.Index} {d.Name} {d.Id}");
        Console.WriteLine("Default: "+ChatOutput.Find(""));
        var mic=new Mic{Data=new byte[64000]};
        var samples=MemoryMarshal.Cast<byte,short>(mic.Data);
        for(int i=0;i<samples.Length;i++)
            samples[i]=(short)(112*Math.Sin(i*.17)*Math.Min(1,Math.Min(i,samples.Length-i)/1700d));
        var api=new Stub();
        using var window=new ChatWindow(_=>{},icon,api){Opacity=0,Location=new(-5000,-5000),RecorderFactory=()=>mic};
        window.Show();Until(()=>window.Connection=="ready");
        window.Controls.OfType<Button>().Single(b=>b.AccessibleName=="录制语音").PerformClick();
        var btn=window.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Button>()).Single(b=>b.AccessibleName=="试听语音");
        btn.PerformClick();
        if(btn.Text!="■ 停止"){
            var busy=window.Controls.OfType<Label>().Any(l=>l.Text.Contains("被独占")&&l.Cursor==Cursors.Hand);
            if(!busy||api.Sent!=0||!window.HasDraft)throw new IOException("preview did not start");
            Capture(window,"output-busy");
            Console.WriteLine("Exclusive output correctly reported, draft retained, no delivery.");
            return 4;
        }
        var label=window.Controls.OfType<Label>().First(l=>l.Text.StartsWith("播放中")).Text;
        Console.WriteLine(label);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        Until(()=>timer.ElapsedMilliseconds>=400);
        Capture(window,"output-check");
        Until(()=>btn.Text=="▶ 试听");
        return timer.ElapsedMilliseconds>=1750&&api.Sent==0&&window.HasDraft?0:1;
    }
    static void CheckVoiceCards(Icon icon,string dir,Action<bool,string> test){
        var keys=new KeyMap{Review=true,OutputId="endpoint2"};keys.Bindings[0]=Keys.Control|Keys.Enter;
        string path=Path.Combine(dir,"keymap-test.json");
        keys.Save(path);
        var saved=KeyMap.Load(path);File.Delete(path);
        test(saved.Review&&saved.Bindings[0]==(Keys.Control|Keys.Enter)&&saved.Valid(),"keymap round trip");
        var endpoints=new List<ChatOutput>{new(2,"endpoint1","Speaker"),new(0,"endpoint2","Headset")};
        test(saved.OutputId=="endpoint2"&&ChatOutput.Find(saved.OutputId,endpoints)?.Index==0,"resolve saved endpoint after device reorder");
        test(ChatOutput.Find("missing",endpoints)==null,"disconnected device cannot route to unrelated endpoint");
        saved.Click[0]=saved.Click[1];test(!saved.Valid(),"reject duplicate clicks");
        saved=new KeyMap();saved.Bindings[2]=saved.Bindings[3];
        test(!saved.Valid()&&!KeyMap.Allowed(Keys.H)&&!KeyMap.Allowed(Keys.Control|Keys.V),"reject shortcut conflicts and typing");
        KeyMap.Edit(null,dlg=>{
            Capture(dlg,"keys");
            var field=dlg.Controls.OfType<KeyMap.ShortcutBox>().First();
            var key=Message.Create(field.Handle,0x100,(nint)Keys.F6,0);
            test(field.PreProcessMessage(ref key)&&field.Text=="F6","key capture in settings");
            key=Message.Create(field.Handle,0x100,(nint)Keys.Enter,0);
            test(field.PreProcessMessage(ref key)&&field.Text=="Enter","capture Enter without dismissing dialog");
        });
        var player=new SilentPlayer();
        var recorder=new Mic{Data=new byte[32000*4]};
        var samples=MemoryMarshal.Cast<byte,short>(recorder.Data);
        for(int i=0;i<samples.Length;i++)samples[i]=(short)(Math.Sin(i*.12)*Math.Pow(.5+.5*Math.Cos(i*.00093),3)*(16500+11000*Math.Sin(i*.0004)));
        var api=new Stub();
        using var window=new ChatWindow(_=>{},icon,api){Opacity=0,Location=new(-5000,-5000),VoiceFolder=dir,
            RecorderFactory=()=>recorder,PlayerFactory=wave=>player};
        window.Show();Until(()=>window.Connection=="ready");
        var entry=window.Controls.OfType<TextBox>().Single();
        var feed=window.Controls.OfType<ChatWindow.Feed>().Single();
        var buttons=window.Controls.OfType<Button>();
        var strip=window.Controls.OfType<Panel>().Single(p=>p.Controls.OfType<Button>().Any(b=>b.Text=="重录"));
        Button Btn(string label)=>strip.Controls.OfType<Button>().Single(b=>b.Text==label);
        void Click(string name)=>buttons.Single(b=>b.AccessibleName==name).PerformClick();
        var map=KeyMap.Current.Bindings;
        Keys prev=map[2];
        try{
            map[2]=Keys.F9;
            SendMessage(entry.Handle,0x10D,0,0);
            test(!window.ChatKey(Keys.F9)&&!window.Waiting,"IME composition bypasses remapped commands");
            SendMessage(entry.Handle,0x10E,0,0);
            var down=Message.Create(entry.Handle,0x100,(nint)Keys.F9,0);
            test(entry.PreProcessMessage(ref down)&&window.Waiting,"remapped shortcut starts recording");
            test(window.ChatKey(Keys.F9,true)&&window.Waiting,"holding the key does not end recording");
            window.ChatKey(map[5]);
        }finally{map[2]=prev;}
        entry.Text="预览一下这条语音";Click("录制语音");window.VoiceTick();
        test(window.bars.Max()>.6&&window.bars.Min()<.1,"live waveform follows PCM");
        Capture(window,"record");
        Btn("▶ 试听").PerformClick();window.VoiceTick();
        test(player.Playing&&window.HasDraft&&!window.Waiting&&api.Sent==0&&!window.ReplyPlaying,"preview starts without posting or lip sync");
        Capture(window,"audition");
        Btn("重录").PerformClick();
        test(!player.Playing&&window.Waiting,"rerecord stops playback");
        buttons.Single(b=>b.Text=="取消").PerformClick();
        test(strip.Visible&&api.Sent==0&&entry.Text=="预览一下这条语音","cancel rerecord retains first take and text");
        Btn("×").PerformClick();test(!strip.Visible&&api.Sent==0&&entry.TextLength>0,"drop voice only");
        entry.Clear();
        var defaultMap=KeyMap.Current;
        bool review=defaultMap.Review;
        try{
            defaultMap.Review=true;
            window.ChatKey(defaultMap.Bindings[2]);buttons.Single(b=>b.Text=="完成").PerformClick();
            test(api.Sent==0&&window.HasDraft&&!window.Waiting,"review setting gates direct send");
            window.Hide();window.Show();test(strip.Visible&&window.HasDraft,"unsent take survives hide");
            api.Offline=true;buttons.Single(b=>b.Text=="发送").PerformClick();
            Until(()=>window.Connection=="offline"&&!window.Waiting);
            test(strip.Visible&&window.HasDraft&&api.Sent==0,"keep voice on failed send");
            api.Offline=false;buttons.Single(b=>b.Text=="发送").PerformClick();Until(()=>!window.Waiting);
            test(api.Sent==1&&!window.HasDraft,"explicit send posts once");
        }finally{defaultMap.Review=review;}
        Until(()=>feed.Rendered>0);
        Capture(window,"voice-sent");
        string own=Directory.GetFiles(dir,"*.wav").Single(f=>new FileInfo(f).Length>100000);
        using(var silence=ChatMedia.Player(ChatRecorder.Wave(new byte[16000]))){
            silence.Play();Until(()=>!silence.Playing);test(silence.Length==.5,"native player finishes silent PCM");
        }
        string image=Path.GetFullPath("qa/chat-empty.png"),video=Path.GetFullPath("qa/chat-preview.png");
        // Two different local images keep this smoke test independent of FFmpeg.
        string md="![图片](</"+image.Replace('\\','/')+">)\n[听听](<"+own+">)\n![另图]("+video+")";
        var seen=new List<string>();ChatFiles.FormatReply(md,seen.Add);
        test(seen.SequenceEqual([image,own,video]),"mixed Markdown references");
        seen.Clear();
        string combined="图片 `"+image+"` 和 ![试听](sandbox:/"+own.Replace('\\','/')+")\n"+video+"\n```\n"+md+"\n```";
        var rich=ChatFiles.FormatReply(combined,seen.Add);
        test(seen.SequenceEqual([image,own,video])&&rich.Contains(md),"inline and bare paths in order, leave code blocks intact");
        feed.Clear();window.Incoming(md);
        Until(()=>feed.Rendered==3);test(feed.Count==3&&!feed.Transcript.Contains("]("),"assistant image WAV cards");
        Capture(window,"media");
        feed.AutoScrollPosition=Point.Empty;Capture(window,"images");
        feed.Clear();window.Outgoing("",[image,own,video]);
        Until(()=>feed.Rendered==3);test(feed.Count==3,"user image WAV cards");
        Capture(window,"outgoing");
        window.AddFiles([image,own,video]);
        var queue=window.Controls.OfType<FlowLayoutPanel>().Single();
        Until(()=>queue.Controls.OfType<Panel>().Count(p=>p.Controls.OfType<PictureBox>().Any())==3);
        test(queue.Controls.Count==3&&api.Sent==1,"draft thumbnails for all media, no posting");
        Capture(window,"draft-media");
        File.Delete(own);
    }
}
