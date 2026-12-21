using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace WindowSill;

interface IWindowChat {
    bool Bound {get;}
    string[] LoadPending();
    void SavePending(IEnumerable<string> turns);
    Task Check();
    Task<string> Send(string message,Action submitting);
    Task<ChatBridge.Reply> Read(string turn);
}

// The only persisted routing information is the local thread chosen at setup.
// A process restart may change the pipe name. Do not trust a name alone.
sealed class ChatBridge : IWindowChat {
    static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowSill");
    static string Binding=>Path.Combine(Folder,"chat-thread.txt");
    readonly string thread;
    string? lastPipe;
    string PendingPath=>Path.Combine(Folder,"waiting-"+thread+".txt");
    readonly bool requireLoaded;
    public ChatBridge(string? id=null,bool requireLoaded=false){
        this.requireLoaded=requireLoaded;
        if(id==null){
            try{id=File.ReadAllText(Binding).Trim();}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException){id="";}
        }
        thread=Guid.TryParseExact(id,"D",out var guid)
            ?guid.ToString("D"):"";
    }
    public string ThreadId=>thread;
    public void SaveBinding(){
        if(!Bound)throw new InvalidOperationException();
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Binding+".tmp",thread);
        File.Move(Binding+".tmp",Binding,true);
    }
    public bool Bound=>thread.Length>0;
    public string[] LoadPending()=>Bound&&File.Exists(PendingPath)?File.ReadAllLines(PendingPath)
        .Where(line=>Guid.TryParse(line,out _)).Select(line=>Guid.Parse(line).ToString()).Distinct().ToArray():[];
    public void SavePending(IEnumerable<string> turns){
        if(!Bound)return;
        Directory.CreateDirectory(Folder);
        File.WriteAllLines(PendingPath+".tmp",turns);
        File.Move(PendingPath+".tmp",PendingPath,true);
    }
    public static async Task<int> Bind(){
        var client=new ChatBridge(Environment.GetEnvironmentVariable("CODEX_THREAD_ID")??"");
        if(!client.Bound)throw new InvalidOperationException("请在目标 Codex 对话中绑定。");
        await client.Check();
        client.SaveBinding();
        Console.WriteLine("Bound to this Codex conversation.");
        return 0;
    }
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(SafePipeHandle h,out uint id);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackageFamilyName(IntPtr process,ref uint size,StringBuilder family);
    static bool ValidHost(NamedPipeClientStream pipe){
        if(!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out uint pid))return false;
        using var host=Process.GetProcessById((int)pid);
        uint size=256;
        var family=new StringBuilder((int)size);
        return GetPackageFamilyName(host.Handle,ref size,family)==0 &&
            family.ToString()=="OpenAI.Codex_2p2nqsd0c76g0" && host.ProcessName is "ChatGPT" or "Codex";
    }
    static async Task<JsonElement> Rpc(NamedPipeClientStream pipe,int id,string method,object args,CancellationToken token){
        var body=JsonSerializer.SerializeToUtf8Bytes(new {jsonrpc="2.0",id,method,@params=args});
        var prefix=new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix,body.Length);
        await pipe.WriteAsync(prefix,token);
        await pipe.WriteAsync(body,token);
        await pipe.ReadExactlyAsync(prefix,token);
        int length=BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if(length is <=0 or >8388608)throw new IOException();
        var data=new byte[length];
        await pipe.ReadExactlyAsync(data,token);
        using var doc=JsonDocument.Parse(data);
        var root=doc.RootElement;
        if(root.GetProperty("id").GetInt32()!=id||!root.TryGetProperty("result",out var result))throw new IOException();
        return result.Clone();
    }
    async Task<JsonElement> Call(string tool,object arguments,Action? submitting=null){
        var call=Guid.NewGuid().ToString("N");
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(submitting==null?12:40));
        var token=timeout.Token;
        string? hint=Environment.GetEnvironmentVariable("CODEX_APP_TOOLS_PIPE_PATH");
        var candidates=new[]{lastPipe,hint}.Concat(Directory.GetFiles(@"\\.\pipe\","codex-app-tools-*")).Distinct();
        foreach(var path in candidates){
            if(path==null||!path.StartsWith(@"\\.\pipe\codex-app-tools-",StringComparison.Ordinal))continue;
            using var pipe=new NamedPipeClientStream(".",Path.GetFileName(path),PipeDirection.InOut,
                PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            bool sent=false;
            try{
                await pipe.ConnectAsync(900,token);
                if(!ValidHost(pipe))continue;
                var list=await Rpc(pipe,1,"tools/list",new {threadStartKind="all"},token);
                if(!list.GetProperty("tools").EnumerateArray().Any(t=>t.GetProperty("name").GetString()==tool&&
                    t.GetProperty("namespace").GetString()=="codex_app"))continue;
                // Validate the exact target on this connection before any write action.
                async Task<JsonElement> Invoke(int n,string action,object values){
                    var response=await Rpc(pipe,n,"tools/call",new {
                        arguments=values,callerSource="codex",callId=$"shian-window-{call}-{n}",
                        @namespace="codex_app",threadId=thread,tool=action,turnId="shian-window-"+call
                    },token);
                    if(!response.GetProperty("success").GetBoolean())throw new IOException();
                    using var payload=JsonDocument.Parse(response.GetProperty("contentItems")[0].GetProperty("text").GetString()!);
                    return payload.RootElement.Clone();
                }
                var read=await Invoke(2,"read_thread",submitting==null?arguments:new {threadId=thread,hostId="local",includeTurns=false});
                var info=read.GetProperty("thread");
                if(info.GetProperty("id").GetString()!=thread||info.GetProperty("hostId").GetString()!="local"||
                    info.GetProperty("kind").GetString()!="codex")continue;
                if(requireLoaded&&submitting!=null&&!Loaded(info,thread))continue;
                lastPipe=path;
                if(submitting==null)return read;
                sent=true;
                submitting();
                return await Invoke(3,tool,arguments);
            }catch(Exception) when(!sent&&!token.IsCancellationRequested){continue;}
        }
        throw new IOException("找不到绑定的 Codex 对话");
    }
    internal static bool Loaded(JsonElement info,string id)=>
        info.TryGetProperty("id",out var tid)&&tid.GetString()==id&&
        info.TryGetProperty("status",out var status)&&status.ValueKind==JsonValueKind.Object&&
        status.TryGetProperty("type",out var type)&&type.GetString() is "active" or "idle";
    public async Task Check()=>await Call("read_thread",new {threadId=thread,hostId="local",includeTurns=false});
    public async Task<string> Send(string message,Action submitting){
        var receipt=await Call("send_message_to_thread",new {threadId=thread,hostId="local",
            prompt="【窗沿聊天 · 本人输入】请直接在当前对话答复，不转发到 QQ。\n"+message},submitting);
        if(receipt.GetProperty("threadId").GetString()!=thread||
            !Guid.TryParse(receipt.GetProperty("turnId").GetString(),out var turn))throw new IOException();
        return turn.ToString();
    }
    public record Reply(bool Finished,string? Text,string Status,string? Progress=null,string? Partial=null,string? Prompt=null);
    internal static Reply? Match(JsonElement page,string wanted){
        foreach(var turn in page.GetProperty("turns").EnumerateArray()){
            if(turn.GetProperty("id").GetString()!=wanted)continue;
            var status=turn.GetProperty("status").GetString();
            if(status is "interrupted" or "failed" or "cancelled")return new(true,null,"这次回复中断了，请在 Codex 查看");
            if(status!="completed"){
                foreach(var item in turn.GetProperty("items").EnumerateArray().Reverse()){
                    if(item.TextOf("type") is not ("requestUserInput" or "userInputRequest" or "toolCall" or "dynamicToolCall" or "function_call"))continue;
                    if(item.TextOf("type") is not ("requestUserInput" or "userInputRequest") &&
                       (item.TextOf("tool")??item.TextOf("name"))!="request_user_input")continue;
                    if(item.TextOf("status") is "inProgress" or "pending" or "waiting" or "waitingForUserInput")
                        return new(false,null,"等待你在 Codex 回答","请在原对话中回答提问",Prompt:item.TextOf("id")??wanted);
                }
                foreach(var item in turn.GetProperty("items").EnumerateArray().Reverse()){
                    if(item.GetProperty("type").GetString()=="agentMessage"&&item.TryGetProperty("phase",out var tag)&&
                       item.TryGetProperty("text",out var update)&&!string.IsNullOrWhiteSpace(update.GetString()))
                        {
                        if(tag.GetString()=="final_answer")return new(false,null,"正在回复",null,update.GetString());
                        if(tag.GetString()=="commentary")return new(false,null,"正在处理",update.GetString()!.Trim());
                    }
                }
                return new(false,null,"正在处理");
            }
            foreach(var item in turn.GetProperty("items").EnumerateArray().Reverse()){
                if(item.GetProperty("type").GetString()=="agentMessage"&&item.TryGetProperty("phase",out var phase)&&
                   phase.GetString()=="final_answer"&&item.TryGetProperty("text",out var text)&&!string.IsNullOrWhiteSpace(text.GetString()))
                    return new(true,text.GetString(),"已回复");
            }
            return new(true,null,"没有收到正文，请在 Codex 查看");
        }
        return null;
    }
    public async Task<Reply> Read(string turn){
        string? cursor=null;
        for(int i=0;i<5;i++){
            var args=new Dictionary<string,object>{{"threadId",thread},{"hostId","local"},{"turnLimit",8},
                {"itemLimit",16},{"includeOutputs",false},{"maxOutputCharsPerItem",20000}};
            if(cursor!=null)args["cursor"]=cursor;
            var page=await Call("read_thread",args);
            if(Match(page,turn) is {} reply)return reply;
            if(!page.GetProperty("page").TryGetProperty("nextCursor",out var next)||(cursor=next.GetString())==null)break;
        }
        return new(false,null,"正在同步这条消息…");
    }
}
