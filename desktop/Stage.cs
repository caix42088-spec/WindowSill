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
            try{gpu.Render(r,pixels,W,H,scale,px,py,aa);}
            catch(Exception ex){Dispose();Backend="CPU · "+ex.Message;}
        }
        if(gpu==null){
            if(ss.Length!=W*H*aa*aa)ss=new uint[W*H*aa*aa];
            r.Render(ss,W*aa,H*aa,scale*aa,px*aa,py*aa);
            if(aa==2)Core.Downsample(ss,pixels,W,H);else Array.Copy(ss,pixels,ss.Length);
        }
        QuestionMarks(drive,q);
        if(drive.PokeAge<.16f)
            PokeHeart(drive.PreviousPokeAge,drive.PreviousPokeSide,peek,q,1-drive.PokeAge/.16f);
        PokeHeart(drive.PokeAge,drive.PokeSide,peek,q,1);
    }
    unsafe void PokeHeart(float t,float side,float peek,bool q,float opacity){
        if(t<=0||t>=.88f)return;
        float fly=1-MathF.Pow(1-t/.88f,2);
        float pop=Math.Min(1,t/.18f);
        float fade=Math.Clamp((.88f-t)/.25f,0,1);
        float size=H*(q?.085f:.063f)*(1-MathF.Pow(1-pop,3)+.22f*MathF.Sin(MathF.PI*pop))*(.6f+.4f*fade);
        if(size<1)return;
        float x=W*(.5f+side*((q?.247f:.155f)+.105f*fly+.015f*MathF.Sin(t*11)));
        float y=H*((q?.50f:.38f)+peek*.29f-.30f*fly);
        fixed(uint* bits=pixels){
            using var bitmap=new Bitmap(W,H,W*4,PixelFormat.Format32bppPArgb,(nint)bits);
            using var g=Graphics.FromImage(bitmap);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(x,y);
            g.RotateTransform(side*(14+9*MathF.Sin(9*t)));
            g.ScaleTransform(size/50,size/50);
            int alpha=(int)(255*fade*opacity);
            using var outline=new Pen(Color.FromArgb(alpha,89,39,70),7){LineJoin=LineJoin.Round};
            using var pink=new LinearGradientBrush(new Point(0,-46),new Point(0,49),
                Color.FromArgb(alpha,255,157,181),Color.FromArgb(alpha,252,72,117));
            using var shine=new SolidBrush(Color.FromArgb(alpha,255,251,236));
            using var heart=new GraphicsPath();
            heart.AddBezier(0,-24,-27,-65,-82,-19,0,44);
            heart.AddBezier(0,44,82,-19,27,-65,0,-24);
            g.FillPath(pink,heart);
            g.DrawPath(outline,heart);
            g.FillEllipse(shine,-31,-27,14,10);
            using var gold=new SolidBrush(Color.FromArgb(alpha,255,214,87));
            void Twinkle(float sx,float sy,float r){
                if(r<3)return;
                float n=.23f*r;
                PointF[] star=[new(sx,sy-r),new(sx+n,sy-n),new(sx+.78f*r,sy),new(sx+n,sy+n),
                    new(sx,sy+r),new(sx-n,sy+n),new(sx-.78f*r,sy),new(sx-n,sy-n)];
                outline.Width=4;
                g.DrawPolygon(outline,star);
                g.FillPolygon(gold,star);
            }
            Twinkle(-side*(52+fly*18),-38,19*MathF.Sin(5*t));
            Twinkle(side*57,27+fly*24,15*MathF.Sin(5*t-.57f));
        }
    }
    // Draw into the same premultiplied buffer as the rig, including during model swaps.
    unsafe void QuestionMarks(Motion drive,bool q){
        float weight=drive.Question;
        if(weight<.012f)return;
        float age=drive.QuestionAge;
        fixed(uint* bits=pixels){
            using var bitmap=new Bitmap(W,H,W*4,PixelFormat.Format32bppPArgb,(nint)bits);
            using var g=Graphics.FromImage(bitmap);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            void Mark(bool gold){
                float t=age-(gold?0:.13f);
                if(t<=0)return;
                float pop=Math.Min(t/.19f,1);
                pop=1-MathF.Pow(1-pop,3)+.14f*MathF.Sin(MathF.PI*pop);
                float sign=gold?-1:1;
                float wave=MathF.Sin(2*MathF.PI*t/1.58f);
                float size=H*(gold?.202f:.164f)*(q?1:.82f)*pop*weight;
                if(size<1)return;
                var state=g.Save();
                float px=W*(.5f+sign*((q?.342f:.278f)-.014f*wave));
                float py=H*((q?.155f:.164f)+.016f*sign*MathF.Cos(7.95f*t)+.035f*(1-pop));
                g.TranslateTransform(px,py);
                g.RotateTransform(sign*21+7*wave);
                g.ScaleTransform(size/100,size/100);
                using var hook=new GraphicsPath();
                hook.AddBezier(-22,-27,-18,-50,26,-46,22,-21);
                hook.AddBezier(22,-21,20,-6,0,-7,0,10);
                int a=(int)(255*weight);
                void Stroke(Color color,float thick){
                    using var pen=new Pen(Color.FromArgb(a,color),thick){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
                    using var brush=new SolidBrush(pen.Color);
                    g.DrawPath(pen,hook);
                    g.FillEllipse(brush,-thick*.5f,37-thick*.5f,thick,thick);
                }
                Stroke(Color.FromArgb(67,40,58),26);
                Stroke(gold?Color.FromArgb(255,190,79):Color.FromArgb(206,149,255),14);
                g.Restore(state);
            }
            Mark(true);Mark(false);
        }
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
