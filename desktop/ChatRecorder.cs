using System.Runtime.InteropServices;
namespace WindowSill;

interface IChatRecorder:IDisposable {
    void Start();
    ReadOnlyMemory<byte> Read();
    byte[] Finish();
}
// Sample only WHDR_DONE blocks, never memory still owned by the microphone driver.
sealed class ChatRecorder:IChatRecorder {
    public const int Seconds=60;
    const int Rate=16000;
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    struct Format {
        public ushort tag,channels;
        public uint rate,bytes;
        public ushort align,bits,extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public IntPtr data;
        public uint size,recorded;
        public IntPtr user;
        public uint flags,loops;
        public IntPtr next,reserved;
    }
    [DllImport("winmm")] static extern int waveInOpen(out IntPtr device,uint id,ref Format fmt,IntPtr cb,IntPtr user,uint flags);
    [DllImport("winmm")] static extern int waveInPrepareHeader(IntPtr device,IntPtr hdr,int size);
    [DllImport("winmm")] static extern int waveInAddBuffer(IntPtr device,IntPtr hdr,int size);
    [DllImport("winmm")] static extern int waveInStart(IntPtr device);
    [DllImport("winmm")] static extern int waveInReset(IntPtr device);
    [DllImport("winmm")] static extern int waveInUnprepareHeader(IntPtr device,IntPtr hdr,int size);
    [DllImport("winmm")] static extern int waveInClose(IntPtr device);
    static readonly int length=Marshal.SizeOf<Header>();
    const int Block=Rate*2/25, Slots=64;
    readonly byte[] captured=new byte[Rate*2*Seconds];
    readonly IntPtr[] headers=new IntPtr[Slots];
    readonly bool[] prepared=new bool[Slots];
    IntPtr device,buffer;
    int head,count,queued;
    static void Check(int code){
        if(code!=0)throw new IOException("无法录音，请检查默认麦克风和权限");
    }
    public void Start(){
        Format fmt=new(){tag=1,channels=1,rate=Rate,bytes=Rate*2,align=2,bits=16};
        Check(waveInOpen(out var input,uint.MaxValue,ref fmt,0,0,0));
        device=input;
        buffer=Marshal.AllocHGlobal(Block*Slots);
        for(int i=0;i<Slots;i++){
            var h=headers[i]=Marshal.AllocHGlobal(length);
            Marshal.StructureToPtr(new Header{data=buffer+i*Block,size=Block},h,false);
            Check(waveInPrepareHeader(device,h,length));prepared[i]=true;
            Check(waveInAddBuffer(device,h,length));queued++;
        }
        Check(waveInStart(device));
    }
    void Drain(bool active){
        for(int n=0;n<Slots&&queued>0&&count<captured.Length;n++){
            var h=headers[head];
            var part=Marshal.PtrToStructure<Header>(h);
            if((part.flags&1)==0)break;
            int size=Math.Min(Math.Min((int)part.recorded,Block),captured.Length-count)&~1;
            if(size>0){Marshal.Copy(part.data,captured,count,size);count+=size;}
            head=(head+1)%Slots;queued--;
            if(active&&count<captured.Length){
                Check(waveInAddBuffer(device,h,length));queued++;
            }
        }
    }
    public ReadOnlyMemory<byte> Read(){
        Drain(true);return captured.AsMemory(0,count);
    }
    public byte[] Finish(){
        Check(waveInReset(device));Drain(false);
        if(count<Rate/2)throw new IOException("录音太短，请再试一次");
        return Wave(captured[..count]);
    }
    internal static byte[] Wave(byte[] pcm){
        using MemoryStream ms=new();
        using BinaryWriter w=new(ms);
        w.Write("RIFF"u8);w.Write(pcm.Length+36);w.Write("WAVEfmt "u8);w.Write(16);
        w.Write((short)1);w.Write((short)1);w.Write(Rate);w.Write(Rate*2);w.Write((short)2);w.Write((short)16);
        w.Write("data"u8);w.Write(pcm.Length);w.Write(pcm);
        return ms.ToArray();
    }
    public void Dispose(){
        if(device!=0){
            waveInReset(device);
            for(int i=0;i<Slots;i++){
                if(prepared[i]&&waveInUnprepareHeader(device,headers[i],length)!=0)return;
                prepared[i]=false;
                Marshal.FreeHGlobal(headers[i]);headers[i]=0;
            }
            waveInClose(device);device=0;
        }
        Marshal.FreeHGlobal(buffer);buffer=0;
    }
}
