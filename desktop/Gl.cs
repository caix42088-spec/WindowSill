using System.Runtime.InteropServices;
using System.Numerics;
using System.Text;
namespace WindowSill;

unsafe partial class Core{
    // A private, hidden compatibility context. No desktop capture, desktop DC or window swap chain.
    public sealed class GlEngine:IDisposable {
        const string lib="opengl32.dll";
        const uint Tex=0x0DE1,RGBA=0x8058,BGRA=0x80E1,U8=0x1401,F32=0x1406,COLOR=0x4000;
        const uint FBO=0x8D40,Attach=0x8CE0,Unit0=0x84c0,Unit1=0x84c1;
        const int Linear=0x2601,ClampEdge=0x812F,MinFilter=0x2801,MagFilter=0x2800;
        [StructLayout(LayoutKind.Sequential)]struct PFD{
            public ushort size,version; public uint flags;
            public byte pixelType,colorBits,redBits,redShift,greenBits,greenShift,blueBits,blueShift,alphaBits,alphaShift,accumBits,ar,ag,ab,aa,depthBits,stencilBits,auxBuffers,layer,res;
            public uint mask,visible,damage;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern nint CreateWindowExW(uint ex,string name,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint inst,nint param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(nint h);
        [DllImport("user32.dll")] static extern nint GetDC(nint h);
        [DllImport("user32.dll")] static extern int ReleaseDC(nint h,nint dc);
        [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(nint dc,ref PFD p);
        [DllImport("gdi32.dll")] static extern bool SetPixelFormat(nint dc,int pix,ref PFD p);
        [DllImport(lib)] static extern nint wglCreateContext(nint dc);
        [DllImport(lib)] static extern bool wglDeleteContext(nint ctx);
        [DllImport(lib)] static extern bool wglMakeCurrent(nint dc,nint ctx);
        [DllImport(lib,CharSet=CharSet.Ansi,ExactSpelling=true)]static extern nint wglGetProcAddress(string name);
        [DllImport(lib)] static extern nint glGetString(uint p);
        [DllImport(lib)] static extern uint glGetError();
        [DllImport(lib)] static extern void glGenTextures(int n,out uint id);
        [DllImport(lib)] static extern void glBindTexture(uint t,uint id);
        [DllImport(lib)] static extern void glDeleteTextures(int n,ref uint id);
        [DllImport(lib)] static extern void glTexParameteri(uint t,int p,int v);
        [DllImport(lib)] static extern void glTexImage2D(uint t,int level,uint fmt,int w,int h,int border,uint format,uint type,void* data);
        [DllImport(lib)] static extern void glClearColor(float r,float g,float b,float a);
        [DllImport(lib)] static extern void glClear(uint flags);
        [DllImport(lib)] static extern void glViewport(int x,int y,int w,int h);
        [DllImport(lib)] static extern void glEnable(uint cap);
        [DllImport(lib)] static extern void glDisable(uint cap);
        [DllImport(lib)] static extern void glEnableClientState(uint cap);
        [DllImport(lib)] static extern void glBlendFunc(uint s,uint d);
        [DllImport(lib)] static extern void glVertexPointer(int size,uint type,int stride,void* data);
        [DllImport(lib)] static extern void glTexCoordPointer(int size,uint type,int stride,void* data);
        [DllImport(lib)] static extern void glDrawElements(uint type,int len,uint elem,void* indices);
        [DllImport(lib)] static extern void glReadPixels(int x,int y,int w,int h,uint format,uint type,void* data);
        delegate uint CreateShader(uint t);
        delegate void Source(uint s,int n,byte** p,int* len);
        delegate void Single(uint a);
        delegate void Double(uint a,uint b);
        delegate void Status(uint s,uint what,out int code);
        delegate void Log(uint s,int n,out int len,byte* b);
        delegate uint CreateProgram();
        delegate int Location(uint p,string name);
        delegate void IntVal(int loc,int a);
        delegate void FloatVal(int loc,float a);
        delegate void VectorVal(int loc,float a,float b,float c,float d);
        delegate void Gen(int n,out uint id);
        delegate void FrameTex(uint target,uint attach,uint texTarget,uint texture,int level);
        delegate uint Check(uint t);
        delegate void Blit(int ax,int ay,int bx,int by,int cx,int cy,int dx,int dy,uint mask,uint filter);
        T Proc<T>(string name) where T:Delegate{
            var p=wglGetProcAddress("gl"+name);
            if(p is 0 or 1 or 2 or 3 or -1)throw new NotSupportedException(name);
            return Marshal.GetDelegateForFunctionPointer<T>(p);
        }
        nint window,dc,ctx;
        Single active=null!;
        Double bindFbo=null!;
        FrameTex bindTarget=null!;
        Check check=null!;
        IntVal intVal=null!;
        FloatVal floatVal=null!;
        VectorVal vectorVal=null!;
        Blit blit=null!;
        int transform,opacityLoc,masked;
        uint mainFb,outFb,mainTex,resolveTex;
        readonly uint[] maskTex=new uint[4];
        int width,height,ss;
        readonly Dictionary<Core,uint[]> atlases=new();
        readonly Dictionary<Core,int[]> clipping=new();
        public string Device{get;private set;}="";
        uint Shader(uint type,string text){
            uint s=Proc<CreateShader>("CreateShader")(type);
            var buffer=Encoding.ASCII.GetBytes(text+"\0");
            fixed(byte* data=buffer){
                var p=data;Proc<Source>("ShaderSource")(s,1,&p,null);
            }
            Proc<Single>("CompileShader")(s);
            Proc<Status>("GetShaderiv")(s,0x8B81,out int code);
            if(code==0){
                var b=stackalloc byte[1200];Proc<Log>("GetShaderInfoLog")(s,1199,out int size,b);
                throw new InvalidOperationException(Encoding.ASCII.GetString(b,size));
            }
            return s;
        }
        public GlEngine(){
            try{
                window=CreateWindowExW(0x80,"STATIC","ShianGL",0x80000000,0,0,4,4,0,0,0,0);
                if(window==0)throw new InvalidOperationException("OpenGL host");
                dc=GetDC(window);
                PFD pp=new(){size=(ushort)sizeof(PFD),version=1,flags=4|32|1,colorBits=32,alphaBits=8};
                int f=ChoosePixelFormat(dc,ref pp);
                if(f==0||!SetPixelFormat(dc,f,ref pp))throw new NotSupportedException("GL pixel format");
                ctx=wglCreateContext(dc);
                if(ctx==0||!wglMakeCurrent(dc,ctx))throw new NotSupportedException("GL context");
                Device=Marshal.PtrToStringAnsi(glGetString(0x1F01))??"OpenGL";
                string version=Marshal.PtrToStringAnsi(glGetString(0x1F02))??"";
                if(version.Length==0||version[0]<'3')throw new NotSupportedException(Device+" "+version);
                active=Proc<Single>("ActiveTexture");
                bindFbo=Proc<Double>("BindFramebuffer");bindTarget=Proc<FrameTex>("FramebufferTexture2D");check=Proc<Check>("CheckFramebufferStatus");
                intVal=Proc<IntVal>("Uniform1i");floatVal=Proc<FloatVal>("Uniform1f");vectorVal=Proc<VectorVal>("Uniform4f");blit=Proc<Blit>("BlitFramebuffer");
                uint vs=Shader(0x8B31,@"#version 120
uniform vec4 xf;
varying vec2 uv;
varying vec2 clipPoint;
void main(){
  uv=vec2(gl_MultiTexCoord0.x,1.0-gl_MultiTexCoord0.y);
  clipPoint=gl_Vertex.xy*xf.xy+xf.zw;
  gl_Position=vec4(clipPoint*2.0-1.0,0.,1.);
}");
                uint fs=Shader(0x8B30,@"#version 120
uniform sampler2D atlas;
uniform sampler2D matte;
uniform float opacity;
uniform int masked;
varying vec2 uv;
varying vec2 clipPoint;
void main(){
  vec4 c=texture2D(atlas,uv);
  float a=opacity;
  if(masked!=0)a*=texture2D(matte,clipPoint).a;
  gl_FragColor=c*a;
}");
                uint program=Proc<CreateProgram>("CreateProgram")();
                var attach=Proc<Double>("AttachShader");attach(program,vs);attach(program,fs);
                Proc<Single>("LinkProgram")(program);
                Proc<Status>("GetProgramiv")(program,0x8B82,out int linked);
                if(linked==0)throw new NotSupportedException("GL link");
                Proc<Single>("UseProgram")(program);
                var loc=Proc<Location>("GetUniformLocation");
                transform=loc(program,"xf");opacityLoc=loc(program,"opacity");masked=loc(program,"masked");
                intVal(loc(program,"atlas"),0);intVal(loc(program,"matte"),1);
                glEnable(0xBE2);glBlendFunc(1,0x0303);
                glDisable(0x0BD0);
                glClearColor(0,0,0,0);
                glEnableClientState(0x8074);glEnableClientState(0x8078);
                var gen=Proc<Gen>("GenFramebuffers");gen(1,out mainFb);gen(1,out outFb);
                EnsureOK("init");
            }catch{Dispose();throw;}
        }
        static void EnsureOK(string op){
            uint err=glGetError();if(err!=0)throw new InvalidOperationException($"GL {op} {err:X}");
        }
        uint TextureFor(int w,int h,void* p){
            glGenTextures(1,out uint id);glBindTexture(Tex,id);
            glTexParameteri(Tex,0x2802,ClampEdge);glTexParameteri(Tex,0x2803,ClampEdge);
            glTexParameteri(Tex,MinFilter,Linear);glTexParameteri(Tex,MagFilter,Linear);
            glTexImage2D(Tex,0,RGBA,w,h,0,BGRA,U8,p);
            if(p!=null){
                glTexParameteri(Tex,0x813D,2);
                Proc<Single>("GenerateMipmap")(Tex);
                glTexParameteri(Tex,MinFilter,0x2703);
            }
            return id;
        }
        void Resize(int w,int h,int aa){
            if(width==w&&height==h&&ss==aa)return;
            if(mainTex!=0){
                glDeleteTextures(1,ref mainTex);glDeleteTextures(1,ref resolveTex);
                for(int j=0;j<maskTex.Length;j++)glDeleteTextures(1,ref maskTex[j]);
            }
            width=w;height=h;ss=aa;
            active(Unit0);
            mainTex=TextureFor(w*aa,h*aa,null);resolveTex=TextureFor(w,h,null);
            for(int j=0;j<maskTex.Length;j++)maskTex[j]=TextureFor(w*aa,h*aa,null);
            bindFbo(FBO,outFb);bindTarget(FBO,Attach,Tex,resolveTex,0);
            if(check(FBO)!=0x8CD5)throw new NotSupportedException("OpenGL output");
            bindFbo(FBO,mainFb);bindTarget(FBO,Attach,Tex,mainTex,0);
            if(check(FBO)!=0x8CD5)throw new NotSupportedException("OpenGL frame");
            glBindTexture(Tex,0);glViewport(0,0,w*aa,h*aa);
        }
        public void Render(Core model,uint[] pixels,int w,int h,float scale,float centerX,float top,int aa){
            if(!wglMakeCurrent(dc,ctx))throw new InvalidOperationException("OpenGL context");
            Resize(w,h,aa);
            if(!atlases.TryGetValue(model,out var tex)){
                tex=new uint[model.textures.Length];active(Unit0);
                for(int k=0;k<tex.Length;k++){
                    var a=model.textures[k];fixed(uint* ptr=a.pixels)tex[k]=TextureFor(a.w,a.h,ptr);
                }
                if(model.writers.Count>maskTex.Length)throw new NotSupportedException("mask count");
                atlases.Add(model,tex);clipping[model]=model.writers.ToArray();
                EnsureOK("atlas");
            }
            vectorVal(transform,scale*model.ppu/w,-scale*model.ppu/h,centerX/w,(top+model.origin.Y*scale)/h);
            bindFbo(FBO,mainFb);
            var sources=clipping[model];
            int atlas=-1,previous=-2;
            active(Unit1);glBindTexture(Tex,0);active(Unit0);
            void Draw(int id,int clipId){
                int page=model.texIndex[id];
                if(clipId!=previous){
                    active(Unit1);glBindTexture(Tex,clipId>=0?maskTex[clipId]:0);
                    intVal(masked,clipId>=0?1:0);active(Unit0);previous=clipId;
                }
                if(atlas!=page){glBindTexture(Tex,tex[page]);atlas=page;}
                floatVal(opacityLoc,model.opacity[id]);
                glVertexPointer(2,F32,0,model.positions[id]);glTexCoordPointer(2,F32,0,model.uv[id]);
                glDrawElements(4,model.icount[id],0x1403,model.indices[id]);
            }
            for(int k=0;k<sources.Length;k++){
                bindTarget(FBO,Attach,Tex,maskTex[k],0);glClear(COLOR);
                if(model.opacity[sources[k]]>.001f)Draw(sources[k],-1);
            }
            bindTarget(FBO,Attach,Tex,mainTex,0);glClear(COLOR);
            foreach(int i in model.sorted){
                if(model.opacity[i]<.002f)continue;
                Draw(i,model.maskcount[i]>0?Array.IndexOf(sources,model.masks[i][0]):-1);
            }
            if(aa>1){
                bindFbo(0x8CA9,outFb);
                blit(0,0,w*aa,h*aa,0,0,w,h,COLOR,Linear);
                bindFbo(FBO,outFb);
            }
            fixed(uint* ptr=pixels)glReadPixels(0,0,w,h,BGRA,U8,ptr);
            EnsureOK("render");
        }
        public void Dispose(){
            if(ctx!=0){wglMakeCurrent(0,0);wglDeleteContext(ctx);ctx=0;}
            if(dc!=0){ReleaseDC(window,dc);dc=0;}
            if(window!=0){DestroyWindow(window);window=0;}
            atlases.Clear();clipping.Clear();
        }
    }
}
