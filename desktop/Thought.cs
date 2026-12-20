using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Text.Json;

namespace WindowSill;
enum Page { Compact, Week, Split }
sealed class Thought : Overlay {
    public const int DesignWidth=336;
    public static int DesignHeight(Page p)=>p==Page.Compact?220:498;
    public static Size Measure(float scale,Page mode)=>new((int)Math.Round(DesignWidth*scale),(int)Math.Round(DesignHeight(mode)*scale));
    public static Point Above(Rectangle pet,Size card,float scale,bool mini,bool flip){
        int gap=(int)Math.Round(60*scale);
        int x=flip?pet.Left+(int)(pet.Width*.45f)-gap:pet.Left+(int)(pet.Width*.55f)-card.Width+gap;
        // Leave room for the highest swept tip of the ahoge in both rigs.
        int y=pet.Top-card.Height+(int)(pet.Height*(mini?.021f:.037f));
        return new Point(x,y);
    }
    static Color Palette(string code)=>ColorTranslator.FromHtml("#"+code);
    static readonly Color Ink=Palette("45283D"),Berry=Palette("A44466"),Blush=Palette("CA7184"),Dim=Palette("826879"),
        Soft=Palette("EFE0D8"),Gold=Palette("D3924F"),Honey=Palette("FDEBCB"),White=Palette("FFFDFB");
    const string FontName="Microsoft YaHei UI";
    static GraphicsPath Round(float x,float y,float w,float h,float r){
        r=Math.Min(Math.Min(w,h)/2,r);
        var a=new GraphicsPath();
        if(r<.5f){a.AddRectangle(new RectangleF(x,y,w,h));return a;}
        a.AddArc(x,y,2*r,2*r,180,90);a.AddArc(x+w-2*r,y,2*r,2*r,270,90);
        a.AddArc(x+w-2*r,y+h-2*r,2*r,2*r,0,90);a.AddArc(x,y+h-2*r,2*r,2*r,90,90);
        a.CloseFigure();return a;
    }
    public static Bitmap PaintCard(Reading? r,float scale,Page page,bool flipped=false){
        var dim=Measure(scale,page);
        var b=new Bitmap(dim.Width,dim.Height,PixelFormat.Format32bppPArgb);
        using var g=Graphics.FromImage(b);
        g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(scale,scale);
        int height=DesignHeight(page)-23;
        void Box(Color col,float x,float y,float w,float h,float radius=0){
            using var p=Round(x,y,w,h,radius);using var solid=new SolidBrush(col);g.FillPath(solid,p);
        }
        void Line(Color col,float x1,float y1,float x2,float y2,float weight=1){
            using var pen=new Pen(col,weight){StartCap=LineCap.Round,EndCap=LineCap.Round};g.DrawLine(pen,x1,y1,x2,y2);
        }
        float Text(string label,float x,float y,float size,Color col,bool bold=false,int align=0,float limit=0,bool digits=false){
            string family=digits?"Segoe UI":FontName;
            var style=bold?FontStyle.Bold:FontStyle.Regular;
            using var pen=new SolidBrush(col);using var fmt=(StringFormat)StringFormat.GenericTypographic.Clone();
            fmt.Alignment=align switch{1=>StringAlignment.Center,2=>StringAlignment.Far,_=>StringAlignment.Near};
            fmt.LineAlignment=StringAlignment.Center;fmt.FormatFlags|=StringFormatFlags.NoWrap;
            using var initial=new Font(family,size,style,GraphicsUnit.Pixel);
            float w=g.MeasureString(label,initial,1000,fmt).Width;
            float final=limit>0&&w>limit?size*limit/w:size;
            using var font=new Font(family,final,style,GraphicsUnit.Pixel);
            g.DrawString(label,font,pen,new PointF(x,y),fmt);
            return w*(final/size);
        }
        void Gem(float cx,float cy,float h,Color color){
            using var pen=new SolidBrush(color);float s=h/4.8f;
            g.FillPolygon(pen,new PointF[]{new(cx,cy-h),new(cx+s,cy-s),new(cx+h*.75f,cy),new(cx+s,cy+s),new(cx,cy+h),new(cx-s,cy+s),new(cx-.75f*h,cy),new(cx-s,cy-s)});
        }
        void Triangle(float x,float y){
            using var shape=new GraphicsPath();
            shape.AddPolygon(new PointF[]{new(x-9,y-6.5f),new(x+9,y-6.5f),new(x,y+9.5f)});
            using var fill=new SolidBrush(Honey);using var edge=new Pen(Ink,2.1f){LineJoin=LineJoin.Round};
            g.FillPath(fill,shape);g.DrawPath(edge,shape);
            using var gem=new SolidBrush(Berry);g.FillPolygon(gem,new PointF[]{new(x-4,y-3),new(x+4,y-3),new(x,y+4.5f)});
        }
        for(int i=7;i>=1;i--)Box(Color.FromArgb(5,Ink),8-i*.65f,8-i*.32f,320+i*1.3f,height+i*.94f,25+i*.67f);
        using(var main=Round(8,5,320,height,24))
        using(var color=new LinearGradientBrush(new Point(0,0),new Point(332,height+20),Palette("FFF8E9"),White))
        using(var line=new Pen(Palette("E9C2A4"),1.25f)){
            g.FillPath(color,main);g.DrawPath(line,main);
        }
        float tail=flipped?63:273;
        Gem(tail,height+9,7,Gold);Gem(tail+(flipped?-10:10),height+15,3.8f,Blush);
        // Header, plan, and the small independent close button.
        Triangle(37,30);Text("用量手账",55,29,15,Ink,true);
        string plan=r?.Plan??"Codex";
        Box(Honey,213,18,69,23,10);Text(plan,247.5f,29,12,Ink,true,1,59,true);
        Line(Dim,302,25,311,34,1.65f);Line(Dim,302,34,311,25,1.65f);
        var w=r?.Main;
        string pct=w==null?"—":w.Remaining.ToString("0.#",CultureInfo.InvariantCulture);
        float width=Text(pct,27,77,44,Berry,true,0,92,true);
        if(w!=null)Text("%",30+width,84,20,Berry,true,0,25,true);
        string title=w!=null?w.Label+"剩余":r?.Ready==true?"等待额度更新":"读取本机额度";
        Text(title,151,64,14,Ink,true,0,145);
        if(r?.Stale==true&&w!=null)Text("快照",305,64,11,Dim,false,2);
        Text(w!=null?r!.Reset:"有新记录时自动更新",151,87,12.2f,Dim,false,0,159);
        Box(Palette("F1E0D9"),28,109,279,6,3);
        if(w!=null){
            float fill=(float)(279*Math.Clamp(w.Remaining,0,100)/100);
            if(fill>.4f){
                using var progress=Round(28,109,fill,6,3);
                using var gradient=new LinearGradientBrush(new PointF(28,109),new PointF(28+Math.Max(fill,1),109),Berry,Gold);
                g.FillPath(gradient,progress);
                Gem(28+fill,112,8.2f,Gold);Gem(28+fill,112,4,White);
            }
        }
        Text("今日 Tokens",28,137,12.1f,Dim);
        Text("API 等值 · 美元",160,137,12.1f,Dim);
        Line(Soft,145,132,145,172);
        Text(r?.Total??"汇总中",28,161,19,Ink,true,0,111);
        Text(r?.Money??"…",160,161,20,Ink,true,0,134,true);
        bool expanded=page!=Page.Compact;
        if(!expanded){
            if(r?.Incomplete==true)Text("有部分记录未计入",28,186,11,Berry);
            else if(r?.Today.Models.FirstOrDefault() is ModelDay top)Text(top.Name=="其他模型"?top.Name:"GPT-"+top.Name,28,186,11.3f,Dim,false,0,143,true);
            else Text("本地记录",28,186,11,Dim);
            Text("查看明细",284,185,12,Berry,true,2);
            Line(Berry,292,183,297,188,1.6f);Line(Berry,297,188,302,183,1.6f);
            return b;
        }
        Line(Soft,27,185,308,185);
        bool week=page==Page.Week;
        Box(Palette("F5ECE6"),26,196,221,34,12);
        Box(Ink,week?28:136,198,109,30,10);
        Text("近七天",82,213,13,week?White:Dim,week,1);
        Text("今日明细",190,213,13,week?Dim:White,!week,1);
        Text("收起",284,213,12,Berry,true,2);
        Line(Berry,292,215,297,210,1.6f);Line(Berry,297,210,302,215,1.6f);
        if(r==null||!r.Ready)Text("正在读取本机记录…",168,344,15,Dim,false,1);
        else if(week){
            Text("日期",29,249,12,Dim);Text("Tokens",196,249,12,Dim,false,2);Text("API 等值",306,249,12,Dim,false,2);
            long high=Math.Max(1,r.Days.Max(d=>d.Tokens));
            int y=272,i=0;
            foreach(var day in r.Days.Take(7)){
                bool current=i++==0;
                Text(current?"今天":day.Label,29,y,12.6f,current?Berry:Dim,current,0,46);
                float amount=52f*day.Tokens/high;
                Box(Soft,76,y-2.3f,52,4.6f,2.3f);
                if(amount>.4f)Box(current?Berry:Gold,76,y-2.3f,amount,4.6f,2.3f);
                Text(day.Requests>0?day.Total:"—",200,y,13.1f,Ink,current,2,65);
                Text(day.Money,306,y,14f,Ink,current,2,100,true);
                y+=24;
            }
            var rows=r.Days.Where(d=>d.Requests>0).ToArray();
            bool partial=rows.Any(d=>d.Coverage<.9999999);
            Line(Soft,28,431,307,431);
            Text("七日合计",28,445,12.5f,Ink,true);
            Text(Pricing.Pretty(rows.Sum(d=>d.Tokens)),199,445,13.5f,Ink,true,2,104);
            Text(rows.Any(d=>d.Amount!=null)?Pricing.Dollar(rows.Sum(d=>d.Amount??0),partial):"—",306,445,14.3f,Berry,true,2,99,true);
            Text(partial?"* 已定价部分合计，未计入未知模型":"按本机请求估算，实际扣费以账户为准",168,466,11,Dim,false,1,275);
        }else{
            var day=r.Today;
            int y=249;
            foreach(var entry in day.Models.Take(2)){
                Text(entry.Name=="其他模型"?entry.Name:"GPT-"+entry.Name,29,y,13,Ink,true,0,158);
                Text(entry.Money,305,y,14,Berry,true,2,104,true);
                y+=22;
            }
            if(day.Models.Length==0)Text("今天暂无用量",29,249,13,Dim);
            if(day.Models.Length>2)Text($"+{day.Models.Length-2}",186,271,11,Dim);
            Line(Soft,28,287,307,287);
            void Row(string caption,string val,int position,bool accent=false){
                Text(caption,29,position,12.6f,Dim);
                Text(val,305,position,13.6f,accent?Berry:Ink,accent,2,170);
            }
            Row("未缓存输入",day.Counts.Plain.ToString("N0"),305);
            Row("缓存命中",day.Counts.Cached.ToString("N0"),328);
            Row("缓存写入",day.Counts.Written.ToString("N0"),351);
            Row("输出（含推理）",day.Counts.Output.ToString("N0"),374);
            Row("请求次数",$"{day.Requests:N0} 次",397);
            Row("计价覆盖率",$"{day.Coverage:P1}",420,true);
            Line(Soft,28,434,307,434);
            Text($"长上下文 {day.Models.Sum(m=>m.LongCalls):N0} 次    ·    快速模式 {day.Models.Sum(m=>m.FastCalls):N0} 次",168,450,11.7f,Dim,false,1,275);
            Text(r.Incomplete?"部分记录未计入":"以独立请求计价，缓存和推理只计一次",168,467,11,Dim,false,1,275);
        }
        return b;
    }
    public int ReportMinute=-1;
    float lastScale;
    Reading? lastData;
    Page lastPage;bool lastFlip;
    Bitmap? face,frame;
    CardPose lastPose;
    // Render a cached page around the two tiny gold stars at the speech tail.
    // Only its progress-bar reflection is drawn on top, so values always stay true.
    internal static void Animate(Bitmap dest,Bitmap source,Reading? r,float scale,Page page,bool flip,CardPose pose){
        using var g=Graphics.FromImage(dest);
        g.Clear(Color.Transparent);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        var anchor=pose.Anchor(flip,scale,page);
        float z=pose.Zoom;
        g.TranslateTransform(anchor.X*(1-z),anchor.Y*(1-z));
        g.ScaleTransform(z,z);
        if(z==1)g.DrawImageUnscaled(source,0,0);
        else {
            using var edge=new ImageAttributes();
            edge.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(source,new Rectangle(0,0,source.Width,source.Height),0,0,source.Width,source.Height,GraphicsUnit.Pixel,edge);
        }
        if(pose.Shine is <=0 or >=1||r?.Main==null)return;
        g.ScaleTransform(scale,scale);
        float fill=(float)(279*Math.Clamp(r.Main.Remaining,0,100)/100);
        if(fill<1)return;
        float u=pose.Shine;
        float tick=Math.Min(1,u/.71f);
        float cx=28+fill*(1-(1-tick)*(1-tick));
        float fade=MathF.Sin(MathF.PI*u);
        using(var track=Round(28,109,fill,6,3)){
            var before=g.Save();g.SetClip(track);
            using var spark=new LinearGradientBrush(new PointF(cx-26,112),new PointF(cx+26,112),Color.Transparent,Color.Transparent);
            spark.InterpolationColors=new ColorBlend{Positions=[0,.5f,1],Colors=[Color.FromArgb(0,White),Color.FromArgb((int)(221*fade),White),Color.FromArgb(0,White)]};
            g.FillRectangle(spark,cx-26,109,52,6);g.Restore(before);
        }
        void Glitter(float x,float y,float radius,Color hue){
            if(radius<.2f)return;
            using var brush=new SolidBrush(Color.FromArgb((int)(252*fade),hue));
            float h=radius,w=.72f*h,d=.23f*h;
            g.FillPolygon(brush,new PointF[]{new(x,y-h),new(x+d,y-d),new(x+w,y),new(x+d,y+d),new(x,y+h),new(x-d,y+d),new(x-w,y),new(x-d,y-d)});
        }
        Glitter(cx,112,6.7f*fade,White);
        if(u>.47f){
            float p=(u-.47f)/.53f,wing=MathF.Sin(MathF.PI*p);
            float sign=fill>250?-1:1;
            Glitter(28+fill+sign*(5+7*p),108-5*p,4.7f*wing,Gold);
            Glitter(28+fill-sign*(6+6*p),117+3*p,3.2f*wing,Blush);
        }
    }
    public void Place(Reading? r,float scale,Page page,bool flip,Point location,CardPose pose,bool invisibleTest=false){
        int minute=(int)(DateTimeOffset.Now.ToUnixTimeSeconds()/60);
        bool dirty=face==null||!ReferenceEquals(r,lastData)||lastPage!=page||lastScale!=scale||lastFlip!=flip||ReportMinute!=minute;
        if(dirty){
            lastScale=scale;lastPage=page;lastData=r;lastFlip=flip;ReportMinute=minute;
            face?.Dispose();face=PaintCard(r,scale,page,flip);
        }
        if(dirty||lastPose!=pose||!Visible){
            lastPose=pose;
            var source=face!;
            if(!pose.Settled){
                if(frame==null||frame.Size!=source.Size){
                    frame?.Dispose();frame=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppPArgb);
                }
                Animate(frame,source,r,scale,page,flip,pose);source=frame;
            }
            ShowArt(source,location,invisibleTest?(byte)0:pose.Alpha);
        }else if(Location!=location)Location=location;
    }
    public Page? ClickAt(Point point){
        var anchor=lastPose.Anchor(lastFlip,lastScale,lastPage);
        float x=(anchor.X+(point.X-anchor.X)/lastPose.Zoom)/Math.Max(.1f,lastScale);
        float y=(anchor.Y+(point.Y-anchor.Y)/lastPose.Zoom)/Math.Max(.1f,lastScale);
        if(x>282&&y<52)return null;
        if(lastPage==Page.Compact)return y>165&&x>=170?Page.Week:null;
        if(y>=190&&y<=237)return x>250?Page.Compact:x<136?Page.Week:Page.Split;
        return null;
    }
    protected override void Dispose(bool disposing){
        if(disposing){face?.Dispose();frame?.Dispose();face=frame=null;}
        base.Dispose(disposing);
    }
    internal static Reading Example(){
            var data=Enumerable.Range(0,7).Select(i=>{
                long n=new int[]{6,4,3,7,2,5,3}[i];
                Units u=new(38456000*n,36312300*n,0,176238*n,38632238*n);
                return LedgerDay.Sum(20261220-i,[new Bucket{Date=20261220-i,Counts=u,Model="gpt-6.3-astra",Requests=(int)n*161}]);
            }).ToArray();
            var now=DateTimeOffset.Now;
            return new(data,new("Pro 100",[new Window("周额度",86,now.AddDays(6.35).ToUnixTimeMilliseconds())],now.ToUnixTimeMilliseconds()),true,0,0,now.ToUnixTimeMilliseconds());
    }
    public static int Preview(bool actual){
        Directory.CreateDirectory("qa");
        Reading? r=actual?JsonSerializer.Deserialize<Reading>(File.ReadAllText("qa/native-usage.json")):Example();
        foreach(var mode in Enum.GetValues<Page>()){
            using var card=PaintCard(r,1.5f,mode);
            card.Save($"qa/{(actual?"live":"example")}-{mode}.png",ImageFormat.Png);
        }
        if(!actual&&r!=null){
            foreach(var percent in new double[]{0,5.5,100}){
                var q=r.Quota! with{Windows=[new Window("5 小时",percent,null)]};
                using var card=PaintCard(r with{Quota=q},1,Page.Compact);
                card.Save("qa/compact-"+percent.ToString(CultureInfo.InvariantCulture)+".png",ImageFormat.Png);
            }
        }
        return 0;
    }
}
