using System.Runtime.InteropServices;
using System.Text;
namespace WindowSill;

// Map Core Audio endpoint IDs to WinMM indices at playback time. WAVE_MAPPER
// may follow a stale per-app output preference instead of the current speakers.
internal sealed record ChatOutput(uint Index,string Id,string Name){
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices {
        void EnumAudioEndpoints(int flow,uint mask,out nint list);
        void GetDefaultAudioEndpoint(int flow,int role,out IEndpoint device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpoint {
        void Activate(in Guid iid,uint ctx,nint param,out nint service);
        void OpenPropertyStore(int access,out nint store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Caps {
        public ushort Manufacturer,Product;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Label;
        public uint Formats;
        public ushort Channels,Reserved;
        public uint Support;
    }
    [DllImport("winmm.dll")]static extern uint waveOutGetNumDevs();
    [DllImport("winmm.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern uint waveOutGetDevCapsW(nuint index,out Caps caps,int size);
    [DllImport("winmm.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern uint waveOutMessage(nuint index,uint msg,[Out]StringBuilder value,nuint bytes);
    static string DefaultId(){
        IDevices? devices=null;IEndpoint? endpoint=null;
        try{
            devices=(IDevices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!)!;
            devices.GetDefaultAudioEndpoint(0,1,out endpoint);
            endpoint.GetId(out var id);return id;
        }catch(COMException){return "";}
        finally{
            if(endpoint!=null)Marshal.ReleaseComObject(endpoint);
            if(devices!=null)Marshal.ReleaseComObject(devices);
        }
    }
    public static List<ChatOutput> Devices(){
        List<ChatOutput> result=[];
        uint count=waveOutGetNumDevs();
        for(uint i=0;i<count;i++){
            var id=new StringBuilder(1024);
            if(waveOutMessage(i,0x811,id,(nuint)(id.Capacity*2))!=0||id.Length==0)continue;
            if(waveOutGetDevCapsW(i,out var caps,Marshal.SizeOf<Caps>())!=0)continue;
            var label=caps.Label;
            if(label.Length==31)label+="…";
            result.Add(new(i,id.ToString(),label));
        }
        return result;
    }
    public static ChatOutput? Find(string? preferred,List<ChatOutput>? all=null){
        all??=Devices();
        string id=string.IsNullOrEmpty(preferred)?DefaultId():preferred;
        return all.FirstOrDefault(d=>d.Id.Equals(id,StringComparison.OrdinalIgnoreCase));
    }
    public override string ToString()=>Name;
}
