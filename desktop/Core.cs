using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Runtime.CompilerServices;
using System.Numerics;

namespace WindowSill;
unsafe partial class Core : IDisposable {
    const string lib="Live2DCubismCore";
    static Core(){
        if(UseCubism)NativeLibrary.SetDllImportResolver(typeof(Core).Assembly,
            (name,assembly,path)=>name==lib?NativeLibrary.Load(library!):0);
    }
    static readonly string? library=Environment.GetEnvironmentVariable("WINDOWSILL_CORE");
    static readonly string? skins=Environment.GetEnvironmentVariable("WINDOWSILL_MODELS");
    public static readonly bool UseCubism=library!=null&&skins!=null&&Path.IsPathFullyQualified(library)
        &&Path.IsPathFullyQualified(skins)&&File.Exists(library)&&Directory.Exists(skins);
    readonly Seed? seed;
    [DllImport(lib)]static extern uint csmGetVersion();
    [DllImport(lib)]static extern void* csmReviveMocInPlace(void* data,uint size);
    [DllImport(lib)]static extern int csmHasMocConsistency(void* data,uint size);
    [DllImport(lib)]static extern uint csmGetSizeofModel(void* moc);
    [DllImport(lib)]static extern void* csmInitializeModelInPlace(void* moc,void* model,uint size);
    [DllImport(lib)]static extern void csmReadCanvasInfo(void* model,out Vector2 size,out Vector2 origin,out float ppu);
    [DllImport(lib)]static extern void csmUpdateModel(void* m);
    [DllImport(lib)]static extern int csmGetParameterCount(void* m);
    [DllImport(lib)]static extern nint* csmGetParameterIds(void* m);
    [DllImport(lib)]static extern float* csmGetParameterDefaultValues(void* m);
    [DllImport(lib)]static extern float* csmGetParameterMinimumValues(void* m);
    [DllImport(lib)]static extern float* csmGetParameterMaximumValues(void* m);
    [DllImport(lib)]static extern float* csmGetParameterValues(void* m);
    [DllImport(lib)]static extern int csmGetDrawableCount(void* m);
    [DllImport(lib)]static extern nint* csmGetDrawableIds(void* m);
    [DllImport(lib)]static extern int* csmGetDrawableTextureIndices(void* m);
    [DllImport(lib)]static extern int* csmGetDrawableIndexCounts(void* m);
    [DllImport(lib)]static extern ushort** csmGetDrawableIndices(void* m);
    [DllImport(lib)]static extern int* csmGetDrawableVertexCounts(void* m);
    [DllImport(lib)]static extern Vector2** csmGetDrawableVertexPositions(void* m);
    [DllImport(lib)]static extern Vector2** csmGetDrawableVertexUvs(void* m);
    [DllImport(lib)]static extern float* csmGetDrawableOpacities(void* m);
    [DllImport(lib)]static extern int* csmGetDrawableRenderOrders(void* m);
    [DllImport(lib)]static extern int* csmGetDrawableMaskCounts(void* m);
    [DllImport(lib)]static extern int** csmGetDrawableMasks(void* m);
    void* data;void* m;float* val;float* defaults;float* low;float* high;
    public Dictionary<string,int> parameters=new(); public string[] ids;
    public Vector2 size,origin;public float ppu;public int count;public string Name;
    Vector2** positions;Vector2** uv;int* vcount;ushort** indices;int* icount;int* texIndex;int* order;float* opacity;int* maskcount;int** masks;
    Texture[] textures;int[] sorted;HashSet<int> writers=new(); Dictionary<int,byte[]> clip=new();
    Vector2[] xy; Vector2[][] st;
    public record Spring(string id,string kind,int side,float gain);
    public Spring[] springs;
    public Core(string folder,string name,int reduce=1){
        Name=name;
        if(!UseCubism){
            size=new(1400,1400);origin=size/2;ppu=700;ids=[];textures=[];sorted=[];xy=[];st=[];
            springs=[new("ParamLeaf","ahoge",0,1)];seed=new Seed(name=="ShianQ");return;
        }
        var dir=Path.Combine(skins!,name);
        var info=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir,"desktop.json"))).RootElement;
        springs=info.GetProperty("springs").Deserialize<Spring[]>()!;
        var manifest=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir,name+".model3.json"))).RootElement.GetProperty("FileReferences");
        var bytes=File.ReadAllBytes(Path.Combine(dir,manifest.GetProperty("Moc").GetString()!));
        data=NativeMemory.AlignedAlloc((nuint)bytes.Length,64);
        bytes.CopyTo(new Span<byte>(data,bytes.Length));
        if(csmHasMocConsistency(data,(uint)bytes.Length)!=1)throw new Exception("MOC 一致性检查失败");
        var moc=csmReviveMocInPlace(data,(uint)bytes.Length);
        if(moc==null)throw new Exception("Core 无法加载模型");
        uint len=csmGetSizeofModel(moc);
        m=NativeMemory.AlignedAlloc(len,64);
        if(csmInitializeModelInPlace(moc,m,len)==null)throw new Exception("初始化失败");
        csmReadCanvasInfo(m,out size,out origin,out ppu);
        val=csmGetParameterValues(m);defaults=csmGetParameterDefaultValues(m);low=csmGetParameterMinimumValues(m);high=csmGetParameterMaximumValues(m);
        for(int i=0;i<csmGetParameterCount(m);i++)parameters.Add(Marshal.PtrToStringUTF8(csmGetParameterIds(m)[i])!,i);
        count=csmGetDrawableCount(m);ids=new string[count];sorted=new int[count];
        positions=csmGetDrawableVertexPositions(m);vcount=csmGetDrawableVertexCounts(m);uv=csmGetDrawableVertexUvs(m);indices=csmGetDrawableIndices(m);icount=csmGetDrawableIndexCounts(m);opacity=csmGetDrawableOpacities(m);order=csmGetDrawableRenderOrders(m);texIndex=csmGetDrawableTextureIndices(m);maskcount=csmGetDrawableMaskCounts(m);masks=csmGetDrawableMasks(m);
        textures=manifest.GetProperty("Textures").EnumerateArray().Select(el=>new Texture(Path.Combine(dir,el.GetString()!),reduce)).ToArray();
        st=new Vector2[count][];int maxv=0;
        for(int i=0;i<count;i++){
            ids[i]=Marshal.PtrToStringUTF8(csmGetDrawableIds(m)[i])!;
            if(maskcount[i]>1)throw new NotSupportedException();
            if(maskcount[i]>0)writers.Add(masks[i][0]);
            maxv=Math.Max(maxv,vcount[i]);var tex=textures[texIndex[i]];
            st[i]=new Vector2[vcount[i]];
            for(int n=0;n<vcount[i];n++){
                var a=uv[i][n];
                st[i][n]=new(a.X*tex.w-.5f,(1-a.Y)*tex.h-.5f);
            }
        }
        xy=new Vector2[maxv];
        Reset();Update();
        Console.WriteLine($"{name} Core {csmGetVersion():X} canvas {size} origin {origin} {ppu} px/unit, {count} meshes, {parameters.Count} params, UV0 {uv[0][0]} XY0 {positions[0][0]} {ids[0]}");
    }
    public void Dispose(){if(m!=null)NativeMemory.AlignedFree(m);if(data!=null)NativeMemory.AlignedFree(data);m=data=null;}
    public void Reset(){if(seed!=null){seed.Values.Clear();return;}new ReadOnlySpan<float>(defaults,parameters.Count).CopyTo(new Span<float>(val,parameters.Count));}
    public void Set(string key,float v){ if(seed!=null){seed.Values[key]=v;return;}if(parameters.TryGetValue(key,out int i))val[i]=Math.Clamp(v,low[i],high[i]);}
    public float Get(string key)=>seed!=null?seed.Values.GetValueOrDefault(key):parameters.TryGetValue(key,out var i)?val[i]:0;
    public void Update(){if(seed!=null)return;csmUpdateModel(m);for(int i=0;i<count;i++)sorted[order[i]]=i;}
    public float[] Points(int i)=>new ReadOnlySpan<float>((float*)positions[i],2*vcount[i]).ToArray();
    public float Opacity(int i)=>opacity[i];
    public float[] Range(string key){int i=parameters[key];return [low[i],defaults[i],high[i]];}
    class Texture {
        public uint[] pixels;public int w,h;
        public Texture(string path,int reduce){
            using var b=new Bitmap(path);w=b.Width;h=b.Height;
            var bits=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try{
                var raw=new ReadOnlySpan<uint>((void*)bits.Scan0,w*h);
                if(reduce>=2&&w%2==0&&h%2==0){
                    w/=2;h/=2;reduce/=2;pixels=new uint[w*h];Downsample(raw,pixels,w,h);
                }else pixels=raw.ToArray();
            }finally{b.UnlockBits(bits);}
            while(reduce>=2&&w%2==0&&h%2==0){
                int nw=w/2,nh=h/2;uint[] level=new uint[nw*nh];
                Downsample(pixels,level,nw,nh);
                pixels=level;w=nw;h=nh;reduce/=2;
            }
        }
    }
    public static void Downsample(ReadOnlySpan<uint> input,uint[] output,int width,int height){
        int p=0;
        for(int y=0;y<height;y++){
            int j=4*y*width,k=j+width*2;
            for(int x=0;x<width;x++,j+=2,k+=2){
                uint a=input[j],b=input[j+1],c=input[k],d=input[k+1];
                uint r=(a&rb)+(b&rb)+(c&rb)+(d&rb)+0x20002;
                uint g=(a>>8&rb)+(b>>8&rb)+(c>>8&rb)+(d>>8&rb)+0x20002;
                output[p++]=(r>>2&rb)|((g>>2&rb)<<8);
            }
        }
    }
    public Vector2 Locate(string id){
        if(seed!=null)return seed.Anchor(id);
        int i=Array.IndexOf(ids,id);if(i<0)throw new InvalidDataException(Name+" 缺少交互图层 "+id);
        Vector2 p=default;
        for(int n=0;n<vcount[i];n++)p+=positions[i][n];
        return origin+p/vcount[i]*new Vector2(ppu,-ppu);
    }
    // Premultiplied bilinear sampling with separate 16-bit lanes for RB and AG.
    const uint rb=0xff00ff;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static uint Lerp(uint a,uint b,uint f){
        uint r=((a&rb)*(256-f)+(b&rb)*f)>>8;
        uint g=((a>>8&rb)*(256-f)+(b>>8&rb)*f);
        return r&rb|g&0xff00ff00;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static uint Scale(uint a,uint k)=>((((a&rb)*k)>>8)&rb)|(((a>>8&rb)*k)&0xff00ff00);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static uint Sample(uint* pic,int stride,float x,float y){
        var u=(int)x;var v=(int)y;
        uint p=(uint)((x-u)*256),q=(uint)((y-v)*256);
        uint* ptr=pic+v*stride+u;
        return Lerp(Lerp(ptr[0],ptr[1],p),Lerp(ptr[stride],ptr[stride+1],p),q);
    }
    public void Render(uint[] dst,int W,int H,float scale,float centerX,float top,int only=-1){
        Array.Clear(dst);
        if(seed!=null){seed.Draw(dst,W,H,scale,centerX,top);return;}
        foreach(int i in writers){
            if(!clip.TryGetValue(i,out var b)||b.Length!=dst.Length)clip[i]=new byte[dst.Length];
            else Array.Clear(b);
        }
        var move=new Vector2(centerX,top+origin.Y*scale);
        var stretch=new Vector2(scale*ppu,-scale*ppu);
        fixed(uint* target=dst)
        foreach(int d in sorted){
            if(only>=0?d!=only:opacity[d]<.002f)continue;
            var tex=textures[texIndex[d]];
            int len=icount[d]; ushort* ids=indices[d];
            byte[]? read=only<0&&maskcount[d]>0?clip[masks[d][0]]:null;
            clip.TryGetValue(d,out var store);
            uint k=only>=0?256u:(uint)Math.Clamp(opacity[d]*256+.49f,0,256);
            for(int j=0;j<vcount[d];j++)xy[j]=positions[d][j]*stretch+move;
            fixed(uint* pic=tex.pixels)
            fixed(Vector2* v=xy, u=st[d])
            fixed(byte* cut=read,write=store)
            for(int j=0;j<len;j+=3){
                int a=ids[j],b=ids[j+1],c=ids[j+2];
                if(v[b].Y<v[a].Y)(a,b)=(b,a);
                if(v[c].Y<v[b].Y)(b,c)=(c,b);
                if(v[b].Y<v[a].Y)(a,b)=(b,a);
                Vector2 A=v[a],B=v[b],C=v[c];
                int y1=Math.Max(0,(int)MathF.Ceiling(A.Y-.5f)),y2=Math.Min(H,(int)MathF.Ceiling(C.Y-.5f));
                if(y2<=y1)continue;
                Vector2 ab=B-A,ac=C-A;
                float det=ab.X*ac.Y-ac.X*ab.Y;
                if(MathF.Abs(det)<1e-6f)continue;
                Vector2 du=((u[b]-u[a])*ac.Y-(u[c]-u[a])*ab.Y)/det;
                Vector2 dv=((u[c]-u[a])*ab.X-(u[b]-u[a])*ac.X)/det;
                for(int y=y1;y<y2;y++){
                    float yf=y+.5f;
                    float x1=A.X+ac.X*((yf-A.Y)/ac.Y);
                    float x2=yf<B.Y?A.X+ab.X*((yf-A.Y)/ab.Y):B.X+(C.X-B.X)*((yf-B.Y)/(C.Y-B.Y));
                    int l=Math.Max(0,(int)MathF.Ceiling(Math.Min(x1,x2)-.5f)),r=Math.Min(W,(int)MathF.Ceiling(Math.Max(x1,x2)-.5f));
                    var pos=u[a]+du*(l+.5f-A.X)+dv*(yf-A.Y);
                    int idx=y*W+l;
                    for(int x=l;x<r;x++,pos+=du,idx++){
                        if(pos.X<0||pos.Y<0||pos.X>=tex.w-1||pos.Y>=tex.h-1)continue;
                        uint px=Sample(pic,tex.w,pos.X,pos.Y);
                        if(px==0)continue;
                        uint f=cut==null?k:(k*((uint)cut[idx]+1))>>8;
                        if(f!=256)px=Scale(px,f);
                        uint alpha=px>>24;
                        if(write!=null)write[idx]=(byte)alpha;
                        target[idx]=alpha==255?px:px+Scale(target[idx],256-alpha-(alpha>>7));
                    }
                }
            }
        }
    }
    public static void Save(uint[] px,int w,int h,string path){
        fixed(uint* p=px){
            using var im=new Bitmap(w,h,w*4,PixelFormat.Format32bppPArgb,(nint)p);
            im.Save(path,ImageFormat.Png);
        }
    }
}
