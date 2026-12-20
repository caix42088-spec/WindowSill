namespace WindowSill;

// Read one bounded numeric frame. Never hold the file while SV is writing it.
readonly record struct ScoreLip(int Tick,int State,float Open,float Form,int Track,bool Mapped) {
    internal static string PathFor(string ext)=>Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowSill","sv-lips."+ext);
    internal static bool Decode(string frame,out ScoreLip lip) {
        lip=default;
        var fields=frame.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(fields.Length!=7||fields[0]!="S1")return false;
        Span<int> v=stackalloc int[6];
        for(int i=0;i<6;i++)if(!int.TryParse(fields[i+1],out v[i]))return false;
        if(v[0]<0||v[1] is <0 or >2||v[2] is <0 or >1000||v[3] is < -1000 or >1000||
            v[4] is <0 or >65535||v[5] is <0 or >1)return false;
        lip=new(v[0],v[1],v[2]/1000f,v[3]/1000f,v[4],v[5]==1);
        return true;
    }
}

sealed class ScoreReader {
    readonly string path;
    readonly FileInfo file;
    long next,changed=-10000,stamp;
    ScoreLip last;
    public ScoreReader(string? source=null) {
        path=source??ScoreLip.PathFor("frame");file=new FileInfo(path);
    }
    public bool Read(long now,out ScoreLip value) {
        if(now>=next) {
            next=now+12;
            try {
                file.Refresh();
                if(!file.Exists){next=now+240;changed=-10000;}
                else if(file.Length is >0 and <96 && file.LastWriteTimeUtc.Ticks!=stamp &&
                    Math.Abs((DateTime.UtcNow-file.LastWriteTimeUtc).TotalMilliseconds)<450) {
                    using var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                    Span<byte> buf=stackalloc byte[96];
                    int size=f.Read(buf);
                    if(size>0&&buf[size-1]==10&&ScoreLip.Decode(System.Text.Encoding.ASCII.GetString(buf[..size]),out var lip)) {
                        stamp=file.LastWriteTimeUtc.Ticks;last=lip;changed=now;
                    }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){next=now+500;}
        }
        value=last;
        return now-changed<(last.State==1?200:450);
    }
}
