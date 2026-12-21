using System.Net.Http;
using System.Text.Json;
using System.Text;
namespace WindowSill;
static partial class ChatCheck {
    static void Capture(Form w,string name){
        Application.DoEvents();
        using var image=new Bitmap(w.Width,w.Height);
        w.DrawToBitmap(image,new Rectangle(Point.Empty,w.Size));
        image.Save("qa/chat-"+name+".png",System.Drawing.Imaging.ImageFormat.Png);
    }
    sealed class Mic:IChatRecorder {
        public bool Started,Closed;
        public void Start()=>Started=true;
        public byte[] Data=new byte[32000];
        public ReadOnlyMemory<byte> Read()=>Data;
        public byte[] Finish()=>ChatRecorder.Wave(Data);
        public void Dispose()=>Closed=true;
    }
    sealed class Fake:HttpMessageHandler {
        public string Data="",Type="text/event-stream",Authorization="",Url="";
        public JsonElement Payload;
        public bool Stall;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
            Url=req.RequestUri!.AbsoluteUri;Authorization=req.Headers.Authorization?.ToString()??"";
            using var doc=JsonDocument.Parse(await req.Content!.ReadAsByteArrayAsync(ct));
            Payload=doc.RootElement.Clone();
            if(Stall)await Task.Delay(Timeout.Infinite,ct);
            return new(System.Net.HttpStatusCode.OK){Content=new StringContent(Data,Encoding.UTF8,Type)};
        }
    }
    static void More(Icon icon,Action<bool,string> Test){
        string dir=Path.GetFullPath("qa/voice-test-"+Guid.NewGuid().ToString("N"));
        var fake=new Stub();
        var recorder=new Mic();
        using var w=new ChatWindow(_=>{},icon,fake){Opacity=0,Location=new(-5000,-5000),VoiceFolder=dir,RecorderFactory=()=>recorder};
        w.Show();Until(()=>w.Connection=="ready");
        var buttons=w.Controls.OfType<Button>();
        var mic=buttons.Single(b=>b.AccessibleName=="录制语音");
        var editor=w.Controls.OfType<TextBox>().Single();
        var submit=buttons.Single(b=>b.Text=="发送");
        mic.PerformClick();
        Test(recorder.Started&&w.HasDraft&&submit.Enabled&&editor.ReadOnly,"mic explicit start");
        w.VoiceTick();
        buttons.Single(b=>b.Text=="取消").PerformClick();
        Test(!w.HasDraft&&recorder.Closed&&fake.Sent==0&&!Directory.Exists(dir),"cancel without saving");
        mic.PerformClick();w.Hide();w.Show();
        Test(!w.HasDraft&&!w.Waiting&&fake.Sent==0,"hide stops recording");
        bool oldReview=KeyMap.Current.Review;
        try{KeyMap.Current.Review=false;mic.PerformClick();submit.PerformClick();Until(()=>!w.Waiting);}
        finally{KeyMap.Current.Review=oldReview;}
        string wav=Directory.GetFiles(dir,"*.wav").Single();
        var audio=File.ReadAllBytes(wav);
        Test(fake.Sent==1&&fake.Last.Contains("语音消息")&&fake.Last.Contains(wav.Replace('\\','/')),"one recorded message via bound client");
        Test(audio.Length==32044&&BitConverter.ToInt32(audio,24)==16000&&BitConverter.ToInt32(audio,40)==32000&&
            Encoding.ASCII.GetString(audio,0,4)=="RIFF","PCM WAV duration, header and sample rate");
        CheckVoiceCards(icon,dir,Test);
        CheckWriter(icon,Test);
        var id=Guid.NewGuid().ToString();
        using var settings=new ChatSettings(new(),id,[new(id,"窗沿的日常"),new(Guid.NewGuid().ToString(),"编曲与调校")]){
            Opacity=0,StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)};
        settings.Show();
        var spoken=settings.Controls.OfType<CheckBox>().Single(c=>c.Text=="诗岸语音回复");
        Test(spoken.Visible&&!spoken.Checked,"spoken replies are opt-in");
        spoken.Checked=true;
        Capture(settings,"settings");settings.Mode(true);Capture(settings,"api");
        Test(!spoken.Visible,"API has no native rendering control");
        var ids=settings.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<ListBox>()).Single();
        settings.Mode(false);ids.SelectedIndex=1;
        Test(ids.Parent!.Controls.OfType<TextBox>().Any(t=>t.Text==((ThreadChoice)ids.SelectedItem!).Id),"select distinct conversation");
        string selected=((ThreadChoice)ids.SelectedItem!).Id;
        settings.Mode(false,true);
        Capture(settings,"cli");
        Test(spoken.Visible&&spoken.Checked,"CLI supports voice requests");
        Test(ids.SelectedIndex==-1,"CLI starts separately without inheriting desktop ID");
        ids.SelectedIndex=0;settings.Mode(false);
        Test((ids.SelectedItem as ThreadChoice)?.Id==selected,"desktop selection retained");
        settings.Mode(false,true);
        Test((ids.SelectedItem as ThreadChoice)?.Id==id,"CLI selection retained");
        ids.Parent.Controls.OfType<Button>().Single(b=>b.Text=="新建对话").PerformClick();
        Test(ids.SelectedIndex==-1&&ids.Parent.Controls.OfType<TextBox>().All(t=>t.Text==""),"fresh CLI session");
        List<string> render=[],notes=[];
        var msgsCli=new ChatCli.Messages("a","b",true,render.Add,notes.Add);
        void Event(string method,object args)=>msgsCli.Handle(JsonSerializer.SerializeToElement(new{method,@params=args}));
        Event("item/started",new{threadId="a",turnId="b",item=new{type="agentMessage",phase="final_answer",id="x"}});
        foreach(var wrong in new[]{("c","b","x"),("a","d","x"),("a","b","z")})
            Event("item/agentMessage/delta",new{threadId=wrong.Item1,turnId=wrong.Item2,itemId=wrong.Item3,delta="other"});
        Event("item/reasoning/textDelta",new{threadId="a",turnId="b",itemId="x",delta="private"});
        Event("item/agentMessage/delta",new{threadId="a",turnId="b",itemId="x",delta="正确"});
        Test(render.SequenceEqual(["正确"]),"CLI filters thread, turn, item and event type");
        Test(!new ChatBridge("bad").Bound&&new ChatBridge(id).ThreadId==id,"strict thread ID");
        var mid=JsonSerializer.SerializeToElement(new{turns=new[]{new{id,status="inProgress",items=new[]{
            new{type="agentMessage",phase="final_answer",text="开头"}}}}});
        Test(ChatBridge.Match(mid,id) is {Finished:false,Text:null,Partial:"开头"},"Codex partial separate from final");
        var cfg=new ChatOptions(true,true,"http://127.0.0.1:9280/v1","example","test-only-key","   原始\n提示 ♡  ");
        string opt=Path.Combine(dir,"settings.dat");
        cfg.Save(opt);Test(ChatOptions.Load(opt)==cfg&&!Encoding.UTF8.GetString(File.ReadAllBytes(opt)).Contains(cfg.Key),"protected settings round-trip");
        Test(cfg.Endpoint().AbsolutePath=="/v1/chat/completions"&&(cfg with {Url="https://example.org/v1/chat/completions"}).Endpoint().AbsolutePath=="/v1/chat/completions","URL handling");
        foreach(string bad in new[]{"http://example.org","https://a:b@example.org/","https://example.org/?key=x"}){
            try{(cfg with {Url=bad}).Endpoint();throw new Exception("url accepted");}catch(InvalidDataException){Test(true,"unsafe endpoint rejected");}
        }
        using Fake handler=new();
        using var client=new HttpClient(handler);
        var service=new ChatApi(client);List<string> parts=[];
        string sse=": heartbeat\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"你好\"}}]}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"呀\"}}]}\n\ndata: [DONE]\n\n";
        handler.Data=sse;
        var answer=Task.Run(()=>service.Send(cfg,"测试",[wav,Path.GetFullPath("qa/chat-empty.png")],parts.Add,default)).GetAwaiter().GetResult();
        Test(answer=="你好呀"&&parts.SequenceEqual(["你好","呀"]),"SSE streaming deltas");
        var msgs=handler.Payload.GetProperty("messages");
        Test(msgs[0].GetProperty("role").GetString()=="system"&&msgs[0].GetProperty("content").GetString()==cfg.Prompt&&
            handler.Authorization=="Bearer "+cfg.Key&&handler.Url==cfg.Endpoint().AbsoluteUri,"API prompt preserved and isolated");
        var content=msgs[1].GetProperty("content");
        Test(content[1].GetProperty("input_audio").GetProperty("data").GetBytesFromBase64().SequenceEqual(audio)&&
            content[2].GetProperty("image_url").GetProperty("url").GetString()!.StartsWith("data:image/png;base64,")&&
            !msgs.ToString().Contains("语音_"),"API audio + image, no local path");
        handler.Data="{\"choices\":[{\"message\":{\"content\":\"第二条\"}}]}";handler.Type="application/json";
        parts.Clear();
        answer=Task.Run(()=>service.Send(cfg with {Stream=false},"再说",[],parts.Add,default)).GetAwaiter().GetResult();
        Test(answer=="第二条"&&!handler.Payload.GetProperty("stream").GetBoolean()&&parts.Count==0&&
            handler.Payload.GetProperty("messages").GetArrayLength()==4&&!handler.Payload.ToString().Contains("input_audio"),"nonstream text history, no repeat upload");
        handler.Type="text/event-stream";handler.Data=sse.Replace("data: [DONE]","");
        try{Task.Run(()=>service.Send(cfg,"测试",[],parts.Add,default)).GetAwaiter().GetResult();throw new Exception();}
        catch(InvalidDataException){Test(true,"truncated stream detected");}
        handler.Stall=true;
        using var stop=new CancellationTokenSource(150);
        try{Task.Run(()=>service.Send(cfg,"测试",[],parts.Add,stop.Token)).GetAwaiter().GetResult();throw new Exception();}
        catch(OperationCanceledException){Test(true,"cancel in-flight request");}
        handler.Stall=false;handler.Data=sse;
        var reactions=new List<Mood>();
        using var apiWindow=new ChatWindow(reactions.Add,icon,fake,cfg with {VoiceReply=true},new ChatApi(client)){Opacity=0,Location=new(-5000,-5000)};
        apiWindow.Show();Until(()=>apiWindow.Connection=="api");
        var input=apiWindow.Controls.OfType<TextBox>().Single();
        var go=apiWindow.Controls.OfType<Button>().Single(b=>b.Text=="发送");
        var feed=apiWindow.Controls.OfType<ChatWindow.Feed>().Single();
        input.Text="第一条";go.PerformClick();Until(()=>!apiWindow.Waiting);
        Test(!handler.Payload.ToString().Contains("sv2-speech-tuning"),"never send local voice instructions to API");
        Test(fake.Sent==1&&feed.Count==2&&feed.Transcript=="第一条\n\n你好呀\n\n"&&!apiWindow.HasDraft,"API UI routes and finalizes a single bubble");
        reactions.Clear();handler.Data=sse.Replace("你好","要哪").Replace("呀","套？");
        input.Text="选模型";go.PerformClick();Until(()=>!apiWindow.Waiting);
        Test(reactions.SequenceEqual(new[]{Mood.Think,Mood.Question}),"streamed question triggers once on completion");
        handler.Stall=true;input.Text="别发错";go.PerformClick();
        apiWindow.Controls.OfType<Button>().Single(b=>b.Text=="停止生成").PerformClick();
        Until(()=>!apiWindow.Waiting);
        Test(input.Text=="别发错"&&feed.Count==4&&go.Enabled,"API UI stop keeps draft");
        feed.Add(false,"这是用来检查多行文字的回复，后面的句子会自动换行。\n这里应该是新的一行，表情也要保留。♡");
        Capture(apiWindow,"multiline");
        File.Delete(wav);File.Delete(opt);Directory.Delete(dir);
    }
}
