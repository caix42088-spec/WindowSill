using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;
using Sv2AudioCapture;
namespace WindowSill;
// The desktop only consumes short-lived level data. Loopback never writes audio to disk.
sealed class SV2Tap:IDisposable {
    volatile bool quit;
    int generation;
    public void Reconnect()=>Interlocked.Increment(ref generation);
    volatile float level,tone;
    long lastSignal=-10000;
    volatile string connection="等待 SV2";
    readonly ScoreReader score=new();
    public float Open {get;private set;}
    public float Form {get;private set;}
    public bool ScoreActive {get;private set;}
    public bool ScorePlaying {get;private set;}
    public bool HasAudio=>Enabled && Environment.TickCount64-Interlocked.Read(ref lastSignal)<350;
    public string State {get;private set;}="等待 SV2";
    public void Update(){
        Open=Form=0;ScorePlaying=ScoreActive=false;
        if(!Enabled){State="SV2 跟随已关闭";return;}
        if(score.Read(Environment.TickCount64,out var frame)&&frame.State!=2){
            ScoreActive=true;
            if(frame.State==0){State="SV2 谱面已连接 · 等待播放";return;}
            ScorePlaying=true;
            Open=frame.Open;Form=frame.Form;
            State=$"SV2 第 {frame.Track} 轨 · "+(Open==0?"闭口":frame.Mapped?"音素口型":"音符口型");
            return;
        }
        Open=level;Form=tone;
        State=HasAudio?"正在跟随 SV2 音频":connection;
    }
    public volatile bool Enabled;
    public SV2Tap(bool enabled) {
        Enabled=enabled;
        var t=new Thread(Watch){IsBackground=true,Name="Shian SV2 · process loopback"};
        t.SetApartmentState(ApartmentState.MTA);t.Start();
    }
    static bool IsSV2(Process p){
        try{return p.MainModule?.FileVersionInfo.FileMajorPart==2;}catch{return false;}
    }
    void Watch(){
        while(!quit){
            try {
                if(Enabled){
                    var candidates=Process.GetProcessesByName("synthv-studio");
                    try{
                        var p=candidates.Where(IsSV2).OrderByDescending(x=>x.MainWindowHandle!=0).ThenByDescending(x=>x.StartTime).FirstOrDefault();
                        if(p!=null){
                            connection="连接 SV2";
                            int requested=Volatile.Read(ref generation);
                            Wasapi.Follow(p.Id,(op,form)=>{
                                level=op;tone=form;
                                if(op>.01f)Interlocked.Exchange(ref lastSignal,Environment.TickCount64);
                            },()=>!quit&&Enabled&&!p.HasExited&&requested==Volatile.Read(ref generation),
                              ()=>connection="等待 SV2 音频 · 尚未检测到声音");
                            level=tone=0;
                            Interlocked.Exchange(ref lastSignal,-10000);
                            if(!quit&&Enabled&&!p.HasExited){Thread.Sleep(60);continue;}
                        }else connection="等待 SV2";
                    }finally{foreach(var x in candidates)x.Dispose();}
                }else connection="SV2 跟随已关闭";
            } catch(Exception ex){connection="SV2 未连接 · "+ex.GetType().Name;}
            level=tone=0;
            for(int i=0;i<18&&!quit;i++)Thread.Sleep(110);
        }
    }
    public void Dispose(){quit=true;}
}
sealed class VoiceFile:IAudition{
    [StructLayout(LayoutKind.Sequential,Pack=2)]struct Format {public ushort tag,channels;public uint rate,avg;public ushort align,bits,ext;}
    [StructLayout(LayoutKind.Sequential)]struct Header {public nint data;public uint size,recorded;public nuint user;public uint flags,loops;public nint next,reserved;}
    [StructLayout(LayoutKind.Sequential)]struct Stamp { public uint type,time,extra; }
    [DllImport("winmm.dll")]static extern uint waveOutOpen(out nint h,uint device,ref Format fmt,nint callback,nint instance,uint flags);
    [DllImport("winmm.dll")]static extern uint waveOutPrepareHeader(nint h,nint header,int size);
    [DllImport("winmm.dll")]static extern uint waveOutWrite(nint h,nint header,int size);
    [DllImport("winmm.dll")]static extern uint waveOutGetPosition(nint h,ref Stamp t,int len);
    [DllImport("winmm.dll")]static extern uint waveOutReset(nint h);
    [DllImport("winmm.dll")]static extern uint waveOutUnprepareHeader(nint h,nint header,int len);
    [DllImport("winmm.dll")]static extern uint waveOutClose(nint h);
    [DllImport("winmm.dll")]static extern uint waveOutSetVolume(nint h,uint volume);
    readonly int len=Marshal.SizeOf<Header>();
    nint handle,ptr;GCHandle pin;bool prepared;
    public short[] pcm;public int rate;
    public double Length=>pcm.Length/(double)(rate*2);
    public bool Playing=>handle!=0&&(Marshal.PtrToStructure<Header>(ptr).flags&1)==0;
    internal static VoiceFile Demo(){
        const int hz=48000;
        var samples=new short[hz*3];
        for(int i=0;i<samples.Length/2;i++){
            double t=i/(double)hz, u=t%.5;
            if(u<.08||u>.4)continue;
            double envelope=Math.Sin(Math.PI*(u-.08)/.32);
            double phase=2*Math.PI*((410+80*(int)(2*t))*u+210*u*u);
            samples[2*i]=samples[2*i+1]=(short)(9400*envelope*Math.Sin(phase));
        }
        return new VoiceFile(samples,hz);
    }
    internal VoiceFile(short[] interleavedStereo,int sampleRate){
        if(interleavedStereo.Length<2||interleavedStereo.Length%2!=0||sampleRate<8000||sampleRate>192000)throw new ArgumentException("PCM 格式错误");
        pcm=interleavedStereo;rate=sampleRate;
    }
    public VoiceFile(string file,CancellationToken stop=default){
        using var input=File.OpenRead(file);
        using var rd=new BinaryReader(input);
        if(rd.ReadUInt32()!=0x46464952u)throw new InvalidDataException("请选择 RIFF/WAVE 文件");
        rd.ReadUInt32();if(rd.ReadUInt32()!=0x45564157)throw new InvalidDataException("WAV 文件头异常");
        int bits=0,channels=0,tag=0;long pos=0;uint size=0;
        while(input.Position+8<=input.Length){
            string type=Encoding.ASCII.GetString(rd.ReadBytes(4));
            uint n=rd.ReadUInt32();long start=input.Position;
            if(n>input.Length-start)throw new InvalidDataException("WAV 文件尚未写完");
            if(type=="fmt "&&n>=16){
                tag=rd.ReadUInt16();channels=rd.ReadUInt16();rate=rd.ReadInt32();
                rd.ReadUInt32();rd.ReadUInt16();bits=rd.ReadUInt16();
                if(tag==65534&&n>=40){input.Position=start+24;tag=rd.ReadUInt16();}
            }
            if(type=="data"){pos=start;size=n;}
            input.Position=start+n+(n&1);
        }
        if(pos==0||size<4||channels<1||channels>8||rate<8000||rate>192000||!((tag==1&&bits is 8 or 16 or 24 or 32)||(tag==3&&bits==32)))throw new InvalidDataException("需要 PCM 8/16/24/32 位或浮点 32 位 WAV");
        int frames=(int)(size/(bits/8)/channels);
        if(frames>rate*1800L)throw new InvalidDataException("单次试听最长 30 分钟");
        if(frames==0)throw new InvalidDataException("音频没有有效采样");
        stop.ThrowIfCancellationRequested();
        pcm=new short[checked(frames*2)];input.Position=pos;
        float sample()=>tag==3?rd.ReadSingle():bits switch{8=>(rd.ReadByte()-128)/128f,16=>rd.ReadInt16()/32768f,24=>((rd.ReadByte()<<8)|(rd.ReadByte()<<16)|(rd.ReadByte()<<24))/2147483648f,_=>rd.ReadInt32()/2147483648f};
        for(int i=0;i<frames;i++){
            if((i&16383)==0)stop.ThrowIfCancellationRequested();
            for(int c=0;c<channels;c++){
                float x=sample();if(c<2)pcm[2*i+c]=float.IsFinite(x)?(short)Math.Clamp(Math.Round(x*32767),-32768,32767):(short)0;
            }
            if(channels==1)pcm[2*i+1]=pcm[2*i];
        }
    }
    public (float open,float form) At(double sec){
        int start=(int)(sec*rate);int end=Math.Min(pcm.Length/2,start+(int)(rate*.026));
        if(start<0||end<=start)return (0,0);
        return Signal.Measure(pcm.AsSpan(start*2,(end-start)*2));
    }
    public double Position{
        get{
            if(handle==0)return 0;Stamp stamp=new(){type=2};
            Check(waveOutGetPosition(handle,ref stamp,Marshal.SizeOf<Stamp>()));
            return stamp.type switch{2=>stamp.time/(double)rate,4=>stamp.time/(double)(4*rate),_=>stamp.time*.001};
        }
    }
    static void Check(uint err){if(err!=0)throw new InvalidOperationException("音频输出不可用，Windows 音频错误 "+err);}
    internal sealed class EndpointBusy:IOException {}
    public void Play()=>Play(uint.MaxValue);
    internal void Play(uint device){
        Dispose();
        Format fmt=new(){tag=1,channels=2,rate=(uint)rate,avg=(uint)rate*4,align=4,bits=16};
        uint result=waveOutOpen(out var opened,device,ref fmt,0,0,0);
        if(result==4)throw new EndpointBusy();
        Check(result);handle=opened;
        try{
            pin=GCHandle.Alloc(pcm,GCHandleType.Pinned);
            ptr=Marshal.AllocHGlobal(len);
            Marshal.StructureToPtr(new Header{data=pin.AddrOfPinnedObject(),size=(uint)(pcm.Length*2)},ptr,false);
            Check(waveOutPrepareHeader(handle,ptr,len));prepared=true;
            Check(waveOutWrite(handle,ptr,len));
        }catch{Dispose();throw;}
    }
    public void Dispose(){
        if(handle!=0){waveOutReset(handle);if(prepared)waveOutUnprepareHeader(handle,ptr,len);waveOutClose(handle);handle=0;}
        prepared=false;
        if(ptr!=0){Marshal.FreeHGlobal(ptr);ptr=0;}
        if(pin.IsAllocated)pin.Free();
    }
}
