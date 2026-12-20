using System.Text.Json;
namespace WindowSill;

sealed record ThreadChoice(string Id,string Title){
    public override string ToString()=>Title+"   ·   "+Id[^6..];
    public static ThreadChoice[] Read(){
        Dictionary<string,ThreadChoice> rows=new();
        try{
            var folder=Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            using var input=new StreamReader(File.Open(Path.Combine(folder,"session_index.jsonl"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete));
            while(input.ReadLine() is string line){
                try{
                    using var doc=JsonDocument.Parse(line);
                    var x=doc.RootElement;
                    if(!x.TryGetProperty("id",out var id)||!Guid.TryParse(id.GetString(),out var g)||
                        !x.TryGetProperty("thread_name",out var name)||name.GetString() is not string title)continue;
                    rows.Remove(g.ToString());
                    rows[g.ToString()]=new(g.ToString(),title.ReplaceLineEndings(" "));
                }catch(Exception e) when(e is JsonException or InvalidOperationException){}
            }
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
        return rows.Values.Reverse().ToArray();
    }
}
sealed class ChatSettings:Form {
    readonly Color accent=Color.FromArgb(171,64,93),ink=Color.FromArgb(56,45,57),muted=Color.FromArgb(109,101,115);
    readonly Button local=new(){Text="Codex 桌面"},cli=new(){Text="Codex CLI"},remote=new(){Text="自定义 API"},save=new(){Text="保存并使用"},cancel=new(){Text="取消"};
    readonly Panel native=new(),external=new();
    readonly TextBox filter=new(){PlaceholderText="搜索对话名称或 ID"},thread=new(){PlaceholderText="也可以直接粘贴对话 ID"},
        url=new(),model=new(){PlaceholderText="填写服务商提供的模型 ID"},secret=new(){UseSystemPasswordChar=true},
        prompt=new(){Multiline=true,ScrollBars=ScrollBars.Vertical,AcceptsReturn=true,MaxLength=100000,PlaceholderText="可留空。这里的内容会作为 system 消息原样发送。"};
    readonly ListBox threads=new(){IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle,HorizontalScrollbar=true};
    readonly CheckBox stream=new(){Text="流式输出"};
    readonly CheckBox spoken=new(){Text="诗岸语音回复"};
    readonly Label status=new(){UseMnemonic=false};
    readonly Button fresh=new(){Text="新建对话"};
    bool api,busy,command;
    string nativeId="",cliId="";
    readonly ThreadChoice[] index;
    internal ChatOptions Result {get;private set;}
    internal ChatBridge? Target {get;private set;}
    public ChatSettings(ChatOptions previous,string id,ThreadChoice[]? choices=null){
        Result=previous;index=choices??ThreadChoice.Read();
        Text="聊天设置";StartPosition=FormStartPosition.CenterParent;TopMost=true;ShowInTaskbar=false;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        Font=new Font("Microsoft YaHei UI",10);ForeColor=ink;BackColor=Color.FromArgb(255,252,250);
        ClientSize=new Size(450,540);
        void Put(Control root,Control item,int x,int y,int w,int h){
            root.Controls.Add(item);item.SetBounds(x,y,w,h);
            if(item is Button b){
                b.Cursor=Cursors.Hand;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
                b.BackColor=Color.FromArgb(244,238,238);
            }
        }
        void Caption(Control root,string s,int y)=>Put(root,new Label{Text=s,TextAlign=ContentAlignment.MiddleLeft,ForeColor=muted},0,y,root==native?286:408,25);
        Put(this,local,20,18,135,38);Put(this,cli,157,18,135,38);Put(this,remote,294,18,136,38);
        Put(this,native,20,65,410,340);Put(this,external,20,65,410,340);
        Caption(native,"搜索本机对话",0);Put(native,filter,0,31,410,28);
        Put(native,threads,0,67,410,201);threads.ForeColor=ink;
        Caption(native,"目标对话 ID",275);Put(native,thread,0,304,410,27);
        Put(native,fresh,300,0,110,27);fresh.BringToFront();
        fresh.Click+=(_,_)=>{threads.ClearSelected();thread.Clear();filter.Clear();};
        Caption(external,"接口地址   ·   OpenAI 兼容 Chat Completions",0);
        Put(external,url,0,28,410,26);url.Text=previous.Url;
        Caption(external,"模型",60);Put(external,model,0,87,410,27);model.Text=previous.Model;
        Caption(external,"API 密钥   ·   仅当前 Windows 用户可解密",119);
        Put(external,secret,0,146,410,27);secret.Text=previous.Key;
        Caption(external,"原始提示词   ·   仅用于 API",179);
        Put(external,prompt,0,207,410,123);prompt.Text=previous.Prompt;
        url.TextChanged+=(_,_)=>{if(secret.Text==previous.Key)secret.Clear();};
        var keyButton=new Button{Text="按键映射与录音"};
        Put(this,keyButton,270,406,160,29);keyButton.Click+=(_,_)=>KeyMap.Edit(this);
        Put(this,stream,20,406,105,28);stream.Checked=previous.Stream;
        Put(this,spoken,130,406,137,28);spoken.Checked=previous.VoiceReply;
        Put(this,status,20,439,410,44);Put(this,cancel,193,486,93,36);Put(this,save,296,486,134,36);
        save.BackColor=accent;save.ForeColor=Color.White;
        cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
        void ListThreads(){
            threads.BeginUpdate();threads.Items.Clear();
            foreach(var row in index.Where(t=>t.Title.Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase)||
                t.Id.Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase))){
                int i=threads.Items.Add(row);
                if(row.Id==thread.Text)threads.SelectedIndex=i;
            }
            threads.EndUpdate();
        }
        nativeId=id;cliId=previous.CliId;thread.Text=id;ListThreads();
        filter.TextChanged+=(_,_)=>ListThreads();
        threads.SelectedIndexChanged+=(_,_)=>{if(threads.SelectedItem is ThreadChoice row)thread.Text=row.Id;};
        thread.TextChanged+=(_,_)=>{if((threads.SelectedItem as ThreadChoice)?.Id!=thread.Text)threads.ClearSelected();};
        local.Click+=(_,_)=>Mode(false);cli.Click+=(_,_)=>Mode(false,true);
        remote.Click+=(_,_)=>Mode(true);Mode(previous.External,previous.Cli);
        save.Click+=async (_,_)=>{
            if(busy)return;
            busy=true;save.Enabled=local.Enabled=cli.Enabled=remote.Enabled=native.Enabled=external.Enabled=stream.Enabled=spoken.Enabled=false;
            try{
                if(api){
                    var next=new ChatOptions(true,stream.Checked,url.Text.Trim(),model.Text.Trim(),secret.Text.Trim(),prompt.Text,false,previous.CliId,previous.VoiceReply);
                    next.Endpoint();
                    if(next.Model=="")throw new InvalidDataException("请填写模型 ID");
                    Result=next;
                }else if(command){
                    var value=thread.Text.Trim();
                    if(value!=""&&!Guid.TryParseExact(value,"D",out _))throw new InvalidDataException("请填写完整 ID，或点新建对话。");
                    status.Text="正在检查 Codex CLI…";
                    await Task.Run(()=>ChatCli.Check(value.ToLowerInvariant()));
                    if(IsDisposed||!Visible)return;
                    Result=previous with {External=false,Cli=true,CliId=value.ToLowerInvariant(),Stream=stream.Checked,VoiceReply=spoken.Checked};
                }else{
                    var client=new ChatBridge(thread.Text.Trim());
                    if(!client.Bound)throw new InvalidDataException("请选一个对话，或粘贴完整的对话 ID。");
                    status.Text="正在核对本机对话…";
                    await Task.Run(()=>client.Check());
                    if(IsDisposed||!Visible)return;
                    Target=client;Result=previous with {External=false,Cli=false,Stream=stream.Checked,VoiceReply=spoken.Checked};
                }
                DialogResult=DialogResult.OK;
            }catch(Exception ex){
                if(!IsDisposed){status.ForeColor=accent;status.Text=ex is InvalidDataException?ex.Message:command?"CLI 暂时不可用，请确认已安装并登录。":"暂时连不上这个对话，请在 Codex 中打开后重试。";}
            }finally{
                busy=false;
                if(!IsDisposed)save.Enabled=local.Enabled=cli.Enabled=remote.Enabled=native.Enabled=external.Enabled=stream.Enabled=spoken.Enabled=true;
            }
        };
    }
    internal void Mode(bool useApi,bool useCli=false){
        if(!api){if(command)cliId=thread.Text;else nativeId=thread.Text;}
        command=useCli;fresh.Visible=command;
        thread.PlaceholderText=command?"留空将在首次发送时新建对话":"可粘贴完整的对话 ID";
        if(!useApi){filter.Clear();thread.Text=command?cliId:nativeId;threads.ClearSelected();
            for(int i=0;i<threads.Items.Count;i++)if(((ThreadChoice)threads.Items[i]!).Id==thread.Text){threads.SelectedIndex=i;break;}
        }
        api=useApi;native.Visible=!api;external.Visible=api;spoken.Visible=!api;
        foreach(Button b in new[]{local,cli,remote}){
            bool selected=b==(api?remote:command?cli:local);
            b.BackColor=selected?Color.FromArgb(251,226,231):Color.FromArgb(245,241,240);
            b.ForeColor=selected?accent:muted;
        }
        status.ForeColor=muted;
        status.Text=api?"发送时会将提示词和本次 API 聊天的近期文字发给所填服务，可能计费。更换地址后请重新填密钥。":
            command?"留空新建对话，遇到占用时尝试桌面接续。语音回复需等待本机 SV2 渲染，点波形播放。":
            "保存时会核对对话。勾选语音回复后，每次请 Codex 用本机 SV2 渲染短语音，点波形播放。";
    }
}
