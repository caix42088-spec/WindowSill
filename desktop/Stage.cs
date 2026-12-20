using System.Numerics;
using System.Runtime.InteropServices;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
namespace WindowSill;

sealed class Stage : IDisposable {
    Core.GlEngine? gpu;
    public bool Hardware=>gpu!=null;
    public string Backend{get;private set;}="CPU";
    public void SetHardware(bool enabled){
        Dispose();Backend="CPU";
        if(!Core.UseCubism){Backend="GDI+";return;}
        if(!enabled)return;
        try{gpu=new Core.GlEngine();Backend=gpu.Device;}
        catch(Exception ex){Backend="CPU · "+ex.Message;}
    }
    public void Dispose(){gpu?.Dispose();gpu=null;}
    public uint[] pixels=[],ss=[];
    public Vector2 eyeLeft,eyeRight,clip,center,rougeLeft,rougeRight;
    public float radius,scale;
    public int W,H;
    public void Paint(Core r,Motion drive,int width,int height,float zoom=1,bool antialias=true){
        W=width;H=height;
        int aa=antialias?2:1;
        if(pixels.Length!=W*H)pixels=new uint[W*H];

        bool q=r.Name=="ShianQ";
        var a=r.Locate("ScleraR");var b=r.Locate("ScleraL");
        var pin=r.Locate("Pin");
        float peek=drive.Peek;
        float full=H/r.size.Y;
        scale=full*(q?1.018f:1.054f)*(1-peek*(q?-.083f:.10f))*zoom;
        float focus=q?218:300;
        float dy=q?H*.007f:H*.066f;
        float baseTop=H-r.size.Y*scale+dy*zoom;
        // Anchor peeking to the eyeballs, independent of the lid sweep during a blink.
        var ra=r.Locate("LimbusR");var rb=r.Locate("LimbusL");
        float margin=(q?81f:65f)+(q?13.4f:18.8f)*drive.EyeDirY-(q?47f:38f)*drive.PeekDip;
        float eyeLine=(ra.Y+rb.Y)*.5f+margin+.36f*MathF.Abs(ra.Y-rb.Y);
        float align=H-eyeLine*scale;
        float py=baseTop+(align-baseTop)*peek+(drive.SmallBump*H*.014f);
        float px=W*.5f-(q?0:14)*scale+peek*W*(.018f*MathF.Sin(1.14f*drive.Now)+.027f*drive.EyeDirX);
        // Dampen the rise at the end of the peeking arc so the lower face stays hidden.
        var offset=new Vector2(px-r.origin.X*scale,py);
        eyeLeft=a*scale+offset;eyeRight=b*scale+offset;clip=pin*scale+offset;
        rougeLeft=r.Locate("RougeR")*scale+offset;rougeRight=r.Locate("RougeL")*scale+offset;
        center=(eyeLeft+eyeRight)*.5f;radius=focus*scale;
        if(gpu!=null){
            try{gpu.Render(r,pixels,W,H,scale,px,py,aa);return;}
            catch(Exception ex){Dispose();Backend="CPU · "+ex.Message;}
        }
        if(ss.Length!=W*H*aa*aa)ss=new uint[W*H*aa*aa];
        r.Render(ss,W*aa,H*aa,scale*aa,px*aa,py*aa);
        if(aa==2)Core.Downsample(ss,pixels,W,H);else Array.Copy(ss,pixels,ss.Length);
    }
    public bool Hit(Point p)=>p.X>=0&&p.X<W&&p.Y>=0&&p.Y<H&&(pixels[p.Y*W+p.X]>>24)>20;
    public bool Pin(Point p)=>Vector2.Distance(new Vector2(p.X,p.Y),clip)<Math.Max(10,radius*.27f);
    public bool Cheek(Point p,bool q){
        Vector2 xy=new(p.X,p.Y);
        float rx=Math.Max(8,scale*(q?93:103));
        float ry=Math.Max(6,scale*(q?61:65));
        var units=new Vector2(rx,ry);
        return ((xy-rougeLeft)/units).LengthSquared()<1||((xy-rougeRight)/units).LengthSquared()<1;
    }
}
class Overlay:Form{
    [StructLayout(LayoutKind.Sequential)]struct Blend {public byte operation,flags,alpha,format;}
    [StructLayout(LayoutKind.Sequential)]struct DIB {public int size,width,height;public ushort planes,bits;public uint compression,imageSize;public int xppm,yppm,used,important;}
    [DllImport("user32.dll")]static extern bool GetWindowRect(nint hwnd,out Rectangle rect);
    public Rectangle LiveRect {get{GetWindowRect(Handle,out var r);return Rectangle.FromLTRB(r.X,r.Y,r.Width,r.Height);}}
    [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(nint hwnd,nint dc,ref Point dst,ref Size size,nint src,ref Point origin,uint key,ref Blend blend,int flags);
    [DllImport("gdi32.dll")]static extern nint CreateCompatibleDC(nint h);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")]static extern nint CreateDIBSection(nint dc,ref DIB info,uint use,out nint ptr,nint section,uint offset);
    [DllImport("gdi32.dll")]static extern nint SelectObject(nint dc,nint bmp);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(nint obj);
    [DllImport("user32.dll")]static extern int GetWindowLongW(nint hwnd,int index);
    [DllImport("user32.dll")]static extern int SetWindowLongW(nint hwnd,int index,int value);
    nint dc,bitmap,prev,ptr;int nx,ny;
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams { get{var p=base.CreateParams;p.ExStyle|=0x80000|0x80|0x8000000;return p;}}
    public Overlay(){
        AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;TopMost=true;Size=new Size(1,1);Location=new Point(-32000,-32000);
    }
    public void PassThrough(bool pass){int style=GetWindowLongW(Handle,-20);SetWindowLongW(Handle,-20,pass?style|32:style&~32);}
    protected override void OnPaintBackground(PaintEventArgs e){}
    public unsafe void ShowBuffer(uint[] buffer,int w,int h,Point pos,byte alpha=255){
        fixed(uint* src=buffer)Present(src,w,h,pos,alpha,buffer.Length);
    }
    unsafe void Present(void* src,int w,int h,Point pos,byte alpha,int length){
        if(length!=w*h)throw new ArgumentException("像素数量与画布大小不一致");
        // UpdateLayeredWindow commits the position, size and pixels together.
        // Moving the previous bitmap first flashes a stale pose while peeking.
        if(nx!=w||ny!=h){
            FreeBits();
            nx=w;ny=h;dc=CreateCompatibleDC(0);DIB data=new(){size=40,width=w,height=-h,planes=1,bits=32};
            bitmap=CreateDIBSection(dc,ref data,0,out ptr,0,0);
            if(bitmap==0)throw new System.ComponentModel.Win32Exception();
            prev=SelectObject(dc,bitmap);
        }
        Buffer.MemoryCopy(src,(void*)ptr,(long)w*h*4,(long)w*h*4);
        Point zero=default;Size size=new(w,h);Blend blend=new(){alpha=alpha,format=1};
        if(!UpdateLayeredWindow(Handle,0,ref pos,ref size,dc,ref zero,0,ref blend,2))throw new System.ComponentModel.Win32Exception();
    }
    public unsafe void ShowArt(Bitmap b,Point pt,byte alpha=255){
        int w=b.Width,h=b.Height;
        var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try{
            if(d.Stride!=w*4)throw new InvalidDataException("无效的图像行距");
            Present((void*)d.Scan0,w,h,pt,alpha,w*h);
        }finally{b.UnlockBits(d);}
    }
    void FreeBits(){if(dc!=0){SelectObject(dc,prev);DeleteObject(bitmap);DeleteDC(dc);dc=bitmap=ptr=0;nx=ny=0;}}
    protected override void Dispose(bool disposing){FreeBits();base.Dispose(disposing);}
}
