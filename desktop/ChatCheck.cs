using System.Text.Json;
namespace WindowSill;

static partial class ChatCheck {
    sealed class Stub:IWindowChat {
        public bool Bound=>true;
        public bool Offline;
        public int Sent;
        public string Last="",Extra="";
        public string[] Saved=[];
        public string? Ticket=>Saved.FirstOrDefault();
        public bool Busy;
        public string Receipt="ours";
        public string[] LoadPending()=>Saved;
        public void SavePending(IEnumerable<string> ids)=>Saved=ids.ToArray();
        public Task Check()=>Task.CompletedTask;
        public Task<string> Send(string message,Action submitting){
            if(Offline)throw new IOException();
            submitting();Last=message;Sent++;return Task.FromResult(Receipt);
        }
        public Task<ChatBridge.Reply> Read(string turn){
            if(turn=="next")return Task.FromResult(new ChatBridge.Reply(true,"看到了第二轮","已回复"));
            if(turn!="ours")throw new InvalidDataException();
            if(Busy)return Task.FromResult(new ChatBridge.Reply(false,null,"正在处理","已收到消息，正在检查小窗。"));
            return Task.FromResult(new ChatBridge.Reply(true,"收到呀！你刚才是不是又点了我的呆毛 ( •̀ᴗ•́ )"+Extra,"已回复"));
        }
    }
    static void Until(Func<bool> ok){
        var sw=System.Diagnostics.Stopwatch.StartNew();
        while(!ok()){if(sw.ElapsedMilliseconds>6000)throw new TimeoutException();Application.DoEvents();Thread.Sleep(5);}
    }
    internal static int CheckPortrait(){
        if(!Core.UseCubism)throw new InvalidOperationException("Select a model pack for portrait-test.");
        using var q=new Core("models","ShianQ");
        using var bust=new Core("models","Shian",2);
        using var first=new ModelPortrait(q);
        using var second=new ModelPortrait(bust);
        using var window=new ChatWindow(_=>{},first.Icon,new Stub(),model:first){Opacity=0,Location=new(-5000,-5000)};
        using var stage=new Stage();
        window.Show();
        void Verify(Core model,ModelPortrait art){
            var boxes=window.Controls.OfType<PictureBox>().ToArray();
            if(!boxes.Any(b=>b.Image==art.Face)||!boxes.Any(b=>b.Image==art.Welcome))
                throw new InvalidDataException("Chat artwork does not match active model");
            var drive=new Motion();
            void Frame(Mood mood){
                for(int i=0;i<14;i++)drive.Step(model,.025f,mood,.2f,0,false,false);
                stage.Paint(model,drive,340,312);
                window.RefreshPortrait(stage);
            }
            Frame(Mood.Idle);
            Capture(window,model.Name);
            using var before=new Bitmap(art.Face);
            Frame(Mood.Glad);
            int changed=0;
            for(int y=0;y<before.Height;y++)for(int x=0;x<before.Width;x++)
                if(before.GetPixel(x,y)!=art.Face.GetPixel(x,y))changed++;
            if(changed<100)throw new InvalidDataException("Portrait did not animate");
            Console.WriteLine($"OK {model.Name} live avatar: {changed} pixels changed");
        }
        Verify(q,first);
        window.SetPortrait(second);
        Verify(bust,second);
        window.SetPortrait(first);
        if(window.Icon!=first.Icon)throw new InvalidDataException("Icon did not switch back");
        return 0;
    }
    public static int Run(string[] args){
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Control.CheckForIllegalCrossThreadCalls=true;
        static void Test(bool ok,string name){
            if(!ok)throw new InvalidDataException(name);
            Console.WriteLine("OK "+name);
        }
        foreach(var t in new[]{"要听这一版吗？","哪一张? ♡","继续吗","**选哪套？**\n1. Q 版\n2. 半身版"})
            Test(ChatWindow.ReplyMood(t)==Mood.Question,"recognize question");
        foreach(var t in new[]{"完成啦","`x ? a : b`","> 是这个吗？\n是的。","https://example.org/?q=abc","```js\n// why?\n```"})
            Test(ChatWindow.ReplyMood(t)==Mood.Done,"ignore non-question");
        var askPage=JsonSerializer.SerializeToElement(new {turns=new[]{new{id="a",status="inProgress",
            items=new[]{new{type="dynamicToolCall",tool="request_user_input",status="inProgress",id="prompt"}}}}});
        Test(ChatBridge.Match(askPage,"a") is {Prompt:"prompt",Finished:false}&&ChatBridge.Match(askPage,"b")==null,"pending question belongs to this turn");
        var key=Guid.NewGuid().ToString();
        var route="ask:"+Fields.PrivateKey(key);
        Test(ChatWindow.MatchesQuestion(route,new(),key)&&!ChatWindow.MatchesQuestion(route,new(External:true),key)&&
            !ChatWindow.MatchesQuestion(route,new(),Guid.NewGuid().ToString())&&ChatWindow.MatchesQuestion(route,new(Cli:true,CliId:key),""),
            "native question only for linked conversation");
        var meta=new LogMeta();
        long stamp=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        byte[] EventRow(string name)=>JsonSerializer.SerializeToUtf8Bytes(new{timestamp=DateTimeOffset.FromUnixTimeMilliseconds(stamp),
            type="response_item",payload=new{type="function_call",name,arguments="request_user_input"}});
        meta.Parse(EventRow("other"),0,stamp);
        Test(meta.QuestionTime==0,"ignore quoted tool name in arguments");
        meta.Parse(EventRow("request_user_input_async"),0,stamp);
        Test(meta.QuestionTime==stamp,"detect request for user input");
        var home=Path.Combine(Path.GetTempPath(),"WindowSill-ask-"+Guid.NewGuid().ToString("N"));
        var folder=Directory.CreateDirectory(Path.Combine(home,"sessions"));
        var file=Path.Combine(folder.FullName,"ask.jsonl");
        try{
            File.WriteAllText(file,JsonSerializer.Serialize(new{type="session_meta",payload=new{id=key}})+"\n");
            var ledger=new NativeLedger(home);
            var events=new List<string>();
            void Poll()=>ledger.Poll(DateTimeOffset.FromUnixTimeMilliseconds(stamp),(tag,_)=>events.Add(tag),default,true);
            Poll();
            File.AppendAllText(file,System.Text.Encoding.UTF8.GetString(EventRow("request_user_input"))+"\n");
            Poll();Poll();
            Test(events.Count(e=>e==route)==1,"native prompt emitted once across polls");
        }finally{File.Delete(file);folder.Delete();Directory.Delete(home);}
        var page=JsonSerializer.SerializeToElement(new {turns=new[]{
            new{id="qq",status="completed",items=new[]{new{type="agentMessage",phase="final_answer",text="other"}}},
            new{id="me",status="completed",items=new[]{new{type="agentMessage",phase="commentary",text="progress"},
                new{type="agentMessage",phase="final_answer",text="答复♡"}}},
            new{id="wait",status="inProgress",items=new[]{new{type="agentMessage",phase="commentary",text="not yet"}}},
            new{id="interrupted",status="interrupted",items=new[]{new{type="agentMessage",phase="commentary",text="stop"}}}
        }});
        Test(ChatBridge.Match(page,"me") is {Finished:true,Text:"答复♡"},"match exact turn and final only");
        Test(ChatBridge.Match(page,"unknown")==null,"never use another turn");
        Test(ChatBridge.Match(page,"wait") is {Finished:false,Text:null,Progress:"not yet"},"busy progress separate from reply");
        Test(ChatBridge.Match(page,"interrupted") is {Finished:true,Text:null},"interrupted");
        foreach(var box in new[]{new Rectangle(-1700,40,1500,800),new Rectangle(0,0,1300,850)}){
            foreach(int sx in new[]{box.Left,box.Right-300})foreach(int sy in new[]{box.Top,box.Bottom-270}){
                Rectangle pet=new(sx,sy,300,270);Size size=new(360,360);
                Rectangle chat=new(ChatWindow.Position(pet,box,size,9),size);
                Test(box.Contains(chat)&&!chat.IntersectsWith(pet),"seat "+sx+"/"+sy);
            }
        }
        if(args.Length>=2&&args[1]=="--test-output")return CheckPreviewOutput(args.ElementAtOrDefault(2));
        if(args.Length==3&&args[1]=="--reply")return CheckSpokenReply(Path.GetFullPath(args[2]),Test);
        if(args.Length>1){
            var api=new ChatBridge();
            api.Check().GetAwaiter().GetResult();
            var result=api.Read(args[1]).GetAwaiter().GetResult();
            Test(result.Finished&&!string.IsNullOrWhiteSpace(result.Text),"read completed reply from bound thread");
        }
        Directory.CreateDirectory("qa");
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        using var icon=Seed.IconForPet();
        var stub=new Stub();
        var motions=new List<Mood>();
        using var window=new ChatWindow(motions.Add,icon,stub);
        window.Opacity=0;
        window.Location=new Point(-5000,-5000);
        window.Show();
        Until(()=>window.Connection=="ready");
        var entry=window.Controls.OfType<TextBox>().Single();
        var send=window.Controls.OfType<Button>().Single(b=>b.Text=="发送");
        Capture(window,"empty");
        entry.Text="   ";Test(!send.Enabled,"block blank");
        entry.Text="小岸，你躲在窗沿下面干嘛？";
        stub.Offline=true;send.PerformClick();
        Until(()=>window.Connection=="offline"&&!window.Waiting&&send.Enabled);
        Test(entry.Text.StartsWith("小岸")&&stub.Sent==0,"offline keeps text");
        stub.Offline=false;send.PerformClick();send.PerformClick();
        Until(()=>stub.Ticket!=null&&entry.TextLength==0&&!entry.ReadOnly);
        Test(!send.Enabled&&entry.Text==""&&stub.Sent==1,"single submit");
        window.Hide();
        Console.WriteLine("waiting while hidden");
        Until(()=>!window.Waiting);
        Test(motions.Last()==Mood.Done,"normal answer completes");
        Console.WriteLine("reply done");
        window.Show();
        Test(stub.Ticket==null,"hidden reply received");
        entry.Text="被发现啦";entry.SelectionStart=entry.TextLength;entry.SelectionLength=0;
        using var image=new Bitmap(window.Width,window.Height);
        window.DrawToBitmap(image,window.ClientRectangle);
        image.Save("qa/chat-preview.png",System.Drawing.Imaging.ImageFormat.Png);
        entry.Text="第一行\r\n第二行♡";
        window.Hide();window.Show();
        Test(entry.Text=="第一行\r\n第二行♡","draft survives hide/show");
        Test(window.Controls.OfType<ChatWindow.Feed>().Single().Transcript.Contains("收到"),"Unicode text");
        var zone=Screen.PrimaryScreen!.WorkingArea;
        Rectangle avatar=new(zone.Left,zone.Top,220,200);
        window.Follow(avatar,zone);
        var pos=new Point(zone.X+90,zone.Y+70);
        window.MoveTo(pos);avatar.Offset(93,112);window.Follow(avatar,zone);
        Test(window.Location==pos,"manual chat position stays put");
        window.MoveTo(new Point(zone.Right+100,zone.Top-200));
        Test(window.Right==zone.Right&&window.Top==zone.Top,"chat stays in frame");
        string png=Path.GetFullPath("qa/chat-preview.png"),doc=Path.GetFullPath("README.md");
        var queue=window.Controls.OfType<FlowLayoutPanel>().Single();
        var clip=new DataObject();clip.SetText("正常文字");
        Test(!window.PasteData(clip),"plain text paste fallback");
        clip.SetImage(image);Test(window.PasteData(clip),"paste screenshot");
        Until(()=>queue.Controls[0].Controls.OfType<PictureBox>().Any());
        var pasted=queue.Controls[0].Controls.OfType<Label>().Single().Text;
        var screenshot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowSill","Clipboard",pasted);
        queue.Controls[0].Controls.OfType<Button>().Single().PerformClick();
        try{
            using var preview=ChatFiles.Preview(screenshot,200);
            Test(preview!=null&&Math.Max(preview.Width,preview.Height)==200&&Math.Abs(preview.Width*image.Height-preview.Height*image.Width)<=Math.Max(image.Height,image.Width),"clipboard PNG and preview");
        }finally{File.Delete(screenshot);}
        string link="![预览](</"+png.Replace('\\','/')+">)";
        var found=new List<string>();
        ChatFiles.FormatReply(link+" [说明]("+doc+") [web](https://example.org/test) [net](//host/share)",found.Add);
        Test(found.SequenceEqual([png,doc]),"only local file references");
        entry.Clear();
        var copied=new DataObject(DataFormats.FileDrop,new[]{png,doc,doc,screenshot,Path.GetDirectoryName(png)!});
        Test(window.PasteData(copied),"paste file list");
        Test(send.Enabled&&queue.Controls.Count==2,"attachment-only, dedup and invalid paths");
        queue.Controls[1].Controls.OfType<Button>().Single().PerformClick();
        Test(queue.Controls.Count==1,"remove one attachment");
        var drop=new DragEventArgs(new DataObject(DataFormats.FileDrop,new[]{doc}),0,0,0,DragDropEffects.Copy,DragDropEffects.None);
        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        typeof(Control).GetMethod("OnDragEnter",flags)!.Invoke(entry,[drop]);
        typeof(Control).GetMethod("OnDragDrop",flags)!.Invoke(entry,[drop]);
        Test(drop.Effect==DragDropEffects.Copy&&queue.Controls.Count==2,"drop on editor");
        Until(()=>queue.Controls[0].Controls.OfType<PictureBox>().Any());
        entry.Text="帮我看看这张图和说明书 ♡";
        using var snap=new Bitmap(window.Width,window.Height);
        window.DrawToBitmap(snap,window.ClientRectangle);
        snap.Save("qa/chat-attachments.png",System.Drawing.Imaging.ImageFormat.Png);
        Test(ChatFiles.Compose(entry.Text,[png,doc]).EndsWith(entry.Text),"body with files");
        stub.Offline=true;send.PerformClick();
        Until(()=>window.Connection=="offline"&&!window.Waiting&&send.Enabled);
        Test(queue.Controls.Count==2&&entry.Text.Length>0,"keep attachments on failure");
        entry.Clear();stub.Offline=false;stub.Extra="\n你要哪一张？\n"+link;send.PerformClick();
        Until(()=>stub.Ticket!=null&&!entry.ReadOnly);
        Test(!window.HasDraft&&!queue.Visible&&stub.Sent==2&&stub.Last.Contains(png.Replace('\\','/'))&&
            stub.Last.Contains(doc.Replace('\\','/')),"file-only send and cleanup");
        Until(()=>!window.Waiting);
        Test(motions.Last()==Mood.Question,"linked desktop question followed by an attachment");
        Test(window.Controls.OfType<Button>().Any(b=>b.Visible&&b.Text=="附件 2")&&
            window.Controls.OfType<ChatWindow.Feed>().Single().Transcript.EndsWith("〔chat-preview.png〕\n\n"),"reply attachments");
        window.Hide();
        var slow=new Stub{Saved=["ours"],Busy=true};
        using var resumed=new ChatWindow(_=>{},icon,slow){Opacity=0,Location=new Point(-5000,-5000)};
        resumed.Show();
        var banner=resumed.Controls.OfType<Label>().Single(l=>l.AccessibleName=="本轮进度");
        var transcript=resumed.Controls.OfType<ChatWindow.Feed>().Single();
        Until(()=>banner.Visible&&banner.Text.Contains("正在检查"));
        Test(transcript.Count==0,"no fake message on resume");
        var composer=resumed.Controls.OfType<TextBox>().Single();
        var more=resumed.Controls.OfType<Button>().Single(b=>b.Text=="追加");
        composer.Text="补充测试";more.PerformClick();
        Until(()=>slow.Sent==1&&composer.TextLength==0);
        Test(slow.Saved.Length==1&&resumed.Waiting,"append to same receipt");
        Until(()=>banner.Text.Contains("正在检查"));
        using var waitShot=new Bitmap(resumed.Width,resumed.Height);
        resumed.DrawToBitmap(waitShot,resumed.ClientRectangle);
        waitShot.Save("qa/chat-progress.png",System.Drawing.Imaging.ImageFormat.Png);
        slow.Receipt="next";composer.Text="再发一条";more.PerformClick();
        Until(()=>slow.Saved.Length==2);
        Test(slow.Saved.SequenceEqual(["ours","next"]),"separate ticket retained");
        slow.Busy=false;
        Until(()=>!resumed.Waiting);
        Test(!banner.Visible&&transcript.Transcript.Contains("看到了第二轮")&&transcript.Transcript.Split("收到").Length==2&&
            !transcript.Transcript.Contains("正在检查")&&slow.Saved.Length==0&&more.Text=="发送","two replies, no stale progress or duplicate");
        More(icon,Test);
        return 0;
    }
}
