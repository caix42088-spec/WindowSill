using System.Diagnostics;
using System.Text;
using System.Text.Json;
namespace WindowSill;

static class QuotaChecks {
    static void Require(bool condition,string subject){
        if(!condition)throw new Exception("Usage test failed: "+subject);
    }
    public static int Scan(){
        Directory.CreateDirectory("qa");
        string cache=Path.GetFullPath("qa/local-meter.json");
        for(int i=0;i<2;i++){
            var timer=Stopwatch.StartNew();
            var ledger=new NativeLedger(NativeLedger.DefaultHome,cache);
            Reading? r=null;
            ledger.Poll(DateTimeOffset.Now,(tag,reading)=>{if(reading!=null)r=reading;},CancellationToken.None);
            if(r==null||!r.Ready)throw new InvalidOperationException("No usage report");
            Console.WriteLine($"Native ledger index={ledger.Restored} files={ledger.FileCount} bytes={ledger.BytesRead} wall={timer.Elapsed.TotalSeconds:F3}s partial={r.Incomplete} windows={r.Windows.Length} days={r.Days.Count(d=>d.Requests>0)}");
            foreach(var date in r.Days)Console.WriteLine($"{date.Label} n={date.Requests} models={String.Join(',',date.Models.Select(m=>m.Name))} coverage={date.Coverage:P2} total={date.Tokens:n0}");
            File.WriteAllText("qa/native-usage.json",JsonSerializer.Serialize(r,new JsonSerializerOptions{WriteIndented=true}));
        }
        return 0;
    }
    public static int Run(){
        Directory.CreateDirectory("qa");
        var folder=Directory.CreateDirectory(Path.Combine("qa","usage-test-"+Guid.NewGuid().ToString("N")[..8])).FullName;
        var now=DateTimeOffset.Now;
        var stamp=now.ToUnixTimeMilliseconds();
        var source=Directory.CreateDirectory(Path.Combine(folder,"sessions",now.ToString("yyyy"),now.ToString("MM"),now.ToString("dd"))).FullName;
        string log=Path.Combine(source,"rollout-test.jsonl"),cache=Path.Combine(folder,"state.json");
        int tests=0;
        void Test(bool ok,string name){Require(ok,name);tests++;}
        void Send(object payload,string kind="event_msg",int plus=0){
            var record=JsonSerializer.Serialize(new{timestamp=now.AddMilliseconds(plus).ToString("O"),type=kind,payload});
            File.AppendAllText(log,record+"\n");
        }
        string model="gpt-6.3-astra";
        Test(Pricing.Canonical("OpenAI/GPT-6.3-Astra-2026-12-18")==model,"snapshot alias");
        Test(Pricing.Canonical("GPT-6.3")==model,"family alias");
        Test(Pricing.Canonical("gpt-6.3-other")!=model,"no fuzzy match");
        Price? shortRate=Pricing.For(model,"standard",false,false,stamp);
        Test(shortRate?.Estimate(new Units(100000,70000,0,8000,108000))==.588m,"6.3 base and cached");
        Test(Pricing.For(model,"fast",false,false,stamp)?.Estimate(new Units(100000,70000,0,8000,108000))==1.176m,"6.3 fast");
        Test(Pricing.For(model,"standard",true,false,stamp)?.Estimate(new Units(300000,230000,20000,1000,301000))==1.444m,"6.3 long with writes");
        Test(Pricing.For(model,"standard",true,true,stamp)?.Estimate(new Units(300000,230000,20000,1000,301000))==1.844m,"6.3 12h cache");
        Test(Pricing.For(model,"batch",false,false,stamp)?.Estimate(new Units(100000,70000,0,8000,108000))==.294m,"batch");
        Test(Pricing.For("unknown","standard",false,false,stamp)==null&&Pricing.For(model,"ultrafast",false,false,stamp)==null,"unknown stays unpriced");
        var records=new List<string>();Reading? reading=null;
        void Post(string e,Reading? r){records.Add(e);if(r!=null)reading=r;}
        void Run(NativeLedger ledger)=>ledger.Poll(now,Post,CancellationToken.None,true);
        Send(new {id="fixture",cwd="never-store-this-location",source="vscode"},"session_meta");
        Send(new {model,turn_id="art"},"turn_context");
        Send(new {type="thread_settings_applied",thread_settings=new{service_tier="default",model}});
        Send(new {type="agent_message",message="never-store-this-message"+new string('x',1450000)});
        var u1=new {input_tokens=100000,cached_input_tokens=70000,output_tokens=8000,reasoning_output_tokens=6500,total_tokens=108000};
        var control=new{limit_id="codex",plan_type="prolite",primary=new{used_percent=91.5,window_minutes=10080,resets_at=stamp/1000+3600},secondary=new{used_percent=21.0,window_minutes=300,resets_at=stamp/1000+1800}};
        var e1=new {type="token_count",info=new{total_token_usage=u1,last_token_usage=u1},rate_limits=control};
        Send(e1);Send(e1);
        var cold=new NativeLedger(folder,cache);Run(cold);
        Test(reading?.Today.Amount==.588m&&reading.Today.Requests==1,"repeated cumulative samples and reasoning subset");
        Test(reading!.Main?.Remaining==8.5&&reading.Low(10)&&!reading.Low(5)&&reading.Plan=="Pro 100","reported window and threshold");
        Test(!(reading with{Quota=reading.Quota! with{Captured=stamp-700000}}).Low(20),"stale snapshot");
        Test((reading with{Quota=reading.Quota! with{Windows=[new Window("周额度",1,stamp-10)]}}).Main==null,"expired window");
        Test(!File.ReadAllText(cache).Contains("never-store"),"no conversation data persisted");
        var warm=new NativeLedger(folder,cache);Run(warm);
        Test(warm.Restored&&warm.BytesRead==0&&reading.Today.Amount==.588m,"resume byte checkpoint");
        Send(new {type="task_started"},plus:1);Run(warm);
        Test(records.Contains("work"),"work");
        Send(new {type="reasoning"},"response_item",2);Run(warm);
        Test(records.Contains("think"),"reasoning");
        Send(new {type="thread_settings_applied",thread_settings=new {model,service_tier="priority"}});
        Send(new {type="token_count",info=new {total_token_usage=new{input_tokens=372000,cached_input_tokens=270000,output_tokens=9000,total_tokens=381000}}});
        Send(new {type="task_complete"},plus:3);Run(warm);
        Test(records.Contains("done")&&reading!.Today.Amount==.588m+2*(.576m+.080m+.040m),"exactly 272000 and priority");
        Test(reading!.Today.Models.Single().LongCalls==0&&reading.Today.Models.Single().FastCalls==1,"short threshold");
        Send(new {type="thread_settings_applied",thread_settings=new {model,service_tier="default"}});
        Send(new {type="token_count",info=new {total_token_usage=new{input_tokens=644001,cached_input_tokens=540000,output_tokens=10000,total_tokens=654001}}});
        Run(warm);
        Test(reading.Today.Amount==.588m+1.392m+.032016m+.216m+.060m&&reading.Today.Models.Single().LongCalls==1,"272001 uses long rate on entire request");
        decimal before=reading.Today.Amount!.Value;
        string last=JsonSerializer.Serialize(new{timestamp=now.ToString("O"),type="event_msg",payload=new{type="token_count",info=new{total_token_usage=new{input_tokens=1000,cached_input_tokens=100,output_tokens=100,total_tokens=1100}}}});
        File.AppendAllText(log,last[..44]);Run(warm);Test(reading.Today.Requests==3,"unfinished row");
        File.AppendAllText(log,last[44..]+"\n");Run(warm);
        Test(reading.Today.Requests==4&&reading.Today.Amount==before+.01124m,"counter restart and split row");
        Send(new {model="another-model"},"turn_context");
        Send(new {type="token_count",info=new{total_token_usage=new{input_tokens=3000,cached_input_tokens=100,output_tokens=100,total_tokens=3100}}});
        Run(warm);Test(reading.Today.Coverage<1&&reading.Today.Money.EndsWith('*'),"unpriced minority");
        string copy=Path.Combine(source,"rollout-copy.jsonl");
        File.Copy(log,copy);Run(warm);Test(reading.Today.Requests==5,"duplicate session");
        string continuation=Path.Combine(source,"rollout-continuation.jsonl");
        var begin=JsonSerializer.Serialize(new{timestamp=now.ToString("O"),type="session_meta",payload=new{id="fixture"}});
        var continuationRow=JsonSerializer.Serialize(new{timestamp=now.AddMilliseconds(20).ToString("O"),type="event_msg",payload=e1});
        File.WriteAllText(continuation,begin+"\n"+JsonSerializer.Serialize(new{timestamp=now.ToString("O"),type="turn_context",payload=new{model}})+"\n"+continuationRow+"\n");
        Run(warm);Test(reading.Today.Requests==6&&reading.Today.Tokens==765101,"disjoint rollouts with the same session ID");
        var letters=Path.Combine(folder,"events.jsonl");
        string Letter(string id,long t)=>JsonSerializer.Serialize(new{at=t/1000.0,batch_id=id,kind="messages",@event="update"})+"\n";
        File.WriteAllText(letters,Letter("prior",stamp));
        var reader=new LetterReader(letters);
        Test(!reader.Poll(stamp),"ignore old notifications");
        File.AppendAllText(letters,Letter("batchA",stamp));Test(reader.Poll(stamp),"one new notification");
        File.AppendAllText(letters,Letter("batchA",stamp)+Letter("prior",stamp-100000));Test(!reader.Poll(stamp),"notification deduplication");
        string result=JsonSerializer.Serialize(new{tests,success=true,fixtureOnly=true,model});
        Console.WriteLine(result);File.WriteAllText("qa/usage-tests.json",result);return 0;
    }
}
