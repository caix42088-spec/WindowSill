using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
namespace WindowSill;

sealed class IndexState {
    public int Schema {get;set;}=5;
    public string Zone {get;set;}=TimeZoneInfo.Local.Id;
    public string Root {get;set;}="";
    public Dictionary<string,LogMeta> Logs {get;set;}=new();
}
sealed class RolloutReader {
    // Fixed-size streaming chunks. A message or embedded PNG can be many MB, so skip its body.
    readonly byte[] input=new byte[256*1024];
    readonly MemoryStream tail=new(65536);
    public void Scan(string file,LogMeta log,long cutoff,long recent,CancellationToken stop){
        using var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,4096,FileOptions.SequentialScan);
        long end=s.Length;
        if(log.Offset>end)throw new IOException("The rollout was shortened during scan.");
        s.Position=log.Offset;
        tail.SetLength(0);bool discard=false;
        while(s.Position<end){
            stop.ThrowIfCancellationRequested();
            long start=s.Position;
            int count=s.Read(input,0,(int)Math.Min(input.Length,end-start));
            if(count<=0)break;
            int i=0;
            while(i<count){
                int n=input.AsSpan(i,count-i).IndexOf((byte)10);
                if(n<0){
                    if(!discard){
                        if(tail.Length+count-i<=1024*1024)tail.Write(input,i,count-i);
                        else{
                           if(tail.Length>0)log.Parse(tail.GetBuffer().AsMemory(0,Math.Min(320,(int)tail.Length)),cutoff,recent);
                           tail.SetLength(0);discard=true;
                        }
                    }
                    break;
                }
                if(tail.Length!=0){
                    tail.Write(input,i,n);
                    log.Parse(tail.GetBuffer().AsMemory(0,(int)tail.Length),cutoff,recent);
                    tail.SetLength(0);
                }else if(!discard)log.Parse(input.AsMemory(i,n),cutoff,recent);
                i+=n+1;log.Offset=start+i;discard=false;
            }
        }
        log.Size=end;
    }
    public LimitState? Latest(string file){
        try{
            using var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            s.Position=Math.Max(0,s.Length-input.Length);int k=s.Read(input);
            var chunk=input.AsSpan(0,k);
            for(int i=k-1;i>=1;){
                if(chunk[i]!='\n'){i--;continue;}
                int begin=chunk[..i].LastIndexOf((byte)10)+1;
                if(chunk[begin..Math.Min(i,begin+165)].IndexOf("\"token_count\""u8)>=0){
                    try{
                        using var json=JsonDocument.Parse(input.AsMemory(begin,i-begin));
                        var root=json.RootElement;
                        if(root.TextOf("type")=="event_msg"&&root.Field("payload").TextOf("type")=="token_count"&&
                           LogMeta.ParseLimits(root.Field("payload").Field("rate_limits"),root.Millis("timestamp")) is LimitState l)return l;
                    }catch(JsonException){}
                }
                i=begin-1;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
}
sealed class NativeLedger{
    readonly string home;
    readonly string? cache;
    readonly RolloutReader reader=new();
    readonly Dictionary<string,string> active=new(StringComparer.OrdinalIgnoreCase);
    IndexState state;
    public long BytesRead {get;private set;}
    public int FileCount=>active.Count;
    public bool Restored{get;private set;}
    public bool Saved{get;private set;}
    int date;
    long cutoff,nextAll,nextShort,lastSave,previousTimestamp;
    bool first=true,dirty,reportDirty=true;
    int missing;
    public static string DefaultHome=>Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    public static string AppDirectory=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowSill");
    public NativeLedger(string homePath,string? statePath=null){
        home=Path.GetFullPath(homePath);
        cache=statePath;
        string id=Fields.PrivateKey(home.ToLowerInvariant());
        state=new IndexState{Root=id};
        try{
            if(cache!=null&&File.Exists(cache)&&new FileInfo(cache).Length<16*1024*1024){
                var saved=JsonSerializer.Deserialize<IndexState>(File.ReadAllBytes(cache));
                if(saved!=null&&saved.Schema==state.Schema&&saved.Root==state.Root&&saved.Zone==state.Zone&&saved.Logs!=null&&
                   saved.Logs.Values.All(l=>l!=null&&l.Groups!=null&&l.Offset>=0&&l.Size>=l.Offset&&l.Groups.All(g=>g.Requests>0&&g.Counts.Valid&&g.Marks?.Count==g.Requests&&g.Marks.All(m=>m?.Length==7)))){
                    state=saved;Restored=true;
                }
            }
        }catch(Exception e) when(e is UnauthorizedAccessException or JsonException or IOException){}
    }
    internal void Save(bool force=false){
        if(!dirty||cache==null||(!force&&Environment.TickCount64-lastSave<12000))return;
        lastSave=Environment.TickCount64;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
            string tmp=cache+".new";
            File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(state));
            File.Move(tmp,cache,true);dirty=false;Saved=true;
        }catch(Exception e) when(e is UnauthorizedAccessException or IOException){}
    }
    static IEnumerable<FileInfo> Under(string path,bool recursive){
        if(!Directory.Exists(path))return Enumerable.Empty<FileInfo>();
        var opts=new EnumerationOptions{RecurseSubdirectories=recursive,IgnoreInaccessible=true,ReturnSpecialDirectories=false,AttributesToSkip=FileAttributes.ReparsePoint};
        return new DirectoryInfo(path).EnumerateFiles("*.jsonl",opts);
    }
    void Discover(DateTime local,bool all){
        if(all)active.Clear();
        var roots=all?new[]{Path.Combine(home,"sessions"),Path.Combine(home,"archived_sessions")}:
            Enumerable.Range(0,2).Select(i=>Path.Combine(home,"sessions",local.AddDays(-i).ToString("yyyy"),local.AddDays(-i).ToString("MM"),local.AddDays(-i).ToString("dd")));
        foreach(string root in roots){
            foreach(var f in Under(root,all)){
                if(f.LastWriteTimeUtc<local.Date.AddDays(-6).ToUniversalTime())continue;
                string key=Fields.PrivateKey(f.Name.ToLowerInvariant());
                if(!active.TryGetValue(key,out string? old)||!File.Exists(old)||f.Length>=new FileInfo(old).Length)active[key]=f.FullName;
            }
        }
        if(all){
            foreach(var key in state.Logs.Keys.Where(k=>!active.ContainsKey(k)).ToArray()){
                state.Logs.Remove(key);dirty=reportDirty=true;
            }
        }
    }
    static IEnumerable<Bucket> JoinThread(IGrouping<string,LogMeta> files){
        if(files.Count()==1)return files.First().Groups;
        // Keep disjoint continuations of a long thread. In copied segments remove only
        // identical (event timestamp, cumulative count, incremental counts) tuples.
        var seen=new HashSet<(long timestamp,long cumulative,Units counts)>();
        var all=new List<Bucket>();
        foreach(var b in files.OrderByDescending(f=>f.Size).SelectMany(f=>f.Groups)){
            Bucket fresh=new(){Date=b.Date,Model=b.Model,Tier=b.Tier,Long=b.Long,ExtendedWrite=b.ExtendedWrite};
            foreach(long[] m in b.Marks){
                Units c=new(m[2],m[3],m[4],m[5],m[6]);
                if(!seen.Add((m[0],m[1],c)))continue;
                fresh.Counts+=c;fresh.Requests++;fresh.Last=Math.Max(fresh.Last,m[0]);
            }
            if(fresh.Requests>0)all.Add(fresh);
        }
        return all;
    }
    public Reading Snapshot(DateTime local,bool ready,LimitState? quick=null){
        var logs=state.Logs.Values.ToArray();
        var buckets=logs.GroupBy(v=>v.Key).SelectMany(JoinThread).ToLookup(b=>b.Date);
        LedgerDay[] days=Enumerable.Range(0,7).Select(i=>{int k=Fields.DateCode(local.AddDays(-i));return LedgerDay.Sum(k,buckets[k]);}).ToArray();
        var quota=logs.Select(f=>f.Limits).Append(quick).OfType<LimitState>().MaxBy(x=>x.Captured);
        return new Reading(days,quota,ready,missing,logs.Sum(s=>s.Invalid),DateTimeOffset.Now.ToUnixTimeMilliseconds());
    }
    public void Poll(DateTimeOffset when,Action<string,Reading?> post,CancellationToken stop,bool force=false){
        DateTime local=when.LocalDateTime;int today=Fields.DateCode(local);
        long t=Environment.TickCount64,now=when.ToUnixTimeMilliseconds();
        if(today!=date){
            date=today;cutoff=Fields.Midnight(local.AddDays(-6));nextAll=0;reportDirty=true;
            int oldest=Fields.DateCode(local.AddDays(-6));
            foreach(var log in state.Logs.Values)if(log.Groups.RemoveAll(b=>b.Date<oldest)>0)dirty=true;
        }
        if(first||force||t>=nextAll){
            Discover(local,true);nextAll=t+55000;nextShort=t+2400;
        }else if(t>=nextShort){Discover(local,false);nextShort=t+2000;}
        if(first){
            LimitState? fresh=null;
            foreach(var f in active.Values.OrderByDescending(f=>File.GetLastWriteTimeUtc(f)).Take(5)){
                var item=reader.Latest(f);
                if(item!=null&&(fresh==null||item.Captured>fresh.Captured))fresh=item;
            }
            post("usage",Snapshot(local,false,fresh));
        }
        long signalTime=0;string signal="";
        List<string>? asks=null;
        int failed=0;
        foreach(var (key,path) in active){
            stop.ThrowIfCancellationRequested();
            try{
                var f=new FileInfo(path);
                if(!f.Exists)continue;
                long size=f.Length,write=f.LastWriteTimeUtc.Ticks;
                state.Logs.TryGetValue(key,out LogMeta? log);
                if(log==null||size<log.Size||(size==log.Size&&write!=log.Stamp)||write<log.Stamp){
                    state.Logs[key]=log=new LogMeta{Key=key};
                    reportDirty=true;
                }
                if(log.Size!=size||log.Stamp!=write){
                    long offset=log.Offset;
                    log.Signal="";log.SignalTime=0;log.Changed=false;
                    reader.Scan(path,log,cutoff,now-45000,stop);log.Stamp=write;
                    BytesRead+=Math.Max(0,log.Offset-offset);
                    dirty=true;
                    if(log.Changed)reportDirty=true;
                }
                if(log.Subtask)continue;
                if(!first&&log.QuestionTime>0&&Math.Abs(now-log.QuestionTime)<6500)
                    (asks??=[]).Add("ask:"+log.Key);
                log.QuestionTime=0;
                if(first){
                    if(log.Busy&&now-log.StateAt<45000&&log.StateAt>signalTime){signal="work";signalTime=log.StateAt;}
                }else if(log.Signal!=""&&log.SignalTime>Math.Max(previousTimestamp,signalTime)&&Math.Abs(now-log.SignalTime)<45000){
                    signal=log.Signal;signalTime=log.SignalTime;
                }
                log.Signal="";
            }catch(Exception e) when(e is UnauthorizedAccessException or IOException){failed++;}
        }
        if(signal!=""){post(signal,null);previousTimestamp=signalTime;}
        if(asks!=null)foreach(string ask in asks)post(ask,null);
        if(failed!=missing){reportDirty=true;missing=failed;}
        if(reportDirty||first||force){
            post("usage",Snapshot(local,true));reportDirty=false;
        }
        Save(first);first=false;
    }
}


