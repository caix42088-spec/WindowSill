using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace WindowSill;

// Built-in sparrow. The renderer and the interaction anchors share the same head transform.
sealed class Seed(bool mini)
{
    public readonly Dictionary<string,float> Values = new();
    float P(string key, float fallback = 0) => Values.GetValueOrDefault("Param" + key, fallback);
    Matrix Pose()
    {
        var m = new Matrix();
        m.Translate(P("AngleX") * 1.7f, -P("AngleY") * .85f - 25 * P("Bounce") - 11 * P("Breath"));
        m.RotateAt(P("AngleZ") * .68f, new PointF(0, 680));
        return m;
    }

    public Vector2 Anchor(string id)
    {
        PointF[] points = [id switch {
            "Pin" => new(271, 348),
            "RougeR" => new(-305, 750), "RougeL" => new(305, 750),
            "LimbusR" or "ScleraR" => new(-190, 625), _ => new(190, 625)
        }];
        using var pose = Pose();
        pose.TransformPoints(points);
        return new(points[0].X + 700, points[0].Y);
    }

    public unsafe void Draw(uint[] pixels, int w, int h, float scale, float centerX, float top)
    {
        fixed (uint* ptr = pixels)
        {
            using var bitmap = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, (nint)ptr);
            using var g = Graphics.FromImage(bitmap);
            g.TranslateTransform(centerX, top);
            g.ScaleTransform(scale, scale);
            Paint(g);
        }
    }

    public static Bitmap Preview(int n)
    {
        var bitmap = new Bitmap(n, n);
        using var g = Graphics.FromImage(bitmap);
        g.TranslateTransform(n / 2f, 0);
        g.ScaleTransform(n / 1400f, n / 1400f);
        new Seed(true).Paint(g);
        return bitmap;
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
    public static Icon IconForPet()
    {
        using var bitmap = Preview(64);
        var handle = bitmap.GetHicon();
        try { using var icon = Icon.FromHandle(handle); return (Icon)icon.Clone(); }
        finally { DestroyIcon(handle); }
    }

    void Paint(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool night = P("Night") > .5f;
        Color Ink(int hex) => Color.FromArgb(255, Color.FromArgb(hex));
        using var outline = new Pen(Ink(0x502d39), 21) { LineJoin = LineJoin.Round };
        using var pen = new Pen(outline.Color, 15) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var coat = new LinearGradientBrush(new Point(0, 180), new Point(0, 1280),
            Ink(night ? 0xafa2ed : 0xffdf83), Ink(night ? 0x645790 : 0xe48340));
        int scarf = mini ? 0x39b7ad : 0xeb667b;
        void Oval(int color, float x, float y, float rx, float ry, bool edge = false)
        {
            using var fill = new SolidBrush(Ink(color));
            g.FillEllipse(fill, x-rx, y-ry, 2*rx, 2*ry);
            if (edge) g.DrawEllipse(outline, x-rx, y-ry, 2*rx, 2*ry);
        }
        void Shape(int color, params PointF[] points)
        {
            using var path = new GraphicsPath();
            path.AddBeziers(points);
            path.CloseFigure();
            using var fill = new SolidBrush(Ink(color));
            g.FillPath(color == 0 ? coat : fill, path);
            g.DrawPath(outline, path);
        }
        void Star(float x, float y, float r)
        {
            if (r < 8) return;
            var pts = new PointF[10];
            for (int i=0; i<10; i++) {
                float a = i*MathF.PI/5 - .13f, len = i%2==0 ? r : .55f*r;
                pts[i] = new(x+MathF.Sin(a)*len, y-MathF.Cos(a)*len);
            }
            using var fill = new SolidBrush(Ink(0xffed80));
            g.FillPolygon(fill,pts);
            g.DrawPolygon(pen,pts);
        }
        foreach (int s in new[]{-1,1}) Oval(0xffab43, s*182, 1254, 115, 56, true);
        var body = g.Save();
        g.TranslateTransform(P("BodyAngleX")*2, -24*P("Bounce"));
        Shape(0, new(0,730), new(-480,720), new(-645,1260), new(0,1260),
            new(645,1260), new(480,720), new(0,730));
        Oval(0xffefcf, 0, 1075, 270, 163);
        Shape(scarf, new(210,942),new(320,955),new(510,1100),new(465,1180),
            new(260,1170),new(240,1050),new(210,942));
        foreach (int s in new[]{-1,1}) {
            var arm = g.Save();
            g.ScaleTransform(s,1);
            g.TranslateTransform(342,935);
            g.RotateTransform(s < 0 ? -94*P("Wave") : -13*P("Puff"));
            Shape(0, new(-55,-80),new(100,-126),new(233,130),new(136,183),
                new(23,214),new(-89,40),new(-55,-80));
            g.Restore(arm);
        }
        Oval(scarf,0,909,382,126,true);
        Oval(0xffc140,0,1043,53,53,true);
        g.DrawLine(pen,0,1060,0,1080);
        g.Restore(body);

        using var pose = Pose();
        g.MultiplyTransform(pose);
        var tuft = g.Save();
        g.TranslateTransform(0,233);
        g.RotateTransform(P("Leaf")*13);
        Shape(0x72c895,new(0,0), new(-150,-10),new(-180,-142),new(-165,-157),
            new(-80,-158),new(1,-117),new(0,0));
        Shape(0xacf0a6,new(-5,0), new(0,-145),new(157,-142),new(184,-128),
            new(171,-11),new(59,-13),new(-5,0));
        g.Restore(tuft);
        float w = 526 + 23*P("Puff");
        Shape(0,new(0,195),new(-350,185),new(-w,412),new(-w,670),
            new(-w,900),new(-309,961),new(0,961),
            new(309,961),new(w,900),new(w,670),new(w,412),new(350,185),new(0,195));
        for (int s=-1;s<=1;s+=2) {
            Oval(0xfff4d7,s*197,683,266,227);
            Oval(0xfff4d7,s*93,780,200,141);
            Oval(0xff9a87,s*305,750,78+P("Cheek")*18,39+P("Cheek")*12);
            float x=s*190, y=625;
            float open=Math.Clamp(P(s<0?"EyeROpen":"EyeLOpen",1),0,1.16f);
            if(open<.15f) g.DrawBezier(pen,x-61,y+14,x-28,y-41,x+28,y-41,x+61,y+14);
            else {
                x+=32*P("EyeBallX"); y-=21*P("EyeBallY");
                Oval(0x43283a,x,y,56,79*open);
                Oval(0x985355,x,y+44*open,31,17*open);
                Oval(0xffffff,x-15,y-29*open,17,18*open);
                Oval(0xffedb4,x+23,y+14*open,8,8*open);
            }
            float brow=455-34*P(s<0?"BrowRY":"BrowLY");
            g.DrawBezier(pen,s*135,brow+23*P("BrowForm"),s*165,brow-17,s*202,brow-18,s*226,brow);
            float tear=Math.Clamp(P("Tear"),0,1);
            if(tear>.1f) Oval(0x7fd5ff,s*225,704+tear*50,29*tear,52*tear);
        }
        Star(271,348,71);
        Star(-523,292,90*P("Spark"));
        Star(517,408,66*P("Spark"));
        if(P("Sweat")>.2f) Oval(0x9adeff,-409,429,30,56*P("Sweat"),true);
        float mouth=Math.Clamp(P("MouthOpenY"),0,1);
        float width=82+17*P("MouthForm")-10*P("MouthRound");
        if(mouth>.04f) {
            Oval(0x782d44,0,710+49*mouth,width*.82f,24+71*mouth,true);
            Oval(0xff8580,0,718+92*mouth,width*.52f,27*mouth);
        }
        Shape(0xffb342,new(-width,686),new(-58,633),new(58,633),new(width,686),
            new(38,741),new(-38,741),new(-width,686));
    }
}
