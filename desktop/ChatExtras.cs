using System.Text;
namespace WindowSill;

sealed partial class ChatWindow {
    ChatOptions options=new();
    ChatApi service=new();
    internal Func<IChatCli> CliFactory=()=>new ChatCli();
    internal Func<string,IWindowChat> RelayFactory=id=>new ChatBridge(id,requireLoaded:true);
    IWindowChat? relay;
    IWindowChat DesktopClient=>relay??api;
    void StartRelay(IWindowChat target){
        relay=target;Connection="cli";
        hint.Text="CLI  ·  桌面接续";
        tooltips.SetToolTip(hint,"对话已在 Codex 桌面端打开，使用同一对话接收回复。\n"+options.CliId);
    }
    void EndRelay(){
        if(relay==null)return;
        relay=null;Connection="cli";CliTitle();
    }
    bool configError;
    CancellationTokenSource? cancelApi;
    readonly System.Windows.Forms.Timer recordClock=new(){Interval=150};
    IChatRecorder? recording;
    internal Func<IChatRecorder> RecorderFactory=()=>new ChatRecorder();
    internal string VoiceFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowSill","Voice");
    long started;
    int preview=-1;
    bool ReadyToSend=>!configError&&(options.External||options.Cli||api.Bound);
    void ShowPartial(string text){
        Empty(false);
        if(preview<0)preview=log.Add(false,text);
        else log.Change(preview,text);
    }
    void ClearPartial(){log.Remove(preview);preview=-1;}
    void OpenRoute(){
        if(configError){hint.Text="配置无法读取";state.Text="请重新设置连接";Connection="offline";RefreshInput();return;}
        if(options.Cli){
            Connection="cli";state.Text="CLI 已配置";CliTitle();RefreshInput();
            if(Guid.TryParseExact(options.CliId,"D",out _)){
                var target=RelayFactory(options.CliId);
                try{tickets.AddRange(target.LoadPending());}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
                if(pending!=null){StartRelay(target);StartWaiting("正在同步本轮回复");RefreshInput();ReadReply();}
            }
        }else if(options.External){
            hint.Text="API  ·  "+options.Endpoint().Authority+"  /  "+options.Model;
            Connection="api";state.Text="API 已配置";RefreshInput();
        }else{
            string id=(api as ChatBridge)?.ThreadId??"";
            var title=id==""?"窗沿":ThreadChoice.Read().FirstOrDefault(t=>t.Id==id)?.Title??id;
            hint.Text=api.Bound?"Codex  ·  "+title:"未绑定对话";
            try{tickets.AddRange(api.LoadPending());}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
            if(pending!=null){StartWaiting("正在同步本轮回复");RefreshInput();ReadReply();}
            else Connect();
        }
        if(!options.Cli)tooltips.SetToolTip(hint,hint.Text+(!options.External&&api is ChatBridge b?"\n"+b.ThreadId:"")+"\n拖动聊天框 · 双击恢复跟随");
    }
    void CliTitle(){
        string id=options.CliId;
        hint.Text="CLI  ·  "+(id==""?"新建对话":ThreadChoice.Read().FirstOrDefault(t=>t.Id==id)?.Title??id[..8]+"…"+id[^6..]);
        tooltips.SetToolTip(hint,hint.Text+"\n"+id);
    }
    void Configure(){
        if(Waiting||checking)return;
        StopOutput();
        var current=(api as ChatBridge)?.ThreadId??"";
        using var dialog=new ChatSettings(options,current){Icon=Icon};
        var result=dialog.ShowDialog(this);UpdateTips();
        if(result!=DialogResult.OK)return;
        var next=dialog.Result;
        bool change=configError||next.External!=options.External||next.Cli!=options.Cli||(next.Cli?next.CliId!=options.CliId:next.External
            ?options with {Stream=next.Stream}!=next:dialog.Target?.ThreadId!=current);
        if(change&&HasDraft&&(!options.External||!next.External||next.Url!=options.Url)){
            MessageBox.Show(this,"有未发的文字或附件，请处理草稿后再切换连接。","保留当前连接");return;
        }
        try{
            next.Save();
            if(dialog.Target is {} target&&current!=target.ThreadId){
                try{target.SaveBinding();}catch{options.Save();throw;}
            }
        }catch(Exception){MessageBox.Show(this,"无法保存聊天配置，请检查本机用户目录的写入权限。");return;}
        if(change){
            service=new();log.Clear();Empty(true);history.Clear();past.Visible=false;fileMenu?.Dispose();fileMenu=null;
        }
        if(dialog.Target!=null)api=dialog.Target;
        configError=false;options=next;OpenRoute();entry.Focus();
    }
    void WireExtras(){
        gear.Click+=(_,_)=>Configure();
        entry.GotFocus+=(_,_)=>Invalidate();entry.LostFocus+=(_,_)=>Invalidate();
        WireVoice();
        state.TextChanged+=(_,_)=>tooltips.SetToolTip(state,state.Text);
    }
    void SubmitRemote(string text,string[] paths){
        if(options.External){
        try{ChatApi.Validate(paths);}
        catch(Exception ex){state.Text=ex is InvalidDataException?ex.Message:"请检查附件";return;}
        if(paths.Length>0&&MessageBox.Show(this,$"将向 {options.Endpoint().Authority} 上传以下附件的内容。\n\n"+
            string.Join("\n",paths.Select(Path.GetFileName))+"\n\n确认发送吗？","API 附件",MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        }
        posting=true;entry.Clear();cancelApi=new(TimeSpan.FromMinutes(options.Cli?20:3));var token=cancelApi.Token;
        state.Text=options.Cli?"正在连接 CLI…":"正在生成…";RefreshInput();
        Empty(false);
        int outgoing=log.Count;Outgoing(text,paths);
        mood(Mood.Think);
        var buffer=new StringBuilder();
        string error=options.Cli?"CLI 连接中断，请检查配置":"连接异常，请检查 API 设置";
        string cliId="";bool busyWriter=false,askUser=false;
        void Dispatch(Action action)=>BeginInvoke(()=>{if(!IsDisposed&&cancelApi?.Token==token&&!token.IsCancellationRequested)action();});
        void Finish(){
            posting=false;cancelApi?.Dispose();cancelApi=null;
            RefreshInput();if(Visible&&ContainsFocus)entry.Focus();
        }
        Background(async ()=>{
            try{
                if(options.Cli){
                    using var cli=CliFactory();
                    Dispatch(()=>state.Text="CLI 正在回复…");
                    var result=await cli.Send(options.CliId,options.CodexText(text),paths,options.Stream,snapshot=>{
                        buffer.Clear();buffer.Append(snapshot);
                        Dispatch(()=>ShowPartial(ChatFiles.DisplayText(snapshot)));
                    },note=>Dispatch(()=>state.Text=note.ReplaceLineEndings(" ")),token);
                    cliId=result.id;return result.reply;
                }
                long last=0;
                return await service.Send(options,text,paths,delta=>{
                    buffer.Append(delta);
                    long now=Environment.TickCount64;
                    if(now-last<50)return;
                    last=now;
                    var snapshot=buffer.ToString();
                    Dispatch(()=>ShowPartial(ChatFiles.DisplayText(snapshot)));
                },token);
            }catch(ChatCli.WriterBusy) when(options.Cli&&Guid.TryParseExact(options.CliId,"D",out _)){
                busyWriter=true;error="对话被占用，尚未发送";throw;
            }catch(ChatCli.InputNeeded ex){error=ex.Message;askUser=true;throw;}
            catch(InvalidDataException ex){error=ex.Message;throw;}
            catch(OperationCanceledException){error="已停止或超时";throw;}
            catch(System.Text.Json.JsonException){error=options.Cli?"CLI 协议异常":"返回格式异常，请检查 API 地址";throw;}
        },reply=>{
            ClearPartial();Incoming(reply);
            Sent(paths);entry.Clear();state.Text="已回复";
            if(options.Cli&&options.CliId==""&&cliId!=""){
                options=options with {CliId=cliId};CliTitle();
                try{options.Save();}catch{state.Text="CLI 对话仅本次有效";}
            }
            Finish();mood(ReplyMood(reply));
        },()=>{
            if(preview>=0){log.Change(preview,ChatFiles.DisplayText(buffer.ToString())+"\n〔回复未完成〕");preview=-1;}
            else while(log.Count>outgoing)log.Remove(log.Count-1);
            entry.Text=text;entry.SelectionStart=entry.TextLength;Empty(log.Count==0);state.Text=error;Finish();
            if(askUser&&!token.IsCancellationRequested)mood(Mood.Question);
            if(busyWriter&&!token.IsCancellationRequested){StartRelay(RelayFactory(options.CliId));SubmitDesktop(text,paths);}
        });
    }
}