sealed class LetterReader {
    readonly string path;
    readonly Dictionary<string,long> seen=new();
    long offset;
    public LetterReader(string path){this.path=path;try{offset=File.Exists(path)?new FileInfo(path).Length:0;}catch{offset=0;}}
    public bool Poll(long now){
        try{
            var info=new FileInfo(path);if(!info.Exists)return false;
            if(info.Length<offset)offset=0;
            if(info.Length<=offset)return false;
            if(info.Length-offset>256*1024)offset=info.Length-256*1024;
            using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            f.Position=offset;
            byte[] bytes=new byte[checked((int)(info.Length-offset))];
            int end=f.Read(bytes);int k=0;bool found=false;
            while(k<end){
                int n=bytes.AsSpan(k,end-k).IndexOf((byte)10);
                if(n<0)break;
                var line=bytes.AsMemory(k,n);k+=n+1;
                if(n==0)continue;
                try{
                    using var row=JsonDocument.Parse(line);
                    var data=row.RootElement;
                    if(data.TextOf("event")!="update"||data.TextOf("kind")!="messages")continue;
                    long at=data.Millis("at");
                    if(Math.Abs(now-at)>60000)continue;
                    var batch=data.TextOf("batch_id")??at.ToString();
                    foreach(var key in seen.Keys.Where(q=>now-seen[q]>60000).ToArray())seen.Remove(key);
                    if(!seen.TryAdd(batch,at))continue;
                    found=true;
                }catch(JsonException){}
            }
            offset+=k;return found;
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}
    }
}
sealed class Account:IDisposable {
    readonly CancellationTokenSource cancel=new();
    Task? worker,letters;
    public volatile bool Refresh;
    public void Start(Action<string,Reading?> post,bool tasks,bool qq){
        CancellationToken stop=cancel.Token;
        if(tasks)worker=Task.Factory.StartNew(()=>{
            Thread.CurrentThread.Priority=ThreadPriority.BelowNormal;
            var ledger=new NativeLedger(NativeLedger.DefaultHome,Path.Combine(NativeLedger.AppDirectory,"token-index.json"));
            int issues=0;
            while(!stop.IsCancellationRequested){
                try{
                    bool sync=Refresh;Refresh=false;
                    ledger.Poll(DateTimeOffset.Now,post,stop,sync);issues=0;
                }catch(OperationCanceledException){break;}
                catch(Exception){
                    if(issues++==0)post("unavailable",null);
                }
                if(stop.WaitHandle.WaitOne(issues==0?1150:7000))break;
            }
            ledger.Save(true);
        },stop,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        if(qq)letters=Task.Run(async ()=>{
            var file=Environment.GetEnvironmentVariable("WINDOWSILL_QQ_LOG")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TulpaCodexPush","events.jsonl");
            var reader=new LetterReader(file);
            try{
                while(!stop.IsCancellationRequested){
                    if(reader.Poll(DateTimeOffset.Now.ToUnixTimeMilliseconds()))post("qq",null);
                    await Task.Delay(520,stop).ConfigureAwait(false);
                }
            }catch(OperationCanceledException){}
        });
    }
    public void Dispose(){
        cancel.Cancel();
        try{worker?.Wait(1300);letters?.Wait(450);}catch(AggregateException){}
        if((worker==null||worker.IsCompleted)&&(letters==null||letters.IsCompleted))cancel.Dispose();
    }
}
