using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WindowSill;

sealed record ChatOptions(bool External=false,bool Stream=true,string Url="https://api.openai.com/v1",
    string Model="",string Key="",string Prompt="",bool Cli=false,string CliId="",bool VoiceReply=false){
    public string CodexText(string text){
        if(!VoiceReply||External)return text;
        const string request="【窗沿语音请求】请用本机 sv2-speech-tuning 手绘语调，使用诗岸 CLAY 原生渲染简短的中文语音答复。长内容保留文字，语音说重点。仅在当前对话末尾用 ![诗岸语音](<WAV 的本机绝对路径>) 附上已验证的成品，不自动播放、不转发。无法生成时请说明并用文字回复。";
        return (text.Length==0?"请查看或听取这条消息的附件。":text)+"\n\n"+request;
    }
    static string FileName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowSill","chat-settings.dat");
    public Uri Endpoint(){
        if(!Uri.TryCreate(Url.TrimEnd('/'),UriKind.Absolute,out var u)||
           !(u.Scheme=="https"||u.Scheme=="http"&&u.IsLoopback)||
           u.UserInfo!=""||u.Query!=""||u.Fragment!=""||u.Host=="")
            throw new InvalidDataException("请填 HTTPS 地址，本机也可用 HTTP。不要附带密钥或查询参数。");
        string path=u.AbsolutePath.TrimEnd('/');
        return new UriBuilder(u){Path=path.EndsWith("/chat/completions",StringComparison.OrdinalIgnoreCase)
            ?path:(path==""?"/v1":path)+"/chat/completions"}.Uri;
    }
    public static ChatOptions Load(string? path=null){
        path??=FileName;
        if(!File.Exists(path))return new();
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        var saved=JsonSerializer.Deserialize<ChatOptions>(bytes)??throw new InvalidDataException();
        if(saved.External)saved.Endpoint();
        return saved;
    }
    public void Save(string? path=null){
        path??=FileName;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(this),null,DataProtectionScope.CurrentUser);
        File.WriteAllBytes(path+".tmp",bytes);File.Move(path+".tmp",path,true);
    }
}
sealed class ChatApi {
    static readonly HttpClient Default=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=Timeout.InfiniteTimeSpan};
    readonly HttpClient http;
    public ChatApi(HttpClient? client=null)=>http=client??Default;
    readonly Queue<(string user,string reply)> context=new();
    public static string Format(string file)=>Path.GetExtension(file).ToLowerInvariant() switch {
        ".jpg" or ".jpeg"=>"image/jpeg",".png"=>"image/png",".webp"=>"image/webp",".gif"=>"image/gif",
        ".wav"=>"wav",".mp3"=>"mp3",_=>throw new InvalidDataException("API 仅支持 PNG、JPEG、WebP、GIF、WAV、MP3")
    };
    public static void Validate(string[] files){
        long total=0;
        foreach(string file in files){
            Format(file);
            if(ChatFiles.Local(file)==null)throw new InvalidDataException("请选择本机文件");
            if((total+=new FileInfo(file).Length)>16*1024*1024)throw new InvalidDataException("请将附件总量控制在 16 MB 内");
        }
    }
    async Task<byte[]> Payload(ChatOptions cfg,string text,string[] files,CancellationToken ct){
        Validate(files);
        var messages=new List<object>();
        if(cfg.Prompt.Length>0)messages.Add(new{role="system",content=cfg.Prompt});
        foreach(var pair in context){
            messages.Add(new{role="user",content=pair.user});
            messages.Add(new{role="assistant",content=pair.reply});
        }
        var parts=new List<object>();
        if(text.Length>0)parts.Add(new{type="text",text});
        foreach(var path in files){
            string format=Format(path),data=Convert.ToBase64String(await File.ReadAllBytesAsync(path,ct));
            if(format.StartsWith("image/"))parts.Add(new{type="image_url",image_url=new{url="data:"+format+";base64,"+data}});
            else parts.Add(new{type="input_audio",input_audio=new{data,format}});
        }
        messages.Add(new{role="user",content=files.Length>0?(object)parts:text});
        return JsonSerializer.SerializeToUtf8Bytes(new{model=cfg.Model,messages,stream=cfg.Stream});
    }
    public async Task<string> Send(ChatOptions cfg,string text,string[] files,Action<string> partial,CancellationToken ct){
        using var request=new HttpRequestMessage(HttpMethod.Post,cfg.Endpoint());
        if(cfg.Key!="")request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",cfg.Key);
        request.Content=new ByteArrayContent(await Payload(cfg,text,files,ct));
        request.Content.Headers.ContentType=new MediaTypeHeaderValue("application/json");
        using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        if(!response.IsSuccessStatusCode)throw new InvalidDataException((int)response.StatusCode switch{
            401 or 403=>"API 拒绝访问，请检查密钥或权限",429=>"API 限流或额度不足",404=>"请检查 API 地址和模型",
            400 or 422 when files.Length>0=>"请求被拒，请确认模型支持这种附件",
            _=>"API 请求失败 · HTTP "+(int)response.StatusCode
        });
        using var reader=new StreamReader(await response.Content.ReadAsStreamAsync(ct),Encoding.UTF8);
        StringBuilder body=new();
        bool done=false,finished=false;
        void Parse(string data){
            if(data.Trim()=="[DONE]"){done=true;return;}
            using var doc=JsonDocument.Parse(data);
            var root=doc.RootElement;
            if(root.TryGetProperty("error",out _)||!root.TryGetProperty("choices",out var choices))
                throw new InvalidDataException("API 未返回有效回复，请检查服务配置");
            if(choices.GetArrayLength()==0)return;
            var first=choices[0];
            if(first.TryGetProperty("finish_reason",out var reason)&&reason.ValueKind==JsonValueKind.String)finished=true;
            if(first.TryGetProperty("message",out var msg)){done=true;body.Clear();}
            else if(!first.TryGetProperty("delta",out msg))return;
            if(msg.TryGetProperty("content",out var value)&&value.ValueKind==JsonValueKind.String){
                var s=value.GetString();
                if(string.IsNullOrEmpty(s))return;
                body.Append(s);
                if(cfg.Stream&&!done)partial(s);
            }
        }
        if(response.Content.Headers.ContentType?.MediaType?.Equals("text/event-stream",StringComparison.OrdinalIgnoreCase)==true){
            var data=new List<string>();
            while(!done){
                var line=await reader.ReadLineAsync(ct);
                if(string.IsNullOrEmpty(line)){
                    if(data.Count>0){Parse(string.Join("\n",data));data.Clear();}
                    if(line==null)break;
                }else if(line.StartsWith("data:",StringComparison.Ordinal))data.Add(line[5..].TrimStart());
            }
            if(!done&&!finished)throw new InvalidDataException("回复流意外断开，请重试");
        }else Parse(await reader.ReadToEndAsync(ct));
        ct.ThrowIfCancellationRequested();
        string reply=body.ToString();
        if(string.IsNullOrWhiteSpace(reply))throw new InvalidDataException("API 没有返回文字");
        context.Enqueue((text+(files.Length>0?" [附件未重传]":""),reply));
        while(context.Count>10||context.Sum(p=>p.user.Length+p.reply.Length)>32000)context.Dequeue();
        return reply;
    }
}
