using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
namespace WindowSill;

static class Fields {
    public static JsonElement Field(this JsonElement e,string k)=>e.ValueKind is JsonValueKind.Object&&e.TryGetProperty(k,out var field)?field:default;
    public static string? TextOf(this JsonElement e,string k)=>e.Field(k) is JsonElement {ValueKind:JsonValueKind.String} v?v.GetString():null;
    public static long Number(this JsonElement e,string k,long def=0)=>e.Field(k) is JsonElement {ValueKind:JsonValueKind.Number} v&&v.TryGetInt64(out var n)?n:def;
    public static long Millis(this JsonElement e,string k){
        JsonElement t=e.Field(k);
        if(t.ValueKind==JsonValueKind.String&&t.TryGetDateTimeOffset(out var date))return date.ToUnixTimeMilliseconds();
        if(t.ValueKind==JsonValueKind.Number&&t.TryGetDouble(out var x)&&x>0&&x<32503680000000)return (long)(x>1e12?x:x*1000);
        return 0;
    }
    public static int DateCode(DateTime local)=>local.Year*10000+local.Month*100+local.Day;
    public static long Midnight(DateTime today)=>new DateTimeOffset(today.Date).ToUnixTimeMilliseconds();
    public static string PrivateKey(string key)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..28];
}
sealed class LogMeta {
    public string Key{get;set;}="";
    public long Offset{get;set;}
    public long Size{get;set;}
    public long Stamp{get;set;}
    public Units Last{get;set;}
    public string Model{get;set;}="unknown";
    public string Tier{get;set;}="standard";
    public bool Write12{get;set;}
    public long ForkTime{get;set;}
    public bool Subtask{get;set;}
    public long LastEvent{get;set;}
    public LimitState? Limits{get;set;}
    public List<Bucket> Groups{get;set;}=[];
    public int Invalid{get;set;}
    public bool Busy{get;set;}
    public long StateAt{get;set;}
    [JsonIgnore] public string Signal="";
    [JsonIgnore] public long SignalTime;
    [JsonIgnore] public long QuestionTime;
    // Stop at the tool name. Never parse the question body, choices or user response.
    static bool IsQuestionTool(ReadOnlySpan<byte> line){
        var reader=new Utf8JsonReader(line,false,default);
        bool call=false;
        while(reader.Read()){
            if(reader.TokenType!=JsonTokenType.PropertyName||reader.CurrentDepth!=2)continue;
            if(reader.ValueTextEquals("arguments"u8)||reader.ValueTextEquals("input"u8))break;
            if(reader.ValueTextEquals("type"u8)){
                if(!reader.Read()||reader.TokenType!=JsonTokenType.String)return false;
                call=reader.ValueTextEquals("function_call"u8)||reader.ValueTextEquals("custom_tool_call"u8);
                if(!call)return false;
            }else if(call&&reader.ValueTextEquals("name"u8)){
                return reader.Read()&&reader.TokenType==JsonTokenType.String&&
                    reader.GetString() is "request_user_input" or "request_user_input_async" or "functions.request_user_input_async";
            }
        }
        return false;
    }
    [JsonIgnore] public bool Changed;
    public static Units ParseUnits(JsonElement obj){
        if(obj.ValueKind!=JsonValueKind.Object)return default;
        long input=obj.Number("input_tokens"),cached=obj.Number("cached_input_tokens",obj.Field("input_tokens_details").Number("cached_tokens"));
        long write=obj.Number("cache_write_input_tokens",obj.Field("input_tokens_details").Number("cache_write_tokens"));
        long output=obj.Number("output_tokens"),total=obj.Number("total_tokens",input+output);
        // Reasoning is normally a subset of output tokens. Never charge it twice.
        if(total>input+output && obj.Number("reasoning_output_tokens")==total-input-output)output=total-input;
        return new(input,cached,write,output,total);
    }
    public void Count(JsonElement info,long at,long cutoff){
        if(info.ValueKind!=JsonValueKind.Object)return;
        Units total=ParseUnits(info.Field("total_token_usage"));
        Units last=ParseUnits(info.Field("last_token_usage"));
        Units amount;
        if(total.Total>0){
            if(total.Total==Last.Total)return;
            bool baseline=Last.Total==0||total.Total<Last.Total;
            amount=baseline?total:total-Last;
            Last=total;
            // A resumed/forked rollout may start with the parent's cumulative totals.
            if(last.Valid&&(baseline||!amount.Valid||last.Total==amount.Total))amount=last;
        }else{
            if(at<=LastEvent||!last.Valid)return;
            amount=last;Last+=last;
        }
        LastEvent=at;
        if(at<cutoff||at<ForkTime-1000)return;
        if(!amount.Valid){Invalid++;Changed=true;return;}
        string raw=info.TextOf("model")??Model;
        string model=Pricing.Canonical(raw);
        string speed=Pricing.Speed(info.TextOf("service_tier")??(raw.EndsWith("-fast",StringComparison.OrdinalIgnoreCase)?"fast":Tier));
        bool extended=amount.Input>272000;
        string? cache=info.TextOf("prompt_cache_retention");
        bool write12=amount.Written!=0&&(cache!=null?cache=="12h":Write12);
        int day=Fields.DateCode(DateTimeOffset.FromUnixTimeMilliseconds(at).LocalDateTime);
        var g=Groups.LastOrDefault(z=>z.Model==model&&z.Tier==speed&&z.Long==extended&&z.ExtendedWrite==write12&&z.Date==day);
        if(g==null){
            g=new Bucket{Date=day,Model=model,Tier=speed,Long=extended,ExtendedWrite=write12};
            Groups.Add(g);
        }
        g.Counts+=amount;g.Last=at;g.Requests++;
        g.Marks.Add([at,Last.Total,amount.Input,amount.Cached,amount.Written,amount.Output,amount.Total]);
        Changed=true;
    }
    public static LimitState? ParseLimits(JsonElement rate,long at){
        if(rate.ValueKind!=JsonValueKind.Object)return null;
        string id=rate.TextOf("limit_id")??"codex";
        if(id!=""&&!id.Equals("codex",StringComparison.OrdinalIgnoreCase)&&!id.Equals("chatgpt",StringComparison.OrdinalIgnoreCase))return null;
        var list=new List<Window>();
        foreach(string item in new[]{"primary","secondary"}){
            var range=rate.Field(item);
            var used=range.Field("used_percent");
            if(used.ValueKind!=JsonValueKind.Number||!used.TryGetDouble(out double pct)||!double.IsFinite(pct)||pct<0||pct>100)continue;
            long duration=range.Number("window_minutes");
            long reset=range.Millis("resets_at");
            var label=duration switch{10080=>"周额度",1440=>"日额度",300=>"5 小时",>=40000=>"月额度",>=60=>$"{duration/60} 小时",>0=>$"{duration} 分钟",_=>"可用额度"};
            list.Add(new Window(label,100-pct,reset>0?reset:null));
        }
        if(list.Count==0)return null;
        var plan=rate.TextOf("plan_type")?.ToLowerInvariant() switch{
            "prolite" or "pro_lite" or "pro_100" or "pro100"=>"Pro 100",
            "pro" or "pro_200" or "pro200"=>"Pro 200",
            "pro_500" or "pro500" or "pro_max"=>"Pro 500",
            "plus"=>"Plus","free"=>"Free","team" or "business"=>"Business",
            "edu"=>"Edu","enterprise"=>"Enterprise",_=>"Codex"};
        return new(plan,list.OrderBy(w=>w.Remaining).ToArray(),at);
    }
    void Settings(JsonElement setting){
        var tag=setting.TextOf("model");
        if(tag!=null){
            string k=Pricing.Canonical(tag);
            if(Model!=k){Tier="standard";Write12=false;}
            Model=k;
            if(tag.EndsWith("-fast",StringComparison.OrdinalIgnoreCase))Tier="fast";
        }
        if(setting.TextOf("service_tier") is string tier)Tier=Pricing.Speed(tier);
        if(setting.TextOf("prompt_cache_retention") is string cache)Write12=cache=="12h";
    }
    void Activity(string action,long stamp){
        if(Subtask||stamp<SignalTime)return;
        StateAt=stamp;Busy=action is "think" or "work";
        Signal=action;SignalTime=stamp;
    }
    public void Parse(ReadOnlyMemory<byte> memory,long cutoff,long recent){
        ReadOnlySpan<byte> line=memory.Span;
        if(line.Length<16)return;
        if(line.StartsWith("\uFEFF"u8)){line=line[3..];memory=memory[3..];}
        ReadOnlySpan<byte> head=line[..Math.Min(240,line.Length)];
        bool msg=head.IndexOf("\"event_msg\""u8)>=0;
        bool ctx=head.IndexOf("\"turn_context\""u8)>=0||head.IndexOf("\"session_meta\""u8)>=0;
        bool data=msg&&(head.IndexOf("\"token_count\""u8)>=0||head.IndexOf("\"thread_settings_applied\""u8)>=0||head.IndexOf("\"model_reroute\""u8)>=0);
        // Ignore message text and tool arguments. Read the first timestamp/type fields only for work signals.
        if(!data&&!ctx){
            if(!msg&&head.IndexOf("\"response_item\""u8)<0)return;
            string? tag=head.IndexOf("\"task_started\""u8)>=0?"work":head.IndexOf("\"task_complete\""u8)>=0?"done":
                head.IndexOf("\"task_failed\""u8)>=0||head.IndexOf("\"turn_aborted\""u8)>=0?"idle":
                head.IndexOf("\"function_call_output\""u8)>=0||head.IndexOf("\"custom_tool_call_output\""u8)>=0||head.IndexOf("\"reasoning\""u8)>=0||head.IndexOf("\"agent_reasoning\""u8)>=0?"think":
                head.IndexOf("\"function_call\""u8)>=0||head.IndexOf("\"custom_tool_call\""u8)>=0||head.IndexOf("\"agent_message\""u8)>=0?"work":null;
            if(tag==null||Subtask)return;
            try{
                var rd=new Utf8JsonReader(head,false,default);
                while(rd.Read()){
                    if(rd.TokenType!=JsonTokenType.PropertyName)continue;
                    if(rd.ValueTextEquals("payload"u8))break;
                    if(!rd.ValueTextEquals("timestamp"u8)||!rd.Read()||rd.TokenType!=JsonTokenType.String)continue;
                    if(rd.TryGetDateTimeOffset(out var tm)&&tm.ToUnixTimeMilliseconds()>=recent){
                        var at=tm.ToUnixTimeMilliseconds();
                        Activity(tag,at);
                        if(tag=="work"&&head.IndexOf("request_user_input"u8)>=0&&IsQuestionTool(head))QuestionTime=at;
                    }
                    break;
                }
            }catch(JsonException){}
            return;
        }
        try{
            using var doc=JsonDocument.Parse(memory);
            var row=doc.RootElement;var type=row.TextOf("type");var e=row.Field("payload");
            if(type=="session_meta"){
                string? id=e.TextOf("id")??e.TextOf("session_id");
                if(!string.IsNullOrWhiteSpace(id))Key=Fields.PrivateKey(id);
                Subtask=e.Field("source").Field("subagent").ValueKind==JsonValueKind.Object||e.TextOf("agent_role")!=null||e.TextOf("parent_thread_id")!=null;
                if(e.TextOf("forked_from_id") is string)ForkTime=e.Millis("timestamp");
                Settings(e);return;
            }
            if(type=="turn_context"){Settings(e);return;}
            if(type!="event_msg")return;
            switch(e.TextOf("type")){
                case "thread_settings_applied":Settings(e.Field("thread_settings"));break;
                case "model_reroute":if(e.TextOf("to_model") is string to)Model=Pricing.Canonical(to);break;
                case "token_count":
                    long stamp=row.Millis("timestamp");if(stamp<=0)return;
                    if(stamp>=cutoff&&stamp>=(Limits?.Captured??0)&&ParseLimits(e.Field("rate_limits"),stamp) is LimitState latest){
                        Limits=latest;Changed=true;
                    }
                    Count(e.Field("info"),stamp,cutoff);
                    break;
            }
        }catch(JsonException){if(data)Invalid++;}
    }
}
