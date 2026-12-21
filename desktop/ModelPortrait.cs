using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace WindowSill;

// A model pack can map the same artwork into both size slots. Frame the
// face by the model's actual canvas and eyes, not by the requested slot.
sealed class ModelPortrait : IDisposable {
    public readonly Bitmap Face=new(112,112,PixelFormat.Format32bppPArgb);
    public readonly Bitmap Welcome=new(228,202,PixelFormat.Format32bppPArgb);
    public readonly Icon Icon;
    readonly float faceWidth;
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
    public ModelPortrait(Core model){
        faceWidth=model.size.Y*(model.size.X>model.size.Y?.60f:.32f);
        const int w=456,h=404;
        var pixels=new uint[w*h];
        float scale=Math.Min(w/model.size.X,h/model.size.Y);
        model.Render(pixels,w,h,scale,w/2,0);
        var eyes=(model.Locate("ScleraR")+model.Locate("ScleraL"))*.5f;
        eyes=eyes*scale+new Vector2(w/2-model.origin.X*scale,0);
        Draw(pixels,w,h,eyes,scale,true);
        var handle=Face.GetHicon();
        try { using var icon=Icon.FromHandle(handle);Icon=(Icon)icon.Clone(); }
        finally { DestroyIcon(handle); }
    }
    public void Update(Stage stage,bool welcome)=>
        Draw(stage.pixels,stage.W,stage.H,stage.center,stage.scale,welcome);
    unsafe void Draw(uint[] pixels,int w,int h,Vector2 eyes,float scale,bool welcome){
        fixed(uint* p=pixels){
            using var frame=new Bitmap(w,h,4*w,PixelFormat.Format32bppPArgb,(nint)p);
            if(welcome){
                using var g=Graphics.FromImage(Welcome);
                g.Clear(Color.Transparent);
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                float k=Math.Min((float)Welcome.Width/w,(float)Welcome.Height/h);
                g.DrawImage(frame,(Welcome.Width-w*k)/2,(Welcome.Height-h*k)/2,w*k,h*k);
            }
            using var face=Graphics.FromImage(Face);
            face.Clear(Color.Transparent);
            face.SmoothingMode=SmoothingMode.AntiAlias;
            using var background=new SolidBrush(Color.FromArgb(255,231,210));
            face.FillEllipse(background,1,1,110,110);
            using var circle=new GraphicsPath();
            circle.AddEllipse(2,2,108,108);
            face.SetClip(circle);
            face.InterpolationMode=InterpolationMode.HighQualityBilinear;
            float side=faceWidth*scale;
            face.DrawImage(frame,new RectangleF(0,0,Face.Width,Face.Height),
                new RectangleF(eyes.X-side*.5f,eyes.Y-side*.57f,side,side),GraphicsUnit.Pixel);
            face.ResetClip();
            using var ring=new Pen(Color.FromArgb(230,167,136),2);
            face.DrawEllipse(ring,2,2,108,108);
        }
    }
    public void Dispose(){Face.Dispose();Welcome.Dispose();Icon.Dispose();}
}
