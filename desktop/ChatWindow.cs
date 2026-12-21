using System.Drawing.Drawing2D;
namespace WindowSill;

sealed partial class ChatWindow : Form {
    static readonly Color Ink=Color.FromArgb(59,45,55),Berry=Color.FromArgb(178,69,100),
        Muted=Color.FromArgb(115,100,112),Cream=Color.FromArgb(255,249,246),Paper=Color.FromArgb(255,255,255);
    readonly Feed log=new();
    sealed class Composer:TextBox {
        public bool Composing {get;private set;}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x10D)Composing=true; // WM_IME_STARTCOMPOSITION
            if(m.Msg==0x10E||m.Msg==8)Composing=false;
            base.WndProc(ref m);
        }
    }
    readonly Composer entry=new(){Multiline=true,AcceptsReturn=true,BorderStyle=BorderStyle.None,BackColor=Color.White,
        ForeColor=Ink,MaxLength=6000,PlaceholderText="想聊点什么？",AccessibleName="发送消息",TabIndex=0};
    readonly Button send=new SendButton(){Text="发送",BackColor=Berry,ForeColor=Color.White,TabIndex=1,Enabled=false};
    readonly Button close=new(){Text="×",AccessibleName="收起聊天",TabIndex=2,BackColor=Cream,ForeColor=Ink};
    readonly Button forget=new(){Text="停止等待",TabIndex=3,BackColor=Cream,ForeColor=Berry,Visible=false};
    readonly Label hint=new(){Text="连接中…",AutoEllipsis=true,UseMnemonic=false,ForeColor=Muted,TextAlign=ContentAlignment.MiddleLeft};
    readonly Button gear=new(){Text="\uE713",BackColor=Cream,ForeColor=Muted,AccessibleName="聊天设置"};
    readonly Button mic=new(){Text="\uE720",BackColor=Paper,ForeColor=Muted,AccessibleName="录制语音"};
    readonly Label dot=new(){Text="●",ForeColor=Muted,TextAlign=ContentAlignment.MiddleCenter};
    readonly Label state=new(){UseMnemonic=false,BackColor=Paper,Text="连接中…",ForeColor=Muted,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
    readonly Label title=new(){Text=Core.UseCubism?"诗岸":"窗沿",ForeColor=Ink,TextAlign=ContentAlignment.MiddleLeft};
    readonly PictureBox portrait=new(){SizeMode=PictureBoxSizeMode.Zoom};
    readonly Label welcome=new(){Text="今天过得怎么样呀？",TextAlign=ContentAlignment.MiddleCenter,ForeColor=Muted,BackColor=Cream};
    readonly PictureBox hello=new(){SizeMode=PictureBoxSizeMode.Zoom,BackColor=Cream};
    readonly Font bold=new("Microsoft YaHei UI",10f,FontStyle.Bold),small=new("Microsoft YaHei UI",8.5f);
    IWindowChat api;
    readonly Action<Mood> mood;
    readonly System.Windows.Forms.Timer poll=new(){Interval=1600};
    bool posting,checking,reading;
    readonly List<string> tickets=[];
    string? pending=>tickets.FirstOrDefault();
    readonly Label progress=new(){BackColor=Cream,ForeColor=Muted,AutoEllipsis=true,Visible=false,UseMnemonic=false,
        TextAlign=ContentAlignment.MiddleLeft,AccessibleName="本轮进度"};
    long began;
    string? latest;
    bool showProgress;
    int misses;
    Rectangle chatZone;
    Point? grab;
    PointF? seat;
    public bool Waiting=>pending!=null||posting||recording!=null;
    public string Connection {get;private set;}="opening";
    ModelPortrait? modelPortrait;
    public ChatWindow(Action<Mood> mood,Icon icon,IWindowChat? client=null,ChatOptions? initial=null,ChatApi? transport=null,ModelPortrait? model=null){
        this.mood=mood;
        api=client??new ChatBridge();
        if(initial!=null)options=initial;
        else if(client==null)try{options=ChatOptions.Load();}catch{configError=true;}
        if(transport!=null)service=transport;
        Text="窗沿聊天";Icon=icon;
        StartPosition=FormStartPosition.Manual;
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
        DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
        BackColor=Cream;Font=new Font("Microsoft YaHei UI",10f);
        title.Font=new Font("Microsoft YaHei UI",12.5f,FontStyle.Bold);
        hint.Font=state.Font=forget.Font=dot.Font=small;
        gear.Font=mic.Font=new Font("Segoe MDL2 Assets",13f);
        tooltips.SetToolTip(gear,"聊天设置 · 选择对话、API 和流式输出");
        tooltips.SetToolTip(mic,"录制语音 · 最长 60 秒");
        UpdateTips();
        if(model!=null)SetPortrait(model);
        else {
            hello.Image=Seed.Preview(192);
            portrait.Image=icon.ToBitmap();
        }
        close.Font=new Font("Segoe UI",16f);
        send.Font=bold;
        foreach(var b in new[]{send,close,forget,gear,mic}){
            b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.Cursor=Cursors.Hand;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(250,232,234);
        }
        Controls.AddRange([title,portrait,state,log,entry,send,hint,close,forget,welcome,hello,gear,mic,dot]);
        WireFiles();
        progress.Font=small;Controls.Add(progress);progress.BringToFront();
        foreach(Control handle in new Control[]{title,hint,portrait,this}){
            if(handle!=this){
                handle.Cursor=Cursors.SizeAll;
                tooltips.SetToolTip(handle,"拖动聊天框 · 双击回到桌宠旁边");
            }
            handle.MouseDown+=(_,e)=>{
                if(e.Button!=MouseButtons.Left||handle==this&&e.Y>D(55))return;
                if(e.Clicks>1){seat=null;grab=null;return;}
                grab=PointToClient(handle.PointToScreen(e.Location));
                handle.Capture=true;
            };
            handle.MouseMove+=(_,e)=>{
                if(grab is not Point offset||!handle.Capture||!e.Button.HasFlag(MouseButtons.Left))return;
                MoveTo(handle.PointToScreen(e.Location)-new Size(offset));
            };
            handle.MouseCaptureChanged+=(_,_)=>{if(!handle.Capture)grab=null;};
            handle.MouseUp+=(_,_)=>{grab=null;handle.Capture=false;};
            handle.DoubleClick+=(_,_)=>{grab=null;seat=null;};
        }
        welcome.BringToFront();hello.BringToFront();
        hello.Click+=(_,_)=>entry.Focus();
        Empty(true);
        WireExtras();
        welcome.Click+=(_,_)=>entry.Focus();
        VisibleChanged+=(_,_)=>{if(Visible)PlaceControls();};
        ClientSize=new Size(D(394),D(450));
        PlaceControls();
        entry.TextChanged+=(_,_)=>RefreshInput();
        entry.KeyDown+=(_,e)=>{if(ChatKey(e.KeyData))e.SuppressKeyPress=true;};
        send.Click+=(_,_)=>Submit();
        close.Click+=(_,_)=>Hide();
        forget.Click+=(_,_)=>{
            if(recording!=null){StopRecording(false);return;}
            if(cancelApi!=null){cancelApi.Cancel();return;}
            if(pending==null)return;
            CompleteTicket("已停止等待，原消息仍在 Codex");
        };
        poll.Tick+=(_,_)=>ReadReply();
        Shown+=(_,_)=>OpenRoute();
    }
    protected override bool ProcessCmdKey(ref Message m,Keys keys){
        if((keys==(Keys.Control|Keys.V)||keys==(Keys.Shift|Keys.Insert))&&entry.Focused&&!entry.Composing&&PasteAttachment())return true;
        if(ChatKey(keys,(m.LParam.ToInt64()&0x40000000L)!=0))return true;
        return base.ProcessCmdKey(ref m,keys);
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}
        base.OnFormClosing(e);
    }
    internal void SetPortrait(ModelPortrait model){
        if(modelPortrait==null){portrait.Image?.Dispose();hello.Image?.Dispose();}
        modelPortrait=model;Icon=model.Icon;
        portrait.Image=model.Face;hello.Image=model.Welcome;
    }
    internal void RefreshPortrait(Stage stage){
        modelPortrait?.Update(stage,hello.Visible);
        portrait.Invalidate();
        if(hello.Visible)hello.Invalidate();
    }
    protected override void Dispose(bool disposing){
        if(!disposing||IsDisposed){base.Dispose(disposing);return;}
        output?.Dispose();output=null;poll.Dispose();recordClock.Dispose();recording?.Dispose();recording=null;cancelApi?.Cancel();
        if(modelPortrait!=null){portrait.Image=null;hello.Image=null;}
        else hello.Image?.Dispose();
        tooltips.Dispose();fileMenu?.Dispose();
        var fonts=new[]{bold,small,title.Font,close.Font,gear.Font,Font};
        var avatar=portrait.Image;
        base.Dispose(true);
        avatar?.Dispose();
        foreach(var font in fonts)font.Dispose();
    }
    int D(int n)=>(int)Math.Round(n*DeviceDpi/96.0);
    void PlaceControls(){
        int w=ClientSize.Width,h=ClientSize.Height;
        portrait.SetBounds(D(16),D(12),D(44),D(44));
        title.SetBounds(D(70),D(10),D(80),D(25));
        dot.SetBounds(D(70),D(35),D(11),D(19));
        hint.SetBounds(D(84),D(34),w-D(185),D(21));
        past.SetBounds(w-D(167),D(8),D(70),D(26));
        gear.SetBounds(w-D(89),D(15),D(36),D(36));
        close.SetBounds(w-D(50),D(15),D(36),D(36));
        LayoutVoice();
        int bar=(showProgress?D(44):0)+ExtraSpace;
        log.SetBounds(D(12),D(74),w-D(14),h-D(197)-(files.Count>0?D(54):0)-bar);
        progress.SetBounds(D(21),log.Bottom,w-D(42),D(40));
        int center=log.Top+log.Height/2;
        hello.SetBounds((w-D(114))/2,center-D(68),D(114),D(101));
        welcome.SetBounds(D(10),center+D(39),w-D(20),D(25));
        queue.SetBounds(D(17),h-D(171)-ExtraSpace,w-D(34),D(51));
        entry.SetBounds(D(28),h-D(98),w-D(56),D(42));
        add.SetBounds(D(21),h-D(53),D(34),D(32));
        mic.SetBounds(D(58),h-D(53),D(34),D(32));
        state.SetBounds(D(96),h-D(53),w-D(203)-(forget.Visible?D(73):0),D(32));
        send.SetBounds(w-D(94),h-D(55),D(72),D(36));
        forget.SetBounds(w-D(171),h-D(53),D(74),D(32));
        forget.BackColor=Paper;
        Round(this,D(21));Round(gear,D(13));Round(close,D(13));Round(mic,D(12));Round(add,D(12));
        Invalidate();
    }
    static GraphicsPath Shape(Rectangle box,int r){
        GraphicsPath p=new();int d=2*r;
        p.AddArc(box.Left,box.Top,d,d,180,90);
        p.AddArc(box.Right-d,box.Top,d,d,270,90);
        p.AddArc(box.Right-d,box.Bottom-d,d,d,0,90);
        p.AddArc(box.Left,box.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    static void Round(Control c,int radius){
        using var outline=Shape(c.ClientRectangle,radius);
        var old=c.Region;c.Region=new Region(outline);old?.Dispose();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        void Box(Rectangle rect,int radius,Color fill,Color stroke){
            using var p=Shape(rect,D(radius));using var brush=new SolidBrush(fill);using var pen=new Pen(stroke,Math.Max(1,D(1)));
            g.FillPath(brush,p);g.DrawPath(pen,p);
        }
        Box(new(1,1,Width-2,Height-2),21,Cream,Color.FromArgb(221,195,191));
        using var line=new Pen(Color.FromArgb(242,227,221));
        g.DrawLine(line,D(16),D(66),Width-D(16),D(66));
        Box(new(D(12),Height-D(112)-ExtraSpace,Width-D(24),D(100)+ExtraSpace),18,Paper,
            recording!=null?Berry:entry.Focused?Color.FromArgb(214,160,170):Color.FromArgb(229,213,210));
    }
    public static Point Position(Rectangle pet,Rectangle zone,Size size,int gap){
        int left=pet.Left-size.Width-gap,right=pet.Right+gap;
        int x=left>=zone.Left?left:right;
        int y=pet.Bottom-size.Height-gap;
        if(left<zone.Left&&right+size.Width>zone.Right){
            x=pet.Left+(pet.Width-size.Width)/2;
            y=pet.Top-size.Height-gap>=zone.Top?pet.Top-size.Height-gap:pet.Bottom+gap;
        }
        return new(Math.Clamp(x,zone.Left,Math.Max(zone.Left,zone.Right-size.Width)),
            Math.Clamp(y,zone.Top,Math.Max(zone.Top,zone.Bottom-size.Height)));
    }
    internal void MoveTo(Point location){
        if(chatZone.IsEmpty)return;
        int dx=Math.Max(0,chatZone.Width-Width),dy=Math.Max(0,chatZone.Height-Height);
        int x=Math.Clamp(location.X-chatZone.X,0,dx),y=Math.Clamp(location.Y-chatZone.Y,0,dy);
        seat=new PointF((float)x/Math.Max(1,dx),(float)y/Math.Max(1,dy));
        Location=new Point(chatZone.X+x,chatZone.Y+y);
    }
    public void Follow(Rectangle pet,Rectangle zone){
        var screen=Screen.FromRectangle(pet).WorkingArea;
        zone=Rectangle.Intersect(screen,zone);
        if(zone.Width<D(394)||zone.Height<D(450))zone=screen;
        var size=new Size(Math.Min(zone.Width,D(394)),Math.Min(zone.Height,D(450)));
        chatZone=zone;
        var position=seat is PointF s?new Point(zone.X+(int)Math.Round(s.X*Math.Max(0,zone.Width-size.Width)),
            zone.Y+(int)Math.Round(s.Y*Math.Max(0,zone.Height-size.Height))):Position(pet,zone,size,D(9));
        var bounds=new Rectangle(position,size);
        if(Bounds!=bounds){bool resized=Size!=size;Bounds=bounds;if(resized)PlaceControls();}
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e){base.OnDpiChanged(e);PlaceControls();}
    public void FocusInput(){
        Activate();entry.Focus();
        if(!configError&&!options.External&&!options.Cli&&Connection=="offline"&&!Waiting&&!checking)Connect();
    }
    void Empty(bool empty){
        welcome.Visible=hello.Visible=empty;
        log.Visible=!empty;
    }
    void Append(bool mine,string text){
        Empty(false);
        log.Add(mine,text.Trim());
    }
    void RefreshInput(){
        bool rec=recording!=null;
        entry.ReadOnly=posting||rec;
        add.Enabled=queue.Enabled=!posting&&!rec;
        gear.Enabled=!posting&&!rec&&!checking&&pending==null;
        if(pending!=null)tooltips.SetToolTip(gear,"请先停止等待或等本轮回复完成");
        else tooltips.SetToolTip(gear,"聊天设置 · 选择对话、API 和流式输出");
        strip.Enabled=!posting;
        mic.Enabled=!posting&&!checking&&!rec&&voice==null&&ReadyToSend;
        send.Text=rec?(KeyMap.Current.Review?"完成":"发送"):pending==null?"发送":"追加";
        send.Enabled=ReadyToSend&&!posting&&!checking&&(rec||voice!=null||files.Count>0||!string.IsNullOrWhiteSpace(entry.Text));
        bool before=forget.Visible;
        forget.Text=rec?"取消":cancelApi!=null?"停止生成":"停止等待";
        forget.Visible=rec||pending!=null||cancelApi!=null;
        forget.Enabled=!posting||cancelApi!=null;
        dot.ForeColor=Connection=="ready"?Color.FromArgb(62,157,121):Connection=="cli"?Color.FromArgb(69,121,153):Connection=="api"?Berry:Muted;
        if(before!=forget.Visible)PlaceControls();
    }
    // Always marshal the result to this window's UI thread, even if the
    // WinForms synchronization context was removed by a nested message pump.
    void Background<T>(Func<Task<T>> job,Action<T> success,Action failure){
        _=Task.Run(async ()=>{
            Action finish;
            try{T result=await job().ConfigureAwait(false);finish=()=>success(result);}
            catch(Exception){finish=failure;}
            try{BeginInvoke(()=>{if(!IsDisposed&&!Disposing)finish();});}
            catch(InvalidOperationException){} // Owner closed during I/O.
        });
    }
    void Connect(){
        if(!api.Bound){state.Text="请点设置选择对话";Connection="unbound";RefreshInput();return;}
        checking=true;RefreshInput();
        void Done(bool ok){
            Connection=ok?"ready":"offline";
            state.Text=ok?"已连接":"请打开 Codex 后重试";
            checking=false;RefreshInput();
        }
        Background(async ()=>{await api.Check();return true;},Done,()=>Done(false));
    }
    void SaveTicket(){
        try{DesktopClient.SavePending(tickets);}catch(Exception){state.Text="等待记录仅本次有效";}
    }
    void StartWaiting(string status){
        activePrompt=null;latest=null;misses=0;began=Environment.TickCount64;
        Empty(false);
        showProgress=progress.Visible=true;PlaceControls();
        UpdateProgress(status,null);
        poll.Interval=1100;poll.Start();
    }
    void UpdateProgress(string status,string? update){
        latest=update??latest;
        long seconds=(Environment.TickCount64-began)/1000;
        state.Text=$"{status} · {seconds/60}:{seconds%60:00}"+(tickets.Count>1?$" · {tickets.Count} 轮":"");
        string caption=latest==null?"等待本轮答复，可继续输入并追加消息":"进度 · "+latest;
        if(caption!=progress.Text){
            progress.Text=caption.ReplaceLineEndings(" ");
            tooltips.SetToolTip(progress,caption);
        }
    }
    void CompleteTicket(string status){
        ClearPartial();
        tickets.RemoveAt(0);SaveTicket();poll.Stop();
        if(pending!=null)StartWaiting("正在同步下一轮");
        else{
            EndRelay();state.Text=status;showProgress=progress.Visible=false;
            PlaceControls();Empty(log.Count==0);
        }
        RefreshInput();
    }
    void Submit(){
        if(!send.Enabled||posting)return;
        if(recording!=null){StopRecording(true,!KeyMap.Current.Review);return;}
        string text=entry.Text.Trim();
        string[] paths;
        try{paths=PreparePaths();}catch{state.Text="录音无法保存，请检查磁盘";return;}
        if(text.Length==0&&paths.Length==0)return;
        if(paths.Any(p=>!File.Exists(p))){state.Text="附件已移动，请移除后重选";return;}
        if(options.External||options.Cli&&relay==null){SubmitRemote(text,paths);return;}
        SubmitDesktop(text,paths);
    }
    void SubmitDesktop(string text,string[] paths){
        var client=DesktopClient;
        posting=true;state.Text=relay==null?"正在发送…":"正在核对桌面对话…";RefreshInput();
        bool submitted=false;
        void Finish(){
            posting=false;RefreshInput();if(Visible&&ContainsFocus)entry.Focus();
        }
        Background(()=>client.Send(ChatFiles.Compose(options.CodexText(text),paths),()=>submitted=true),id=>{
            Connection=relay==null?"ready":"cli";
            if(!tickets.Contains(id)){tickets.Add(id);SaveTicket();}
            if(pending==id)StartWaiting("已送达");
            Outgoing(text,paths);
            Sent(paths);entry.Clear();state.Text="已送达，等待回复…";
            mood(Mood.Think);poll.Interval=1100;poll.Start();
            Finish();
        },()=>{
            Connection="offline";
            state.Text=submitted?"送达未知，请先在 Codex 核对":relay!=null?"未发送，其他进程占用对话。请在 Codex 桌面端打开同一对话，或等占用解除。":"未发送，请打开 Codex 后重试";
            if(pending==null)EndRelay();
            Finish();
        });
    }
    // Only evaluate complete, incoming prose. Partial deltas and quoted examples are not prompts.
    internal static Mood ReplyMood(string text){
        bool code=false;
        using var lines=new StringReader(text);
        while(lines.ReadLine() is string raw){
            var line=raw.Trim();
            if(line.StartsWith("```")||line.StartsWith("~~~")){code=!code;continue;}
            if(code||line.StartsWith('>'))continue;
            var clean=System.Text.RegularExpressions.Regex.Replace(line,
                @"`[^`]*`|https?://\S+|!\[[^\]]*\]\([^)]*\)|\]\([^)]*\)"," ",
                System.Text.RegularExpressions.RegexOptions.NonBacktracking);
            clean=clean.TrimEnd(' ','*','_','~','♡','❤','✨','。','！','!','️');
            if(clean.EndsWith('？')||clean.EndsWith('?')||clean.EndsWith('吗')||clean.EndsWith("行么")||clean.EndsWith("可以么")||clean.EndsWith("好么")
               ||clean.Contains("？ ")||clean.Contains("? "))return Mood.Question;
        }
        return Mood.Done;
    }
    internal static bool MatchesQuestion(string signal,ChatOptions config,string thread){
        if(config.External)return false;
        string id=config.Cli?config.CliId:thread;
        return Guid.TryParseExact(id,"D",out var guid)&&signal=="ask:"+Fields.PrivateKey(guid.ToString());
    }
    internal bool MatchesQuestion(string signal)=>!configError&&MatchesQuestion(signal,options,(api as ChatBridge)?.ThreadId??"");
    internal static bool SavedQuestion(string signal){
        try{return MatchesQuestion(signal,ChatOptions.Load(),new ChatBridge().ThreadId);}
        catch(Exception){return false;}
    }
    string? activePrompt;
    void ReadReply(){
        if(reading||pending==null||recording!=null)return;
        reading=true;var id=pending;
        var client=DesktopClient;
        Background(()=>client.Read(id),reply=>{
            reading=false;
            if(pending!=id||posting||recording!=null)return;
            Connection=relay==null?"ready":"cli";state.Text=reply.Status;
            if(!reply.Finished){
                if(reply.Prompt!=null&&activePrompt!=reply.Prompt)mood(Mood.Question);
                activePrompt=reply.Prompt;
                UpdateProgress(reply.Status,reply.Progress);
                if(options.Stream&&reply.Partial!=null)ShowPartial(ChatFiles.DisplayText(reply.Partial));
                bool missing=reply.Status.StartsWith("正在同步");
                misses=missing?misses+1:0;
                if(misses>=6&&tickets.Count>1){
                    ClearPartial();tickets.RemoveAt(0);tickets.Add(id);SaveTicket();StartWaiting("正在同步下一轮");return;
                }
                poll.Interval=missing&&misses>5?9000:Visible?(options.Stream?800:1600):4200;
                poll.Start();return;
            }
            CompleteTicket(reply.Status);
            if(reply.Text!=null){Incoming(reply.Text);mood(ReplyMood(reply.Text));}
        },()=>{
            reading=false;
            if(pending!=id||posting||recording!=null)return;
            Connection="offline";UpdateProgress("连接中断，正在重试",null);
            poll.Interval=6000;poll.Start();
        });
    }
}
