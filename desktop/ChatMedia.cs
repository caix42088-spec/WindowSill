using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
namespace WindowSill;

interface IAudition:IDisposable {
    void Play();
    double Position {get;}
    bool Playing {get;}
}

static class ChatMedia {
    public static bool Audio(string path)=>Path.GetExtension(path).ToLowerInvariant() is
        ".wav" or ".mp3" or ".flac" or ".m4a" or ".aac" or ".ogg" or ".opus" or ".wma";
    public static bool Video(string path)=>Path.GetExtension(path).ToLowerInvariant() is
        ".mp4" or ".mkv" or ".webm" or ".mov" or ".avi" or ".wmv" or ".m4v" or ".mpeg" or ".mpg";
    public static bool Media(string path)=>ChatFiles.Picture(path)||Audio(path)||Video(path);
    public const int InlineLimit=600;
    public static string Time(double seconds)=>seconds>=3600?"60:00+":$"{(int)(seconds/60)}:{(int)seconds%60:00}";
    public static float[] Levels(ReadOnlySpan<byte> bytes,int bins=64){
        var pcm=MemoryMarshal.Cast<byte,short>(bytes);
        var result=new float[bins];
        for(int i=0;i<bins;i++){
            int from=(int)((long)i*pcm.Length/bins),end=(int)((long)(i+1)*pcm.Length/bins);
            int peak=0;
            for(int j=from;j<end;j++)peak=Math.Max(peak,Math.Abs((int)pcm[j]));
            result[i]=MathF.Sqrt(peak/32768f);
        }
        return result;
    }
    public static void Draw(Graphics g,Rectangle area,float[] bars,float fraction){
        if(bars.Length==0||area.Width<1)return;
        float step=area.Width/(float)bars.Length,cy=area.Top+area.Height/2f;
        using var hot=new Pen(Color.FromArgb(175,55,90),Math.Max(1,step*.59f)){StartCap=LineCap.Round,EndCap=LineCap.Round};
        using var cool=new Pen(Color.FromArgb(214,157,174),hot.Width){StartCap=LineCap.Round,EndCap=LineCap.Round};
        g.SmoothingMode=SmoothingMode.AntiAlias;
        for(int i=0;i<bars.Length;i++){
            float x=area.Left+(i+.5f)*step,dy=Math.Max(.38f,bars[i]*(area.Height-hot.Width)*.49f);
            g.DrawLine(i<bars.Length*fraction?hot:cool,x,cy-dy,x,cy+dy);
        }
    }
    public static VoiceFile Player(byte[] wave){
        var mono=MemoryMarshal.Cast<byte,short>(wave.AsSpan(44));
        var stereo=new short[mono.Length*2];
        for(int i=0;i<mono.Length;i++)stereo[2*i]=stereo[2*i+1]=mono[i];
        return new(stereo,16000);
    }
    static readonly SemaphoreSlim workers=new(2);
    static async Task<byte[]> Decode(string path,bool sound,bool full=false){
        var exe=Path.Combine(AppContext.BaseDirectory,"tools","chat-ffmpeg.exe");
        if(!File.Exists(exe)||ChatFiles.Local(path)==null||!File.Exists(path))return [];
        var info=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string arg in new[]{"-nostdin","-v","error","-protocol_whitelist","file,pipe","-threads","2","-i",path})info.ArgumentList.Add(arg);
        string[] args=sound?["-vn","-t",full?InlineLimit.ToString():"3600","-ac","1","-ar",full?"16000":"1000","-f","s16le","pipe:1"]:
            ["-an","-frames:v","1","-vf",Video(path)?"scale=480:360:force_original_aspect_ratio=decrease,thumbnail=8":"scale=480:360:force_original_aspect_ratio=decrease","-f","image2pipe","-vcodec","png","pipe:1"];
        foreach(string arg in args)info.ArgumentList.Add(arg);
        await workers.WaitAsync();
        try{
            using var proc=Process.Start(info)??throw new IOException();
            proc.BeginErrorReadLine();
            using var limit=new CancellationTokenSource(15000);
            using var data=new MemoryStream();
            try{
                await proc.StandardOutput.BaseStream.CopyToAsync(data,limit.Token);
                await proc.WaitForExitAsync(limit.Token);
                return proc.ExitCode==0?data.ToArray():[];
            }finally{if(!proc.HasExited)proc.Kill();}
        }finally{workers.Release();}
    }
    public sealed record Preview(Bitmap? Picture,float[]? Peaks,double Seconds);
    public static async Task<Preview> Load(string file){
        if(Audio(file)){
            if(file.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)&&new FileInfo(file).Length<4_000_000){
                try{
                    using var voice=new VoiceFile(file);
                    return new(null,Levels(MemoryMarshal.AsBytes(voice.pcm.AsSpan()),46),voice.Length);
                }catch(InvalidDataException){}
            }
            var bytes=await Decode(file,true);
            if(bytes.Length==0)throw new IOException();
            return new(null,Levels(bytes,46),bytes.Length/2000d);
        }
        if(ChatFiles.Preview(file,480) is {} pic)return new(pic,null,0);
        using var data=new MemoryStream(await Decode(file,false));
        using var source=Image.FromStream(data);
        return new(new Bitmap(source),null,0);
    }
    public static async Task<VoiceFile> Listen(string path){
        if(Path.GetExtension(path).Equals(".wav",StringComparison.OrdinalIgnoreCase)&&new FileInfo(path).Length<4_000_000)
            try{return new VoiceFile(path);}catch(InvalidDataException){}
        var pcm=await Decode(path,true,true);
        if(pcm.Length==0)throw new IOException();
        return Player(ChatRecorder.Wave(pcm));
    }
}
