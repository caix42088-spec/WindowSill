using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
namespace WindowSill;

// Off-screen demonstration of the same card, model, poses and PCM samples used on the desktop.
// Only fixture billing data is allowed in this video.
static class ChimePreview {
    const int W=880,H=1040,Fps=60,Frames=258,Open=34,Close=193;
    const float Scale=1.8f;
    static readonly Rectangle Pet=new(279,505,522,454);
    static readonly Color Ink=Color.FromArgb(76,42,64),Rose=Color.FromArgb(157,72,98),Gold=Color.FromArgb(207,137,59);
    static void Mix(string file,int length,int open,int close){
        var pcm=new short[length*Chime.Rate/Fps*2];
        foreach(var pair in new[]{(open,true),(close,false)})
            Chime.Samples(pair.Item2,55).CopyTo(pcm,pair.Item1*Chime.Rate/Fps*2);
        using var b=new BinaryWriter(File.Create(file));
        int bytes=pcm.Length*2;
        b.Write("RIFF"u8);b.Write(36+bytes);b.Write("WAVEfmt "u8);b.Write(16);
        b.Write((ushort)1);b.Write((ushort)2);b.Write(Chime.Rate);b.Write(Chime.Rate*4);
        b.Write((ushort)4);b.Write((ushort)16);b.Write("data"u8);b.Write(bytes);
        b.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm.AsSpan()));
    }
    static void Title(Graphics g,string str,string font,float size,float x,float y,Color color,StringAlignment align=StringAlignment.Near){
        using var face=new Font(font,size,FontStyle.Regular,GraphicsUnit.Pixel);
        using var ink=new SolidBrush(color);
        using var sf=new StringFormat{Alignment=align,LineAlignment=StringAlignment.Center};
        g.DrawString(str,face,ink,x,y,sf);
    }
    static void Spark(Graphics g,float x,float y,float size,Color color){
        using var fill=new SolidBrush(color);float d=size*.2f,a=size*.69f;
        g.FillPolygon(fill,new PointF[]{new(x,y-size),new(x+d,y-d),new(x+a,y),new(x+d,y+d),new(x,y+size),new(x-d,y+d),new(x-a,y),new(x-d,y-d)});
    }
    static Bitmap Set(){
        var b=new Bitmap(W,H,PixelFormat.Format32bppPArgb);
        using var g=Graphics.FromImage(b);
        g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using var color=new LinearGradientBrush(new Point(0,0),new Point(W,H),Color.FromArgb(255,247,226),Color.FromArgb(246,211,213));
        g.FillRectangle(color,0,0,W,H);
        using var spot=new GraphicsPath();spot.AddEllipse(-421,-65,1550,1610);
        using var light=new PathGradientBrush(spot){CenterColor=Color.FromArgb(238,255,255,253),SurroundColors=[Color.FromArgb(0,255,254,240)]};
        g.FillPath(light,spot);
        using var hair=new Pen(Color.FromArgb(125,206,151,118),1.3f);
        g.DrawLine(hair,54,91,W-54,91);g.DrawLine(hair,54,962,W-54,962);
        Title(g,"诗岸 CLAY","STZhongsong",33,50,53,Ink);
        Title(g,"W I N D O W S I L L","Georgia",17,248,56,Rose);
        Title(g,"用量手账  /  示例数据","Microsoft YaHei UI",19,826,55,Ink,StringAlignment.Far);
        Title(g,"左键查看剩余额度，再点一次收起","Microsoft YaHei UI",21,W/2,996,Ink,StringAlignment.Center);
        Spark(g,248,996,8,Gold);Spark(g,632,996,8,Gold);
        using var shade=new GraphicsPath();shade.AddEllipse(349,915,384,42);
        using var shadow=new PathGradientBrush(shade){CenterColor=Color.FromArgb(53,150,73,77),SurroundColors=[Color.FromArgb(0,158,69,67)]};
        g.FillPath(shadow,shade);
        foreach(var (x,y,r) in new[]{(129,637,14),(166,671,6),(78,845,7),(277,859,12),(831,395,10),(764,247,6),(784,221,17),(750,558,8)})
            Spark(g,x,y,r,Color.FromArgb(167,Gold));
        return b;
    }
    static unsafe void Character(Graphics g,Stage stage){
        fixed(uint* pixels=stage.pixels){
            using var image=new Bitmap(stage.W,stage.H,stage.W*4,PixelFormat.Format32bppPArgb,(nint)pixels);
            g.DrawImageUnscaled(image,Pet.Location);
        }
    }
    static unsafe void Push(Stream writer,Bitmap b){
        var data=b.LockBits(new(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try{writer.Write(new ReadOnlySpan<byte>((void*)data.Scan0,W*H*4));}
        finally{b.UnlockBits(data);}
    }
    static void DrawCard(Graphics g,Bitmap card,Bitmap frame,Point pt,CardPose pose,Reading example){
        if(!pose.Visible)return;
        if(pose.Settled){g.DrawImageUnscaled(card,pt);return;}
        Thought.Animate(frame,card,example,Scale,Page.Compact,false,pose);
        using var attrs=new ImageAttributes();
        attrs.SetColorMatrix(new ColorMatrix{Matrix33=pose.Alpha/255f});
        g.DrawImage(frame,new Rectangle(pt,card.Size),0,0,card.Width,card.Height,GraphicsUnit.Pixel,attrs);
    }
    public static int Render(){
        Directory.CreateDirectory("preview");
        Mix("qa/chime-track.wav",Frames,Open+5,Close);
        Mix("preview/手账开合.wav",90,4,55);
        var example=Thought.Example();
        using var card=Thought.PaintCard(example,Scale,Page.Compact);
        var pt=Thought.Above(Pet,card.Size,Scale,true,false);
        using var layer=new Bitmap(card.Width,card.Height,PixelFormat.Format32bppPArgb);
        using var b=new Bitmap(W,H,PixelFormat.Format32bppPArgb);
        using var set=Set();using var stage=new Stage();stage.SetHardware(true);
        using var rig=new Core("models","ShianQ",1);
        var drive=new Motion(95);var motion=new CardMotion();
        string exe=Environment.GetEnvironmentVariable("WINDOWSILL_FFMPEG")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"ffmpeg","bin","ffmpeg.exe");
        var psi=new ProcessStartInfo(exe){UseShellExecute=false,RedirectStandardInput=true,CreateNoWindow=true};
        foreach(string a in new[]{"-y","-nostdin","-hide_banner","-loglevel","error","-f","rawvideo","-pixel_format","bgra","-video_size",$"{W}x{H}","-framerate",Fps.ToString(),"-i","pipe:0","-i","qa/chime-track.wav","-c:v","libx264","-threads","5","-pix_fmt","yuv420p","-crf","15","-preset","fast","-c:a","aac","-b:a","192k","-movflags","+faststart","qa/chime-preview.mp4"})
            psi.ArgumentList.Add(a);
        using var process=Process.Start(psi)!;
        try{
            var video=process.StandardInput.BaseStream;
            for(int i=-50;i<Frames;i++){
                float t=i/(float)Fps;
                if(i==Open||i==Close)motion.Set(i==Open,t,true);
                if(i==Open+5)drive.NoticeReceipt(true,MathF.Tanh((pt.X+94*Scale-Pet.X-stage.center.X)/(141*Scale)),MathF.Tanh((Pet.Y+stage.center.Y-pt.Y-77*Scale)/(164*Scale)));
                if(i==Close)drive.NoticeReceipt(false,0,0);
                drive.Step(rig,1f/Fps,Mood.Idle,-.15f+.18f*MathF.Sin(t*2),.08f*MathF.Cos(t*3),false,false);
                if(i<0)continue;
                stage.Paint(rig,drive,Pet.Width,Pet.Height);
                var pose=motion.At(t);
                using(var g=Graphics.FromImage(b)){
                    g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    g.DrawImageUnscaled(set,0,0);
                    if(i<Open||i>Close+9){
                        float f=Math.Clamp((i<Open?Open-i:i-Close-9)/6f,0,1);
                        Title(g,i<Close?"点一下，看看还剩多少":"收好啦","STZhongsong",44,410,302,Color.FromArgb((int)(238*f),Ink),StringAlignment.Center);
                        Spark(g,405,227,16,Color.FromArgb((int)(240*f),Gold));
                    }
                    Character(g,stage);
                    DrawCard(g,card,layer,pt,pose,example);
                    float pulse=(i-(i<Close?Open:Close))/20f;
                    if(pulse is >=0 and <1){
                        float radius=14+43*MathF.Sqrt(pulse);
                        using var ring=new Pen(Color.FromArgb((int)(241*(1-pulse)),Rose),3.7f);
                        g.DrawEllipse(ring,714-radius,767-radius,radius*2,radius*2);
                    }
                }
                if(i is 0 or 38 or 50 or 60 or 94 or 197 or 214)b.Save($"qa/chime-{i:D3}.png",ImageFormat.Png);
                Push(video,b);
            }
        }finally{
            process.StandardInput.Close();
            if(!process.WaitForExit(30000)||process.ExitCode!=0)throw new IOException("FFmpeg 未能完成手账演示");
        }
        File.Copy("qa/chime-preview.mp4","preview/手账开合.mp4",true);
        Console.WriteLine($"{Frames} frames at {Fps} fps, {stage.Backend}");
        return 0;
    }
}
