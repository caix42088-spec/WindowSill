using System.Text.Json.Serialization;
using System.Globalization;
using System.Text.RegularExpressions;
namespace WindowSill;

// Local USD equivalent of text API usage, separate from the subscription's reported limits.
// Rate snapshot 2026-12-20. See https://developers.openai.com/api/docs/pricing/
// Model and tier decisions are made per request, BEFORE we group a day's activity.
readonly record struct Units(long Input,long Cached,long Written,long Output,long Total){
    public static Units operator -(Units a,Units b)=>new(a.Input-b.Input,a.Cached-b.Cached,a.Written-b.Written,a.Output-b.Output,a.Total-b.Total);
    public static Units operator +(Units a,Units b)=>new(a.Input+b.Input,a.Cached+b.Cached,a.Written+b.Written,a.Output+b.Output,a.Total+b.Total);
    [JsonIgnore] public bool Valid=>Input>=0&&Cached>=0&&Written>=0&&Output>=0&&Total>0&&Cached+Written<=Input&&Input+Output==Total;
    [JsonIgnore] public long Plain=>Input-Cached-Written;
}
readonly record struct Price(decimal Read,decimal Hit,decimal Write,decimal Out){
    public decimal Estimate(Units u)=>(u.Plain*Read+u.Cached*Hit+u.Written*Write+u.Output*Out)/1000000m;
}
static partial class Pricing {
    [GeneratedRegex(@"-\d{4}-\d{2}-\d{2}$|-\d{8}$",RegexOptions.CultureInvariant)]
    private static partial Regex DateSuffix();
    public static string Canonical(string raw){
        string n=raw.Trim().ToLowerInvariant().Replace('_','-').Replace(' ','-').Replace('‑','-').Replace('–','-');
        n=n.Substring(n.LastIndexOf('/')+1);
        n=DateSuffix().Replace(n,"");
        if(n.EndsWith("-fast",StringComparison.Ordinal))n=n[..^5];
        return n switch{
            "gpt-6.3" or "gpt-6-3-astra" or "gpt6.3-astra" or "6.3-astra" or "gpt-6.3-astra-latest"=>"gpt-6.3-astra",
            "gpt-6.2" or "gpt-6-2-astra" or "gpt6.2-astra"=>"gpt-6.2-astra",
            ""=>"unknown",
            _=>n.Length<80&&n.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '.')?n:"unknown"
        };
    }
    public static string Speed(string raw)=>raw.ToLowerInvariant() switch{
        "priority" or "fast"=>"fast","ultrafast" or "ultra_fast" or "ultra-fast"=>"ultrafast",
        "flex" or "batch"=>"batch","" or "default" or "standard" or "auto" or "normal"=>"standard",_=>"other"};
    public static string Label(string model){
        string name=model.StartsWith("gpt-")?model[4..]:model;
        return model=="unknown"?"其他模型":CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('-',' '));
    }
    static readonly Dictionary<string,Price> baseRates=new(){
        ["gpt-6.3-astra"]=new(8,.40m,10,40),
        ["gpt-6.2-astra"]=new(8,.40m,10,40),
        ["gpt-6.2-sol"]=new(2,.10m,2.5m,10),
        ["gpt-6.1-sol"]=new(2,.10m,2.5m,10),
        ["gpt-6.1-terra"]=new(1,.05m,1.25m,5),
        ["gpt-6-astra"]=new(10,1,12.5m,50),
        ["gpt-6-sol"]=new(2,.2m,2.5m,10),
        ["gpt-6-luna"]=new(.10m,.01m,.125m,.50m),
        ["gpt-5.6-sol"]=new(5,.50m,6.25m,30),
        ["gpt-5.6-terra"]=new(2,.20m,2.5m,12),
        ["gpt-5.6-luna"]=new(.20m,.02m,.25m,1.2m)
    };
    public static Price? For(string model,string speed,bool extended,bool retention12,long at){
        if(!baseRates.TryGetValue(model,out Price basic))return null;
        var mult=speed switch{
            "standard"=>1m,"fast"=>2m,"batch"=>.5m,
            "ultrafast" when model is "gpt-6.2-astra" or "gpt-6.2-sol"=>at<new DateTimeOffset(2027,3,1,8,0,0,TimeSpan.Zero).ToUnixTimeMilliseconds()?3m:6m,
            "ultrafast" when model is "gpt-6.1-sol" or "gpt-6-astra"=>6m,
            _=>0m
        };
        if(mult==0)return null;
        decimal input=mult*(extended?2:1);
        return new(basic.Read*input,basic.Hit*input,basic.Write*input*(retention12?2:1),basic.Out*mult*(extended?1.5m:1m));
    }
    public static string Dollar(decimal? usd,bool partial=false){
        if(usd==null)return "待定价";
        var label=usd>0&&usd<.005m?"<$0.01":"$"+usd.Value.ToString("0.00",CultureInfo.InvariantCulture);
        return partial?label+"*":label;
    }
    public static string Pretty(long value)=>value>=100000000?$"{value/1e8:0.##} 亿":value>=10000?$"{value/1e4:0.##} 万":value.ToString("N0");
}
sealed class Bucket{
    public int Date {get;set;}
    public string Model {get;set;}="unknown";
    public string Tier {get;set;}="standard";
    public bool Long {get;set;}
    public bool ExtendedWrite {get;set;}
    public long Last {get;set;}
    public int Requests {get;set;}
    public Units Counts {get;set;}
    // Numeric evidence only. A single thread can be split across multiple rollouts.
    public List<long[]> Marks {get;set;}=[];
    [JsonIgnore] public Price? Rates=>Pricing.For(Model,Tier,Long,ExtendedWrite,Last);
    [JsonIgnore] public decimal? Cost=>Rates?.Estimate(Counts);
}
record ModelDay(string Model,Units Counts,decimal? Amount,long Covered,int Requests,int LongCalls,int FastCalls){
    public string Name=>Pricing.Label(Model);
    public string Money=>Pricing.Dollar(Amount,Covered<Counts.Total);
}
record LedgerDay(int Date,Units Counts,decimal? Amount,long Covered,int Requests,ModelDay[] Models){
    public long Tokens=>Counts.Total;
    public double Coverage=>Tokens>0?Covered/(double)Tokens:0;
    public string Money=>Requests==0?"—":Pricing.Dollar(Amount,Covered<Tokens);
    public string Total=>Pricing.Pretty(Tokens);
    public string Label=>$"{Date/100%100:D2}.{Date%100:D2}";
    public static LedgerDay Sum(int key,IEnumerable<Bucket> groups){
        var models=new List<ModelDay>();
        foreach(var model in groups.GroupBy(b=>b.Model)){
            Units units=default;decimal usd=0;long covered=0;int n=0,extended=0,fast=0;
            foreach(var b in model){
                units+=b.Counts;n+=b.Requests;
                if(b.Long)extended+=b.Requests;
                if(b.Tier is "fast" or "ultrafast")fast+=b.Requests;
                if(b.Cost is decimal price){usd+=price;covered+=b.Counts.Total;}
            }
            models.Add(new(model.Key,units,covered==0?null:usd,covered,n,extended,fast));
        }
        long priced=models.Sum(m=>m.Covered);
        return new(key,models.Aggregate(default(Units),(a,b)=>a+b.Counts),priced==0?null:models.Sum(m=>m.Amount??0),
            priced,models.Sum(m=>m.Requests),models.OrderByDescending(m=>m.Counts.Total).ToArray());
    }
}
record Window(string Label,double Remaining,long? ResetsAt);
record LimitState(string Plan, Window[] Windows,long Captured);
record Reading(LedgerDay[] Days,LimitState? Quota,bool Ready,int MissingFiles,int MissingRows,long Updated){
    public LedgerDay Today=>Days[0];
    public string Plan=>Quota?.Plan??"Codex";
    public Window[] Windows=>Quota?.Windows??Array.Empty<Window>();
    public Window? Main=>Windows.FirstOrDefault(w=>w.ResetsAt==null||w.ResetsAt>DateTimeOffset.Now.ToUnixTimeMilliseconds());
    public bool Stale=>Quota==null||Math.Abs(DateTimeOffset.Now.ToUnixTimeMilliseconds()-Quota.Captured)>10*60*1000;
    public bool Low(int threshold)=>Main is Window w&&!Stale&&w.Remaining<=threshold;
    public bool Incomplete=>MissingFiles>0||MissingRows>0;
    public string Reset=>Main?.ResetsAt is long stamp?$"{DateTimeOffset.FromUnixTimeMilliseconds(stamp).ToLocalTime():MM.dd HH:mm} 重置":"等待重置时间";
    public string Total=>Ready?Today.Total:"汇总中";
    public string Money=>Ready?Today.Money:"…";
}
