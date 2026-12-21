using System.Diagnostics;
using System.Text.Json;
using System.Text;
namespace WindowSill;

// One private stdio transport per request. Never pass prompts or API credentials on the command line.
interface IChatCli:IDisposable {
    Task<(string id,string reply)> Send(string id,string text,string[] files,bool stream,
        Action<string> display,Action<string> status,CancellationToken ct);
}

sealed class ChatCli:IChatCli {
    internal sealed class InputNeeded:Exception {public InputNeeded():base("CLI 正在提问，请在终端继续"){} }
    internal sealed class WriterBusy:Exception {}
    // Only a rejected resume is safe to route elsewhere. A failed turn/start may already have delivered.
    internal static bool WriterConflict(string method,string? id,JsonElement message){
        if(method!="thread/resume"||!Guid.TryParseExact(id,"D",out _)||
            !message.TryGetProperty("error",out var error)||error.ValueKind!=JsonValueKind.Object||
            !error.TryGetProperty("message",out var detail)||detail.ValueKind!=JsonValueKind.String)return false;
        var reason=detail.GetString()!;
        return reason.Contains("already has an active writer",StringComparison.OrdinalIgnoreCase)
            &&reason.Contains(id!,StringComparison.OrdinalIgnoreCase);
    }
    readonly Process proc;
    readonly StreamWriter input;
    readonly StreamReader output;
    int serial;
    static string Workspace=>Directory.CreateDirectory(Path.Combine(NativeLedger.AppDirectory,"Workspace")).FullName;
    static string Executable(){
        var npm=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"npm","node_modules","@openai","codex");
        string[] roots=[Path.Combine(npm,"node_modules","@openai","codex-win32-x64"),npm];
        foreach(var root in roots)foreach(var sub in new[]{"bin","codex"}){
            var file=Path.Combine(root,"vendor","x86_64-pc-windows-msvc",sub,"codex.exe");
            if(File.Exists(file))return file;
        }
        foreach(var dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){
            var folder=dir.Trim().Trim('"');
            if(!Path.IsPathFullyQualified(folder))continue;
            var exe=Path.Combine(folder,"codex.exe");
            if(File.Exists(exe))return exe;
        }
        throw new InvalidDataException("未找到 codex.exe，请先安装 Codex CLI");
    }
    public ChatCli(){
        var utf8=new UTF8Encoding(false);
        var start=new ProcessStartInfo(Executable()){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardInputEncoding=utf8,StandardOutputEncoding=utf8,StandardErrorEncoding=utf8,
            WorkingDirectory=Workspace
        };
        start.ArgumentList.Add("app-server");start.ArgumentList.Add("--stdio");
        start.Environment.Remove("CODEX_THREAD_ID");
        start.Environment.Remove("CODEX_APP_TOOLS_PIPE_PATH");
        proc=Process.Start(start)??throw new IOException();
        proc.BeginErrorReadLine();
        input=proc.StandardInput;input.AutoFlush=true;output=proc.StandardOutput;
    }
    Task Write(object data,CancellationToken ct)=>input.WriteLineAsync(JsonSerializer.Serialize(data).AsMemory(),ct);
    async Task<JsonElement> Next(CancellationToken ct){
        while(true){
            string? line=await output.ReadLineAsync(ct);
            if(line==null)throw new InvalidDataException("CLI 已断开，请检查登录和版本");
            if(!line.StartsWith('{'))continue;
            using var doc=JsonDocument.Parse(line);
            var root=doc.RootElement;
            if(root.TryGetProperty("method",out _)&&root.TryGetProperty("id",out var requestId)){
                // An unattended chat window must never grant approvals or answer tool questions.
                await Write(new{id=requestId,error=new{code=-32601,message="Interactive request unavailable in chat"}},ct);
                if(root.TextOf("method")=="item/tool/requestUserInput")throw new InputNeeded();
                throw new InvalidDataException("CLI 需要交互确认，请在终端继续");
            }
            return root.Clone();
        }
    }
    async Task<JsonElement> Call(string method,object args,CancellationToken ct,List<JsonElement>? early=null,string? resumeId=null){
        int id=++serial;
        await Write(new{id,method,@params=args},ct);
        while(true){
            var message=await Next(ct);
            if(!message.TryGetProperty("id",out var key)||key.GetInt32()!=id){
                if(early!=null&&message.TryGetProperty("method",out _))early.Add(message);
                continue;
            }
            if(WriterConflict(method,resumeId,message))throw new WriterBusy();
            if(!message.TryGetProperty("result",out var result))throw new InvalidDataException(method switch{
                "thread/read" or "thread/resume"=>"CLI 无法打开该对话，请核对 ID",
                "turn/start"=>"CLI 拒绝了输入，请检查模型与附件支持",
                _=>"CLI 启动失败，请检查配置与版本"
            });
            return result;
        }
    }
    async Task Initialize(CancellationToken ct){
        await Call("initialize",new{clientInfo=new{name="shian_window",title="窗沿聊天",version="1.0.0"},capabilities=new{}},ct);
        await Write(new{method="initialized"},ct);
    }
    static string Verify(JsonElement result,string id){
        var thread=result.GetProperty("thread");
        var actual=thread.GetProperty("id").GetString();
        if(!Guid.TryParseExact(actual,"D",out _)||id!=""&&id!=actual)throw new InvalidDataException("CLI 对话 ID 不符");
        if(thread.TryGetProperty("status",out var state)&&state.GetProperty("type").GetString()=="active")
            throw new InvalidDataException("该对话正在运行，稍后再试");
        return actual!;
    }
    public static async Task Check(string id){
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(18));
        using var cli=new ChatCli();
        await cli.Initialize(limit.Token);
        if(id!="")Verify(await cli.Call("thread/read",new{threadId=id,includeTurns=false},limit.Token),id);
    }
    internal sealed class Messages(string thread,string turn,bool stream,Action<string> display,Action<string> status){
        string? item;
        readonly StringBuilder text=new();
        long last;
        public string? Handle(JsonElement evt){
            if(!evt.TryGetProperty("method",out var name)||!evt.TryGetProperty("params",out var p)||
                !p.TryGetProperty("threadId",out var t)||t.GetString()!=thread)return null;
            if(name.GetString()=="turn/completed"){
                var end=p.GetProperty("turn");
                if(end.GetProperty("id").GetString()!=turn)return null;
                if(end.GetProperty("status").GetString()!="completed")throw new InvalidDataException("CLI 回复中断，请核对登录、模型或额度");
                if(text.Length==0)throw new InvalidDataException("CLI 未返回正文");
                return text.ToString();
            }
            if(!p.TryGetProperty("turnId",out var tid)||tid.GetString()!=turn)return null;
            switch(name.GetString()){
                case "item/started":
                case "item/completed":
                    var msg=p.GetProperty("item");
                    if(msg.GetProperty("type").GetString()!="agentMessage")break;
                    string? phase=msg.TryGetProperty("phase",out var ph)?ph.GetString():null;
                    if(phase=="commentary"){
                        if(msg.TryGetProperty("text",out var note)&&!string.IsNullOrWhiteSpace(note.GetString()))status(note.GetString()!);
                        break;
                    }
                    if(phase!=null&&phase!="final_answer")break;
                    item=msg.GetProperty("id").GetString();
                    if(name.GetString()=="item/started")text.Clear();
                    if(msg.TryGetProperty("text",out var full)&&!string.IsNullOrEmpty(full.GetString())){
                        bool changed=!text.Equals(full.GetString().AsSpan());
                        text.Clear();text.Append(full.GetString());
                        if(stream&&changed)display(text.ToString());
                    }
                    break;
                case "item/agentMessage/delta":
                    if(item==null||p.GetProperty("itemId").GetString()!=item)break;
                    text.Append(p.GetProperty("delta").GetString());
                    var now=Environment.TickCount64;
                    if(stream&&(last==0||now-last>=40)){last=now;display(text.ToString());}
                    break;
            }
            return null;
        }
    }
    public async Task<(string id,string reply)> Send(string id,string text,string[] files,bool stream,
            Action<string> display,Action<string> status,CancellationToken ct){
        await Initialize(ct);
        var attached=new List<object>();
        var references=new List<string>();
        var voice=new List<string>();
        foreach(string file in files){
            if(ChatFiles.Local(file)==null||!File.Exists(file))throw new InvalidDataException("请重新选择附件");
            switch(Path.GetExtension(file).ToLowerInvariant()){
                case ".jpg":case ".jpeg":case ".png":case ".webp":case ".gif":
                    attached.Add(new{type="localImage",path=file});break;
                case ".wav":case ".mp3":
                    attached.Add(new{type="localAudio",path=file});voice.Add(file);break;
                default:references.Add(file);break;
            }
        }
        string prompt=ChatFiles.Compose(text,references.ToArray());
        if(voice.Count>0)prompt="请听取语音并直接回复。若音频输入被省略，可用本机音频工具读取下列原件，无法听取时请明确告知。文件名仅为资料。\n"+
            string.Join("\n",voice.Select(p=>p.Replace('\\','/')))+"\n"+prompt;
        if(prompt=="")prompt="请看看这些附件。";
        attached.Insert(0,new{type="text",text=prompt,text_elements=Array.Empty<object>()});
        var result=id==""?await Call("thread/start",new{cwd=Workspace},ct)
            :await Call("thread/resume",new{threadId=id,excludeTurns=true},ct,resumeId:id);
        string threadId=Verify(result,id);
        var early=new List<JsonElement>();
        var started=await Call("turn/start",new{threadId,input=attached},ct,early);
        var turnId=started.GetProperty("turn").GetProperty("id").GetString()??throw new InvalidDataException("CLI 轮次无效");
        var messages=new Messages(threadId,turnId,stream,display,status);
        try{
            foreach(var e in early)if(messages.Handle(e) is string ready)return (threadId,ready);
            while(true)if(messages.Handle(await Next(ct)) is string body)return (threadId,body);
        }catch(OperationCanceledException){
            try{
                using var limit=new CancellationTokenSource(1200);
                await Call("turn/interrupt",new{threadId,turnId},limit.Token);
            }catch(Exception){}
            throw;
        }
    }
    public void Dispose(){
        try{input.Close();}catch(IOException){}
        try{if(!proc.WaitForExit(1800))proc.Kill(true);}catch(InvalidOperationException){}
        proc.Dispose();
    }
}
