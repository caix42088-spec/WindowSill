using System.Drawing.Drawing2D;
namespace WindowSill;

sealed partial class ChatWindow {
    sealed class SendButton:Button {
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            var rect=new Rectangle(1,1,Width-2,Height-2);
            using var path=Shape(rect,rect.Height/2);
            using var brush=new SolidBrush(!Enabled?Color.FromArgb(244,230,233):
                ClientRectangle.Contains(PointToClient(MousePosition))?Color.FromArgb(157,51,83):Berry);
            g.FillPath(brush,path);
            TextRenderer.DrawText(g,Text,Font,rect,Enabled?Color.White:Color.FromArgb(152,104,117),
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
            if(Focused)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(rect,-10,-5));
        }
    }
    internal void Outgoing(string text,string[] paths){
        Empty(false);
        foreach(string path in paths)log.FileCard(true,path);
        if(!string.IsNullOrWhiteSpace(text))log.Add(true,text);
    }
    internal void Incoming(string text){
        var links=new List<string>();
        string shown=ChatFiles.Render(text,path=>{
            // API responses may only refer back to files selected by this user.
            if(options.External&&!history.Contains(path,StringComparer.OrdinalIgnoreCase)&&!files.Contains(path,StringComparer.OrdinalIgnoreCase))
                return ChatFiles.Label(path);
            if(!File.Exists(path)){if(!options.External)Remember(path);return ChatFiles.Label(path);}
            Remember(path);links.Add(path);return "\u0001";
        });
        if(links.Count==0){Append(false,shown);return;}
        string[] parts=shown.Split('\u0001');
        if(parts.Length!=links.Count+1){Append(false,ChatFiles.DisplayText(text));return;}
        Empty(false);
        for(int i=0;i<parts.Length;i++){
            if(!string.IsNullOrWhiteSpace(parts[i]))log.Add(false,parts[i].Trim());
            if(i<links.Count)log.FileCard(false,links[i]);
        }
    }
    internal sealed class Feed:ScrollableControl {
        sealed record Bubble(bool Mine,string Body,Rectangle Initial,string? Path=null){
            public Rectangle Box=Initial;
            public ChatMedia.Preview? View;
            public bool Failed;
        }
        public Action<string,bool>? OpenFile;
        bool activeReply;
        string? active;
        double position;
        public bool LongAudio(string path)=>rows.Any(r=>r.Path==path&&r.View?.Seconds>=ChatMedia.InlineLimit);
        public void Playhead(string? path,double sec,bool reply=false){active=path;activeReply=reply;position=sec;Invalidate();}
        internal int Rendered=>rows.Count(b=>b.View!=null);
        public void FileCard(bool mine,string path){
            var row=new Bubble(mine,ChatFiles.Label(path),Rectangle.Empty,path);
            rows.Add(row);Fit(rows.Count-1,true);
            if(!ChatMedia.Media(path))return;
            _=Task.Run(async ()=>{
                ChatMedia.Preview? media=null;
                try{media=await ChatMedia.Load(path);}catch{}
                try{BeginInvoke(()=>{
                    int i=rows.FindIndex(b=>ReferenceEquals(b,row));
                    if(IsDisposed||i<0){media?.Picture?.Dispose();return;}
                    row.View=media;row.Failed=media==null;
                    Fit(i,AutoScrollMinSize.Height+AutoScrollPosition.Y<=Height+Px(32));
                });}catch(InvalidOperationException){media?.Picture?.Dispose();}
            });
        }
        readonly List<Bubble> rows=[];
        const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl;
        public int Count=>rows.Count;
        public string Transcript=>string.Join("",rows.Select(r=>r.Body+"\n\n"));
        public Feed(){
            DoubleBuffered=true;AutoScroll=true;BackColor=Cream;TabStop=false;AccessibleName="对话记录";
            SetStyle(ControlStyles.ResizeRedraw,true);
        }
        int Px(int n)=>(int)Math.Round(n*DeviceDpi/96d);
        public void Clear(){foreach(var row in rows)row.View?.Picture?.Dispose();rows.Clear();Fit(0,true);}
        protected override void Dispose(bool disposing){
            if(disposing){foreach(var row in rows)row.View?.Picture?.Dispose();rows.Clear();}
            base.Dispose(disposing);
        }
        public int Add(bool mine,string body){
            rows.Add(new(mine,body,Rectangle.Empty));Fit(rows.Count-1,true);return rows.Count-1;
        }
        public void Change(int i,string body){
            if(i<0||i>=rows.Count||rows[i].Body==body)return;
            rows[i]=rows[i] with {Body=body};
            Fit(i,AutoScrollMinSize.Height+AutoScrollPosition.Y<=Height+Px(30));
        }
        public void Remove(int i){if(i>=0&&i<rows.Count){rows[i].View?.Picture?.Dispose();rows.RemoveAt(i);Fit(i,true);}}
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);Fit(0,false);}
        bool arranging;
        void Fit(int start,bool follow){
            if(arranging||Width<80)return;
            arranging=true;
            try{
                int width=Width-SystemInformation.VerticalScrollBarWidth-Px(6);
                int y=start==0?Px(6):rows[start-1].Box.Bottom+Px(11);
                for(int i=start;i<rows.Count;i++){
                    var r=rows[i];
                    var size=TextRenderer.MeasureText(r.Body,Font,new Size(Math.Max(1,width-Px(71)),int.MaxValue),flags);
                    int w=Math.Min(width-Px(5),Math.Max(Px(40),size.Width+Px(26)));
                    Rectangle box=new(r.Mine?width-w:Px(4),y,w,Math.Max(Px(37),size.Height+Px(18)));
                    if(r.Path!=null){
                        w=Math.Min(width-Px(8),Px(ChatMedia.Audio(r.Path)?242:220));
                        int h=Px(46);
                        if(r.View?.Picture is Bitmap image){
                            double scale=Math.Min((w-Px(12))/(double)image.Width,Px(154)/(double)image.Height);
                            w=Math.Max(Px(85),(int)(image.Width*scale)+Px(12));
                            h=(int)(image.Height*scale)+Px(12);
                        }
                        box=new(r.Mine?width-w:Px(4),y,w,h);
                    }
                    r.Box=box;y=box.Bottom+Px(11);
                }
                AutoScrollMinSize=new(0,y);
                if(follow)AutoScrollPosition=new(0,y);
                Invalidate();
            }finally{arranging=false;}
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            using var paper=new SolidBrush(Color.White);using var pink=new SolidBrush(Color.FromArgb(251,224,231));
            using var edge=new Pen(Color.FromArgb(238,228,224));
            foreach(var r in rows){
                var box=r.Box;box.Offset(0,AutoScrollPosition.Y);
                if(!box.IntersectsWith(ClientRectangle))continue;
                using var shape=Shape(box,Px(15));
                g.FillPath(r.Mine?pink:paper,shape);
                if(!r.Mine)g.DrawPath(edge,shape);
                if(r.Path!=null){Card(g,r,box);continue;}
                var content=Rectangle.Inflate(box,-Px(12),-Px(8));
                TextRenderer.DrawText(g,r.Body,Font,content,Ink,flags|TextFormatFlags.VerticalCenter);
            }
        }
        void Card(Graphics g,Bubble r,Rectangle box){
            string path=r.Path!;
            if(r.View?.Picture is Bitmap image){
                var area=Rectangle.Inflate(box,-Px(6),-Px(6));
                area.Width=Math.Min(area.Width,Math.Max(1,(int)(area.Height*(double)image.Width/image.Height)));
                area.X=box.X+(box.Width-area.Width)/2;
                var saved=g.Save();
                using(var clip=Shape(Rectangle.Inflate(box,-Px(5),-Px(5)),Px(11)))g.SetClip(clip,CombineMode.Intersect);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(image,area);g.Restore(saved);
                if(ChatMedia.Video(path)){
                    int x=box.X+box.Width/2,y=box.Y+box.Height/2;
                    using var shade=new SolidBrush(Color.FromArgb(168,43,35,44));
                    g.FillEllipse(shade,x-Px(18),y-Px(18),Px(36),Px(36));
                    g.FillPolygon(Brushes.White,new Point[]{new(x-Px(4),y-Px(8)),new(x+Px(8),y),new(x-Px(4),y+Px(8))});
                }
                return;
            }
            if(r.View?.Peaks is {} peaks){
                bool playing=active==path&&activeReply==!r.Mine;
                TextRenderer.DrawText(g,playing?"■":"▶",Font,new Rectangle(box.X+Px(9),box.Y,Px(24),box.Height),Berry,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
                ChatMedia.Draw(g,new Rectangle(box.X+Px(36),box.Y+Px(8),box.Width-Px(95),box.Height-Px(16)),peaks,
                    playing?(float)(position/r.View.Seconds):0);
                TextRenderer.DrawText(g,ChatMedia.Time(playing?position:r.View.Seconds),Font,new Rectangle(box.Right-Px(55),box.Y,Px(52),box.Height),Berry,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
                return;
            }
            var label=ChatMedia.Media(path)&&!r.Failed?"正在载入预览…":System.IO.Path.GetFileName(path);
            TextRenderer.DrawText(g,label,Font,Rectangle.Inflate(box,-Px(11),0),Ink,TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.PathEllipsis);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            Cursor=rows.Any(b=>b.Path!=null&&b.Box.Contains(e.X,e.Y-AutoScrollPosition.Y))?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);
            var item=rows.Find(r=>r.Box.Contains(e.X,e.Y-AutoScrollPosition.Y));
            if(item?.Path is string file&&e.Button==MouseButtons.Left){OpenFile?.Invoke(file,!item.Mine);return;}
            if(item==null||e.Button!=MouseButtons.Right)return;
            var menu=new ContextMenuStrip();
            if(item.Path is string path){
                menu.Items.Add("在文件夹中显示",null,(_,_)=>{try{ChatFiles.Reveal(path);}catch{}});
                menu.Items.Add("复制路径",null,(_,_)=>{try{Clipboard.SetText(path);}catch{}});
            }
            menu.Items.Add("复制消息",null,(_,_)=>{try{Clipboard.SetText(item.Body);}catch(System.Runtime.InteropServices.ExternalException){}});
            menu.Items.Add("查看与选取文字",null,(_,_)=>{
                using var view=new Form{Text="消息正文",Size=new(530,440),StartPosition=FormStartPosition.CenterParent,TopMost=true};
                view.Controls.Add(new RichTextBox{ReadOnly=true,Font=Font,BackColor=Color.White,Text=item.Body,DetectUrls=false,Dock=DockStyle.Fill});
                view.ShowDialog(this);
            });
            menu.Closed+=(_,_)=>BeginInvoke(()=>menu.Dispose());
            menu.Show(this,e.Location);
        }
    }
}
