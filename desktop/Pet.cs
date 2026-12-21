using System.Diagnostics;
using System.Text.Json;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using Microsoft.Win32;
namespace WindowSill;
enum Outfit { Auto, Day, Night }
record Prefs {
    public int Zoom {get;set;}=100;
    public bool Mini {get;set;}=true;
    public Outfit Clothes {get;set;}=Outfit.Auto;
    public bool Audio {get;set;}
    public bool QQ {get;set;}
    public bool Follow {get;set;}
    public bool AutoLook {get;set;}=true;
    public bool AutoPeek {get;set;}=true;
    public bool Physical {get;set;}
    public bool Hardware {get;set;}=true;
    public bool Pass {get;set;}
    public bool SnapToGpt {get;set;}
    public bool HideWithGpt {get;set;}=true;
    public string DockApp {get;set;}="";
    public long DockHandle {get;set;}
    public uint DockPid {get;set;}
    public double? DockX {get;set;}
    public double? DockY {get;set;}
    public bool BillMotion {get;set;}=true;
    public int BillVolume {get;set;}=55;
    public int? PokeVolume {get;set;}
    public bool SlidePoke {get;set;}=true;
    public SeatCorner GptCorner {get;set;}=SeatCorner.BottomRight;
    public bool Magnetic {get;set;}
    public int QuotaAlert {get;set;}=20;
    public int? Left {get;set;}
    public int? Bottom {get;set;}
    public bool Night=>Clothes==Outfit.Night||Clothes==Outfit.Auto&&DateTime.Now.Hour is >=22 or <7;
    static string FileName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowSill","prefs.json");
    public static Prefs Read(){try{return JsonSerializer.Deserialize<Prefs>(File.ReadAllText(FileName))??new();}catch{return new();}}
    public void Save(){
        try{Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);File.WriteAllText(FileName+".part",JsonSerializer.Serialize(this));File.Move(FileName+".part",FileName,true);}catch(IOException){}
    }
}
// Use screen coordinates so a moving host or a bobbing pet cannot stroke itself.
sealed class PokeStroke {
    Point anchor,previous;
    long? pressedAt;
    bool fromOutside,repeating;
    public void Reset(){pressedAt=null;repeating=false;}
    public bool Sample(Point screen,bool held,bool hit,int width,long stamp,long lastPoke){
        if(!held){Reset();return false;}
        if(pressedAt==null){
            pressedAt=stamp;
            fromOutside=!hit;
            anchor=previous=screen;
            return false;
        }
        if(!fromOutside)return false;
        bool moved=screen!=previous;
        previous=screen;
        if(!hit||stamp-pressedAt.Value<150||stamp-lastPoke<220){
            anchor=screen;
            if(!hit)repeating=false;
            return false;
        }
        if(!moved)return false;
        var origin=anchor;
        int stride=repeating?Math.Clamp(width/10,18,58):Math.Clamp(width/55,4,10);
        long dx=screen.X-origin.X,dy=screen.Y-origin.Y;
        if(dx*dx+dy*dy<stride*stride)return false;
        anchor=screen;
        repeating=true;
        return true;
    }
}
sealed class Pet:Overlay {
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput i);
    [DllImport("winmm.dll")]static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")]static extern uint timeEndPeriod(uint period);
    [StructLayout(LayoutKind.Sequential)]struct LastInput{public uint size,time;}
    readonly Prefs prefs;
    readonly KeyMap? testKeys;
    readonly Stage stage=new();readonly Motion drive;
    readonly Core q;
    Core? portrait;
    readonly SV2Tap audio;
    VoiceFile? file;
    CancellationTokenSource? decoding;
    Account account=new();
    int listenerVersion;Reading? usage;
    readonly Thought card=new();
    readonly CardMotion transition=new();
    readonly Chime chime=new();
    bool cardWanted=>transition.Wanted;
    bool cardMoving;
    double announceAt;
    float returnAt=-10;
    readonly GptWindow gpt;
    readonly bool fixture;
    bool attached,moved,waitingForHost,manualHide,restorePending;
    Page page;
    bool scanProblem;
    float dockNext;
    readonly NotifyIcon tray;
    readonly System.Windows.Forms.Timer timer=new(){Interval=16};
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly ConcurrentQueue<(string type,Reading? usage)> queue=new();
    readonly Random random=new();
    readonly bool test;
    readonly string? initialFile;
    float last,now,until,workTime=-200,thinkTime=-200,lastControl=-200,snooze,stageStart=-12,hover,autoAt,autoStop;

    bool dragging,pinned,movingMini,cardDirty,pendingToggle,locked,closing;
    int x,y,w,h,foot,right,frameNo;
    Rectangle area;Point down,lastMouse,basePoint;
    Mood action=Mood.Idle;
    bool loadingPortrait;
    bool menuVisible;ContextMenuStrip? menu;
    ChatWindow? chat;
    ModelPortrait? chatArt;
    float nextChatFrame;
    void OpenChat(){
        if(!Visible)Recall();
        if(waitingForHost)return;
        DiscardCard();
        if(chat==null||chat.IsDisposed)chat=new ChatWindow(m=>Act(m),Icon!,model:chatArt){ReplyStarting=StopFile};
        chat.Follow(new Rectangle(x,y,w,h),area);
        if(!chat.Visible)chat.Show(this);
        chat.FocusInput();
    }
    bool peek=>pinned||now<autoStop;
    int visibleY=>y+(int)((BottomLine-foot)*Math.Clamp(drive.Peek,0,1));
    bool IsLow=>usage?.Low(prefs.QuotaAlert)==true;
    float dpi=1,lastAudio=-10;
    Core active=>movingMini?q:portrait!;
    public Pet(bool validation=false,string? wave=null,GptWindow? testHost=null,KeyMap? testMap=null){
        testKeys=validation?testMap:null;
        test=validation;initialFile=wave;fixture=testHost!=null;
        gpt=testHost??new GptWindow();
        prefs=test?new Prefs{SnapToGpt=fixture,Magnetic=fixture}:Prefs.Read();
        prefs.Zoom=Math.Clamp(prefs.Zoom,60,210);
        prefs.BillVolume=Math.Clamp(prefs.BillVolume,0,100);
        prefs.PokeVolume=Math.Clamp(prefs.PokeVolume??prefs.BillVolume,0,100);
        if(!prefs.SnapToGpt||prefs.DockApp is not ("ChatGPT" or "Codex" or "OpenAI.ChatGPT" or "OpenAI.Codex"))prefs.DockApp="";
        if(!test)gpt.Restore(prefs.DockHandle,prefs.DockPid,prefs.DockApp);
        prefs.QuotaAlert=Math.Clamp(prefs.QuotaAlert,1,100);
        Text="窗沿 · WindowSill";Name="WindowSill";
        q=new Core("models","ShianQ",1);
        stage.SetHardware(prefs.Hardware);
        if(!prefs.Mini)portrait=new Core("models","Shian",2);
        movingMini=prefs.Mini;drive=new Motion(random.Next(),prefs.Night);
        audio=new SV2Tap(prefs.Audio&&!test);
        if(Core.UseCubism)chatArt=new ModelPortrait(active);
        Icon=chatArt?.Icon??Seed.IconForPet();
        tray=new NotifyIcon{Icon=Icon,Visible=!test,Text=Text};
        tray.MouseClick+=(_,e)=>{if(e.Button==MouseButtons.Right)ShowMenu();else {if(!Visible)Recall();else Bubble();}};
        tray.DoubleClick+=(_,_)=>{Home();Recall();};
        card.MouseDown+=(_,e)=>{
            if(!cardWanted)return;
            if(e.Button==MouseButtons.Left&&card.ClickAt(e.Location) is Page target)OpenPage(target);
            else if(cardWanted)Bubble();
        };
        timer.Tick+=(_,_)=>Tick();
        MouseWheel+=(_,e)=>ResizeTo(prefs.Zoom+Math.Sign(e.Delta)*10);
        MouseDown+=Press;MouseUp+=Release;MouseMove+=Drag;
        VisibleChanged+=(_,_)=>stroke.Reset();
        MouseCaptureChanged+=(_,_)=>{if(dragging&&!Capture){dragging=false;cardDirty=true;dockNext=0;}};
        AllowDrop=true;
        DragEnter+=(_,e)=>{if(e.Data?.GetData(DataFormats.FileDrop) is string[] a&&a.Length>0&&a[0].EndsWith(".wav",StringComparison.OrdinalIgnoreCase))e.Effect=DragDropEffects.Copy;};
        DragDrop+=(_,e)=>{if(e.Data?.GetData(DataFormats.FileDrop) is string[] a&&a.Length!=0)Play(a[0]);};
        DpiChanged+=(_,e)=>{dpi=e.DeviceDpiNew/96f;BoundsForModel();cardDirty=true;};
        SystemEvents.DisplaySettingsChanged+=OnDisplay;
        SystemEvents.SessionSwitch+=OnSession;
    }
    void OnSession(object? o,SessionSwitchEventArgs e){locked=e.Reason==SessionSwitchReason.SessionLock;}
    void OnDisplay(object? o,EventArgs e){
        if(!closing&&IsHandleCreated)BeginInvoke(()=>{RestoreDesktop();RefreshDock(true);});
    }
    void RestoreDesktop(){
        attached=false;area=Screen.PrimaryScreen!.WorkingArea;
        if(prefs.Left.HasValue&&prefs.Bottom.HasValue){
            right=prefs.Left.Value;foot=prefs.Bottom.Value;
            area=Screen.FromPoint(new Point(right-75,foot-75)).WorkingArea;
        }else {right=area.Right-(int)(9*dpi);foot=area.Bottom;}
        BoundsForModel();cardDirty=true;
    }
    void ResumeDock(){
        if(!waitingForHost)return;
        waitingForHost=false;
        if(!manualHide){
            // Paint into the hidden layered window before showing it at the new location.
            restorePending=true;timer.Interval=16;last=now-.016f;
            returnAt=(float)clock.Elapsed.TotalSeconds;
        }
    }
    void Suspend(bool byUser){
        chat?.Hide();
        if(byUser)manualHide=true;
        restorePending=false;
        DiscardCard();
        if(Visible)Hide();
    }
    void Recall(){
        manualHide=false;
        RefreshDock(true);
        if(waitingForHost)return;
        if(!Visible&&!restorePending)Show();
        timer.Interval=16;
    }
    void RefreshDock(bool force=false){
        if((test&&!fixture)||!prefs.SnapToGpt||(!force&&now<dockNext))return;
        dockNext=now+(attached?.022f:.20f);
        if(gpt.Locate(out Rectangle rect,force,prefs.DockApp,keep:true)){
            if(!attached||area!=rect||force){
                prefs.DockApp=gpt.App;
                prefs.DockHandle=gpt.Handle;prefs.DockPid=gpt.Owner;
                area=rect;attached=true;BoundsForModel();cardDirty=true;ResumeDock();
            }
        }else if(prefs.HideWithGpt&&prefs.DockApp!=""){
            attached=false;
            if(!waitingForHost){waitingForHost=true;Suspend(false);}
        }else if(attached||waitingForHost){RestoreDesktop();ResumeDock();}
    }
    void AnchorTo(bool enabled,SeatCorner? corner=null){
        if(!enabled||!prefs.SnapToGpt){
            prefs.DockApp="";prefs.DockHandle=0;prefs.DockPid=0;
            if(!enabled||corner==null)gpt.Release();
        }
        prefs.SnapToGpt=enabled;
        if(corner.HasValue){prefs.GptCorner=corner.Value;prefs.DockX=prefs.DockY=null;}
        if(enabled)RefreshDock(true);else {RestoreDesktop();ResumeDock();}
        cardDirty=true;
    }
    void FollowVisibility(bool value){
        prefs.HideWithGpt=value;
        RefreshDock(true);
    }
    protected override void OnShown(EventArgs e){
        if(!test)Directory.CreateDirectory(NativeLedger.AppDirectory);
        base.OnShown(e);timeBeginPeriod(1);dpi=GetDpiForWindow(Handle)/96f;
        RestoreDesktop();RefreshDock(true);
        PassThrough(prefs.Pass);
        if(!test)Listen();
        autoAt=50+random.Next(95);
        last=(float)clock.Elapsed.TotalSeconds;timer.Start();
        if(initialFile!=null)Play(initialFile);
    }
    void Listen(){
        int version=++listenerVersion;
        account.Dispose();account=new();
        if(!prefs.Follow){usage=null;scanProblem=false;DiscardCard();workTime=thinkTime=-200;}
        if(prefs.Follow||prefs.QQ)account.Start((type,r)=>{
            if(Volatile.Read(ref listenerVersion)==version)queue.Enqueue((type,r));
        },prefs.Follow,prefs.QQ);
    }
    void Home(){
        if(prefs.SnapToGpt){AnchorTo(true,SeatCorner.BottomRight);return;}
        prefs.Left=prefs.Bottom=null;AnchorTo(false);
    }
    int BottomLine=>!attached&&prefs.Physical?Screen.FromRectangle(area).Bounds.Bottom:area.Bottom;
    void BoundsForModel(){
        if(area.Width<1||area.Height<1)return;
        float factor=prefs.Zoom*.01f*dpi;
        int maxH=Math.Min(area.Height,Math.Max(146,(int)(area.Height*.9f)));
        h=(int)Math.Clamp((movingMini?252:534)*factor,Math.Min(146,maxH),maxH);
        w=(int)Math.Round(h*(movingMini?1.15:1.09));
        if(w>area.Width){h=(int)(h*area.Width/(float)w);w=area.Width;}
        if(attached){
            var corner=Seat.Corner(area,new Size(w,h),prefs.GptCorner,dpi);
            if(prefs.DockX is double u&&prefs.DockY is double v){
                corner.X=area.Left+(int)Math.Round((area.Width-w)*Math.Clamp(u,0,1));
                corner.Y=area.Top+(int)Math.Round((area.Height-h)*Math.Clamp(v,0,1));
            }
            right=corner.X+w;foot=corner.Y+h;
        }
        right=Math.Clamp(right,area.Left+w,area.Right);foot=Math.Clamp(foot,area.Top+h,area.Bottom);
        x=right-w;y=foot-h;
    }
    void ResizeTo(int percent){prefs.Zoom=Math.Clamp(percent,60,210);BoundsForModel();cardDirty=true;}
    internal Point FaceCenter=>Point.Round(new PointF(stage.center.X,stage.center.Y));
    readonly PokeStroke stroke=new();
    // The window where the press began often owns mouse capture. Sample on our
    // normal frame timer without stealing capture or installing a global hook.
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]static extern nint WindowFromPoint(Point screen);
    static bool PrimaryHeld(){
        static bool Down(Keys key)=>GetAsyncKeyState((int)key)<0;
        bool swapped=SystemInformation.MouseButtonsSwapped;
        return Down(swapped?Keys.RButton:Keys.LButton)&&!Down(swapped?Keys.LButton:Keys.RButton)
            &&!Down(Keys.MButton)&&!Down(Keys.XButton1)&&!Down(Keys.XButton2)
            &&!Down(Keys.ControlKey)&&!Down(Keys.Menu)&&!Down(Keys.ShiftKey);
    }
    internal void SampleStroke(Point screen,bool held,long stamp){
        if(!held||!prefs.SlidePoke||prefs.Pass||dragging||menuVisible||locked||!Visible||pendingToggle||frameNo==0){
            stroke.Reset();
            return;
        }
        var point=PointToClient(screen);
        bool hit=stage.Hit(point)&&(fixture||WindowFromPoint(screen)==Handle);
        if(stroke.Sample(screen,held,hit,stage.W,stamp,lastPoke)){
            Act(Mood.Poke,point.X<stage.center.X?-1:1);
            lastControl=now;
        }
    }
    void Press(object? sender,MouseEventArgs e){
        stroke.Reset();
        if(e.Button==MouseButtons.Right){ShowMenu();return;}
        if(e.Button==MouseButtons.Middle){Act(Mood.Poke,e.X<stage.center.X?-1:1);lastControl=now;return;}
        if(e.Button!=MouseButtons.Left)return;
        moved=false;
        dragging=true;Capture=true;down=Cursor.Position;basePoint=new Point(right,foot);
    }
    void Drag(object? sender,MouseEventArgs e){
        if(!dragging)return;
        DragTo(Cursor.Position);
    }
    internal void DragTo(Point p){
        if(!moved&&Math.Abs(p.X-down.X)+Math.Abs(p.Y-down.Y)<5)return;
        if(!moved){
            moved=true;
            if(peek){pinned=false;autoStop=0;autoAt=now+165;}
        }
        if(!attached)area=Screen.FromPoint(p).WorkingArea;
        right=basePoint.X+p.X-down.X;foot=basePoint.Y+p.Y-down.Y;
        if(attached){
            if(area.Width>w)prefs.DockX=Math.Clamp((right-w-area.Left)/(double)(area.Width-w),0,1);
            if(area.Height>h)prefs.DockY=Math.Clamp((foot-h-area.Top)/(double)(area.Height-h),0,1);
            prefs.DockX??=0;prefs.DockY??=0;
        }
        BoundsForModel();cardDirty=true;
    }
    void Release(object? sender,MouseEventArgs e){
        if(e.Button!=MouseButtons.Left||!dragging)return;
        dragging=false;Capture=false;
        lastControl=now;
        if(moved){
            if(attached||waitingForHost||prefs.SnapToGpt)return;
            if(prefs.Magnetic&&(ModifierKeys&Keys.Alt)==0&&gpt.Locate(out var rect,true)&&Seat.Near(rect,new Rectangle(x,y,w,h),dpi) is SeatCorner side){
                AnchorTo(true,side);return;
            }
            if(area.Bottom-foot<18)foot=area.Bottom;
            prefs.Left=right;prefs.Bottom=foot;BoundsForModel();return;
        }
        switch(Array.IndexOf((testKeys??KeyMap.Current).Click,ModifierKeys)){
            case 0:OpenChat();break;
            case 1:SetCard(!cardWanted,Page.Compact,true);break;
            case 2:Toggle();break;
            case 3:Act(Mood.Poke,e.X<stage.center.X?-1:1);break;
        }
    }
    async void Toggle(){
        if(now-stageStart<.38f||loadingPortrait||closing)return;
        if(portrait==null){
            loadingPortrait=true;
            Cursor=Cursors.AppStarting;
            try{
                var loaded=await Task.Run(()=>new Core("models","Shian",2));
                if(closing){loaded.Dispose();return;}
                portrait=loaded;
            }catch(Exception e){
                if(!closing)tray.ShowBalloonTip(4000,"半身立绘载入失败",e.Message,ToolTipIcon.Warning);
                return;
            }finally{loadingPortrait=false;if(!closing)Cursor=Cursors.Default;}
        }
        pendingToggle=true;stageStart=(float)clock.Elapsed.TotalSeconds;lastControl=stageStart;
    }
    void DiscardCard(){
        transition.Reset();drive.CancelReceipt();cardMoving=false;
        page=Page.Compact;cardDirty=true;
        if(card.Visible)card.Hide();
    }
    void Bubble()=>SetCard(!cardWanted,Page.Compact);
    void OpenPage(Page target)=>SetCard(true,target);
    void SetCard(bool open,Page target,bool fromPet=false,bool quiet=false){
        if(open&&!test&&!prefs.Follow){
            tray.ShowBalloonTip(2500,"用量手账未开启","在右键菜单的「自动互动」中开启读取 Codex 用量与任务。",ToolTipIcon.Info);
            return;
        }
        if(open)chat?.Hide();
        if(open&&!Visible)Recall();
        if(cardWanted!=open){
            double at=clock.Elapsed.TotalSeconds;
            transition.Set(open,at,prefs.BillMotion&&!quiet,!quiet);
            // Give rapid taps a moment to reverse the animation before playing the cue.
            announceAt=at+(fromPet&&open?.073:0);
            timer.Interval=16;
        }
        if(open)page=target;
        cardDirty=true;
    }
    void SetBillMotion(bool on){
        prefs.BillMotion=on;
        if(!on){transition.Finish();drive.CancelReceipt();}
        cardDirty=true;
    }
    void DrawCard(){
        if(!Visible)return;
        double ts=clock.Elapsed.TotalSeconds;
        var pose=transition.At(ts);
        bool announce=ts>=announceAt&&transition.TakeNotice();
        if(announce&&!fixture&&!test)chime.Play(cardWanted,prefs.BillVolume);
        if(announce&&prefs.BillMotion&&!cardWanted)drive.NoticeReceipt(false,0,0);
        if(!pose.Visible){
            if(card.Visible)card.Hide();
            if(!cardWanted)page=Page.Compact;
            cardMoving=cardWanted;
            return;
        }
        bool changing=cardMoving||!pose.Settled;
        cardMoving=!pose.Settled;
        if(!announce&&!changing&&!cardDirty&&card.Visible&&card.ReportMinute==(int)(DateTimeOffset.Now.ToUnixTimeSeconds()/60))return;
        cardDirty=false;
        // Keep the quota legible even when the character is scaled down.
        float scale=Math.Min(Math.Clamp(dpi*(.98f+.02f*prefs.Zoom/100f),.95f,1.85f),
            Math.Min((area.Height-8)/(float)Thought.DesignHeight(page),(area.Width-8)/(float)Thought.DesignWidth));
        Rectangle zone=area;
        if(scale<.85f*dpi){
            zone=Screen.FromRectangle(area).WorkingArea;
            scale=Math.Min(Math.Clamp(dpi,1f,1.7f),Math.Min((zone.Height-8)/(float)Thought.DesignHeight(page),(zone.Width-8)/(float)Thought.DesignWidth));
        }
        var size=Thought.Measure(scale,page);
        bool flip=x+w/2<zone.Left+zone.Width/2;
        var preferred=Thought.Above(new Rectangle(x,y,w,h),size,scale,movingMini,flip);
        int left=preferred.X,top=preferred.Y;
        if(peek)top=BottomLine-h+(int)stage.center.Y-(int)(h*(movingMini?.67f:.37f))-size.Height;
        if(top<zone.Top+3){
            top=y+4;
            if(x-size.Width-5>zone.Left){left=x-size.Width-5;flip=false;}
            else if(x+w+size.Width+5<zone.Right){left=x+w+5;flip=true;}
            else if(y+h+size.Height<zone.Bottom)top=y+h;
            else if(zone!=Screen.FromRectangle(area).WorkingArea){
                zone=Screen.FromRectangle(area).WorkingArea;
                left=x-size.Width-5>zone.Left?x-size.Width-5:x+w+5;
            }
        }
        top=Math.Clamp(top,zone.Top+3,Math.Max(zone.Top+3,zone.Bottom-size.Height-3));
        left=Math.Clamp(left,zone.Left+3,Math.Max(zone.Left+3,zone.Right-size.Width-3));
        if(announce&&prefs.BillMotion&&cardWanted){
            // Follow the amount even when the popup was moved to a side or below the pet.
            float ax=(left+94*scale-x-stage.center.X)/(141*dpi);
            float ay=(visibleY+stage.center.Y-top-77*scale)/(164*dpi);
            drive.NoticeReceipt(true,MathF.Tanh(ax),MathF.Tanh(ay));
        }
        card.Place(usage,scale,page,flip,new Point(left,top),pose,fixture);
        if(!card.Visible)card.Show(this);
    }
    void Pin(bool on){pinned=on;autoStop=0;autoAt=now+140+random.Next(210);lastControl=now;cardDirty=true;}
    long lastPoke=-1000;
    void Act(Mood mode,int pokeSide=1){
        if(mode==Mood.Poke){
            long stamp=Environment.TickCount64;
            if(stamp-lastPoke<130)return;
            lastPoke=stamp;
            drive.BeginPoke(pokeSide);
            if(!fixture&&!test&&Visible)chime.PlayPoke(prefs.PokeVolume.GetValueOrDefault());
        }
        if(action==Mood.Question&&now<until&&(mode==Mood.Done||mode==Mood.QQ||mode==Mood.Question))return;
        action=mode;
        until=now+(mode switch{Mood.Question=>Motion.QuestionLength,Mood.Focus or Mood.Think or Mood.Tired or Mood.Sleep=>8,Mood.Done or Mood.QQ=>1.85f,Mood.Poke=>Motion.PokeLength,Mood.Wink=>1.25f,_=>3.1f});
        if(mode!=Mood.Idle){if(!pinned)autoStop=0;autoAt=now+110+random.Next(190);}
    }
    public string Status(){
        return JsonSerializer.Serialize(new{
            skin=Core.UseCubism?"cubism":"sparrow",model=active.Name,visible=Visible,position=LiveRect.ToString(),render=stage.Backend,startup=test?null:LoginStartup.Enabled,
            animation=drive.Active.ToString(),question=drive.Question,tilt=active.Get("ParamAngleZ"),peek,pinned,night=prefs.Night,ready=!loadingPortrait&&!pendingToggle,
            time=Math.Round(now,2),frames=frameNo,sv2=audio.State,wav=file?.Playing??false,
            svScore=audio.ScoreActive,svSignal=audio.HasAudio,svOpen=audio.Open,mouthOpen=active.Get("ParamMouthOpenY"),
            ledger=usage?.Ready==true,source="native",quota=usage?.Main?.Remaining,price=usage?.Money,card=card.Visible,low=IsLow,
            coverage=usage?.Today.Coverage,usagePartial=usage?.Incomplete,threshold=prefs.QuotaAlert,
            docked=attached,snap=prefs.SnapToGpt,corner=prefs.GptCorner.ToString(),target=attached?gpt.App:"",area=area.ToString(),
            dockX=prefs.DockX,dockY=prefs.DockY,hostHandle=prefs.DockHandle,peekAmount=drive.Peek,
            hideWithGpt=prefs.HideWithGpt,waitingForHost,manualHide,host=prefs.DockApp,
            billMotion=prefs.BillMotion,billVolume=prefs.BillVolume,cardMoving,cardWanted,glance=drive.ReceiptActive,
            sounds=chime.Played,soundError=chime.Error,pokeVolume=prefs.PokeVolume,slidePoke=prefs.SlidePoke,pokeAge=drive.PokeAge,pokeSide=drive.PokeSide,
            chatOpen=chat?.Visible==true,chatWaiting=chat?.Waiting==true,chatConnection=chat?.Connection,chatDraft=chat?.HasDraft==true,
            chatVoice=chat?.ReplyPlaying==true,
            cardArea=card.Visible?card.LiveRect.ToString():null,dpi,mode=page.ToString(),
            expanded=page!=Page.Compact,days=usage?.Days.Length,querying=usage?.Ready!=true,enabledQQ=prefs.QQ,enabledTasks=prefs.Follow,follow=prefs.AutoLook,pass=prefs.Pass,scale=prefs.Zoom
        });
    }
    public void Command(string arg){
        if(arg.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)){Play(arg);return;}
        switch(arg){
            case "exit":Close();break;
            case "show":Recall();break;
            case "chat":OpenChat();break;
            case "chat-off":chat?.Hide();break;
            case "peek":Pin(!peek);break;
            case "peek-on":Pin(true);break;
            case "peek-off":Pin(false);break;
            case "mini":if(!movingMini)Toggle();break;
            case "bust":if(movingMini)Toggle();break;
            case "hide":Suspend(true);break;
            case "stop":StopVoice();break;
            case "bill":Bubble();break;
            case "bill-more":OpenPage(Page.Week);break;
            case "bill-today":OpenPage(Page.Split);break;
            case "bill-on":OpenPage(Page.Compact);break;
            case "resume-compact":case "resume-week":case "resume-split":
                if(Visible&&!cardWanted)SetCard(true,arg switch{"resume-week"=>Page.Week,"resume-split"=>Page.Split,_=>Page.Compact},quiet:true);
                break;
            case "bill-off":if(cardWanted)Bubble();break;
            case "bill-motion-on":SetBillMotion(true);break;
            case "bill-motion-off":SetBillMotion(false);break;
            case "bill-mute":prefs.BillVolume=0;break;
            case "bill-sound":prefs.BillVolume=55;break;
            case "sync":account.Refresh=true;break;
            case "dock":AnchorTo(true);break;
            case "dock-hide":FollowVisibility(true);break;
            case "dock-desktop":FollowVisibility(false);break;
            case "undock":AnchorTo(false);break;
            case "home":Home();break;
            case "dock-br":AnchorTo(true,SeatCorner.BottomRight);break;
            case "dock-bl":AnchorTo(true,SeatCorner.BottomLeft);break;
            case "dock-tr":AnchorTo(true,SeatCorner.TopRight);break;
            case "dock-tl":AnchorTo(true,SeatCorner.TopLeft);break;
            case "switch":Toggle();break;
            case "night":prefs.Clothes=Outfit.Night;break;
            case "day":prefs.Clothes=Outfit.Day;break;
            case "auto":prefs.Clothes=Outfit.Auto;break;
            default:if(Enum.TryParse<Mood>(arg,true,out var m)&&Enum.IsDefined(m))Act(m);break;
        }
    }
    void StopVoice(){
        chat?.StopReply();
        StopFile();
    }
    void StopFile(){
        decoding?.Cancel();decoding=null;
        file?.Dispose();file=null;
    }
    async void Play(string path){
        StopVoice();
        using var c=new CancellationTokenSource();decoding=c;
        try{
            var opened=await Task.Run(()=>new VoiceFile(path,c.Token),c.Token);
            if(c.IsCancellationRequested||closing){opened.Dispose();return;}
            file=opened;file.Play();Pin(false);if(!Visible)Recall();
        }catch(OperationCanceledException){}catch(Exception e){
            if(!c.IsCancellationRequested&&!closing){
                file?.Dispose();file=null;
                tray.ShowBalloonTip(4000,"这段声音没能播放",e.Message,ToolTipIcon.Warning);
            }
        }finally{if(decoding==c)decoding=null;}
    }
    void HandleEvents(){
        while(queue.TryDequeue(out var item)){
            switch(item.type){
                case "usage":if(!prefs.Follow)break;
                    if(!Equals(usage,item.usage))cardDirty=true;
                    usage=item.usage;scanProblem=false;break;
                case "unavailable":scanProblem=prefs.Follow;cardDirty=true;break;
                case "qq":if(prefs.QQ&&now-lastControl>1.5f)Act(Mood.QQ);break;
                case string signal when signal.StartsWith("ask:",StringComparison.Ordinal):
                    if(prefs.Follow&&(chat?.MatchesQuestion(signal)??ChatWindow.SavedQuestion(signal)))Act(Mood.Question);
                    break;
                case "work":workTime=now;thinkTime=-200;break;
                case "think":thinkTime=now;workTime=now;break;
                case "done":workTime=thinkTime=-200;if(prefs.Follow&&now-lastControl>1.5f)Act(Mood.Done);break;
                case "idle":workTime=thinkTime=-200;break;
            }
        }

    }
    Mood MoodForFrame(){
        if(now<until)return action;
        if(IsLow)return Mood.Tired;
        if(file?.Playing==true||chat?.ReplyPlaying==true||audio.Open>.055f)return Mood.Idle;
        if(prefs.Follow&&now-workTime<50){
            if(now-thinkTime<3.6f||now-workTime is >7 and <12)return Mood.Think;
            return Mood.Focus;
        }
        if(prefs.AutoPeek&&!pinned&&now>autoAt&&!menuVisible&&!cardWanted&&!dragging){
            autoStop=now+9.5f+random.NextSingle()*9;
            autoAt=now+130+random.Next(240);
        }
        if(prefs.Night&&snooze>420&&!peek)return Mood.Sleep;
        return Mood.Idle;
    }
    void Tick(){
        now=(float)clock.Elapsed.TotalSeconds;
        HandleEvents();
        if(locked||manualHide){stroke.Reset();last=now;timer.Interval=250;return;}
        RefreshDock();
        if(!Visible&&!restorePending){last=now;timer.Interval=220;return;}
        var cursor=Cursor.Position;
        if(!test)SampleStroke(cursor,prefs.SlidePoke&&!prefs.Pass&&PrimaryHeld(),Environment.TickCount64);
        if(cursor!=lastMouse){hover=now;lastMouse=cursor;}
        audio.Update();
        timer.Interval=dragging?12:Math.Abs(drive.Peek-(peek?1f:0f))>.001f||cardMoving||transition.Pending||drive.ReceiptActive||now-returnAt<.25f||now-hover<1.8f||now<until||file!=null||chat?.ReplyPlaying==true||audio.Open>.01f||now-stageStart<1?16:31;
        float dt=now-last;last=now;
        if(dt<.003f)return;
        LastInput li=new(){size=8};if(GetLastInputInfo(ref li))snooze=unchecked((uint)Environment.TickCount-li.time)/1000f;
        var mood=MoodForFrame();
        float trans=Math.Clamp((now-stageStart)/.38f,0,1);
        if(pendingToggle&&trans>=.5f){
            movingMini=prefs.Mini=!movingMini;BoundsForModel();pendingToggle=false;cardDirty=true;
            if(chatArt!=null){
                var old=chatArt;
                chatArt=new ModelPortrait(active);
                Icon=tray.Icon=chatArt.Icon;
                if(chat is {IsDisposed:false})chat.SetPortrait(chatArt);
                old.Dispose();
            }
        }
        float arriving=prefs.BillMotion?Math.Clamp((now-returnAt)/.184f,.04f,1):1;
        arriving=1-MathF.Pow(1-arriving,3);
        float zoom=(1-.17f*MathF.Sin(trans*MathF.PI))*(.96f+.04f*arriving);
        float voice=prefs.Audio?audio.Open:0,vowel=prefs.Audio?audio.Form:0;
        if(file!=null){
            if(!file.Playing){file.Dispose();file=null;}
            else {
                try{(voice,vowel)=file.At(file.Position+.018);}
                catch(InvalidOperationException){StopVoice();}
            }
        }
        if(chat!=null&&chat.ReplyPose(out var replyOpen,out var replyForm)){
            voice=replyOpen;vowel=replyForm;lastAudio=now;
        }
        float tx=prefs.AutoLook?MathF.Tanh((cursor.X-x-stage.center.X)/(365*dpi)):0;
        float ty=prefs.AutoLook?MathF.Tanh((visibleY+stage.center.Y-cursor.Y)/(316*dpi)):0;
        if(voice>.015f)lastAudio=now;
        drive.Step(active,dt,mood,tx,ty,peek,prefs.Night,voice,vowel,voiceActive:file!=null||audio.ScorePlaying||now-lastAudio<.32f);
        var byteAlpha=(byte)Math.Clamp(255*arriving*MathF.Abs(MathF.Cos(trans*MathF.PI)),0,255);
        if(frameNo==0||drive.Peek is >.01f and <.99f)cardDirty=true;
        bool aa=stage.Hardware?w<1500:w<930;
        stage.Paint(active,drive,w,h,zoom,aa);
        // Reuse the normal frame. A peeking model is deliberately clipped at the eyes.
        if(chatArt!=null&&chat?.Visible==true&&now>=nextChatFrame&&drive.Peek<.01f&&trans>=1){
            chat.RefreshPortrait(stage);
            nextChatFrame=now+.08f;
        }
        ShowBuffer(stage.pixels,w,h,new Point(x,visibleY),test?(byte)0:byteAlpha);
        if(restorePending){restorePending=false;if(!Visible)Show();}
        DrawCard();frameNo++;
        if(chat?.Visible==true)chat.Follow(new Rectangle(x,y,w,h),area);
        if(test&&!fixture)TestWindow();
    }
    int check;
    void TestWindow(){
        if(now>1&&check==0){check=1;Pin(true);}
        if(now>2.4&&check==1){check++;Core.Save(stage.pixels,w,h,"qa/window-peek.png");Pin(false);Toggle();}
        if(now>4.4&&check==2){check++;Core.Save(stage.pixels,w,h,"qa/window-bust.png");Act(Mood.Poke);prefs.Clothes=Outfit.Night;}
        if(now>5.25&&check==3){check++;Core.Save(stage.pixels,w,h,"qa/window-night.png");Toggle();}
        if(now>6.27&&check==4){check++;File.WriteAllText("qa/window.log",$"renderer={stage.Backend} handle={Handle!=0} frames={frameNo} elapsed={now:F3} finalQ={movingMini} bounds={Bounds} physical={LiveRect} expected={x},{y},{w},{h} visible={Visible} screen={area}");Close();}
    }


    void ShowMenu(){
        if(menuVisible)return;
        menu?.Dispose();
        menu=new ContextMenuStrip{Font=new Font("Microsoft YaHei UI",10f),ShowImageMargin=false,ShowCheckMargin=true,BackColor=Color.FromArgb(255,251,244),ForeColor=Color.FromArgb(65,43,59)};
        ToolStripMenuItem Add(ToolStripItemCollection list,string label,Action? fn=null,bool ticked=false){
            var a=new ToolStripMenuItem(label){Checked=ticked,Padding=new Padding(7,4,10,4)};
            if(fn!=null)a.Click+=(_,_)=>{lastControl=now;fn();};list.Add(a);return a;
        }
        ToolStripMenuItem A(string label,Action? fn=null,bool marked=false)=>Add(menu.Items,label,fn,marked);
        if(!Visible){
            if(waitingForHost)A("叫回桌面并解除绑定",()=>{AnchorTo(false);Recall();});
            else A("叫桌宠回来",Recall);
        }
        A( "打开聊天    "+KeyMap.Name(KeyMap.Current.Click[0]),OpenChat);
        A("按键映射与录音",()=>{KeyMap.Edit(null);chat?.UpdateTips();});
        A(peek?"探出头来":"趴在底边偷看",()=>Pin(!peek),peek);
        A(Core.UseCubism?(movingMini?"换成半身立绘":"换成 Q 版"):(movingMini?"换成大鸟":"换成小鸟"),Toggle);
        A(cardWanted?"收起剩余额度":"显示剩余额度",Bubble);
        var window=A(attached?"已绑定 "+gpt.App:"绑定 GPT 窗口",null,prefs.SnapToGpt).DropDownItems;
        Add(window,prefs.SnapToGpt?"解除窗口绑定":"绑定 ChatGPT 或 Codex",()=>AnchorTo(!prefs.SnapToGpt));
        Add(window,"窗口关闭或最小化时一起隐藏",()=>FollowVisibility(!prefs.HideWithGpt),prefs.HideWithGpt);
        Add(window,"靠近窗口角落时吸附",()=>prefs.Magnetic=!prefs.Magnetic,prefs.Magnetic);
        window.Add(new ToolStripSeparator());
        foreach(var (name,corner) in new[]{("右下角",SeatCorner.BottomRight),("左下角",SeatCorner.BottomLeft),("右上角",SeatCorner.TopRight),("左上角",SeatCorner.TopLeft)}){
            Add(window,name,()=>AnchorTo(true,corner),prefs.SnapToGpt&&prefs.DockX==null&&prefs.GptCorner==corner);
        }
        if(prefs.DockX!=null)Add(window,"自由位置 · 拖动调整",null,true).Enabled=false;
        if(!attached&&prefs.SnapToGpt)Add(window,waitingForHost?"正在等 "+prefs.DockApp+" 重新打开":"等待可见的 GPT 窗口").Enabled=false;
        var acts=A("动作与表情").DropDownItems;
        string[] labels=["回到待机","认真干活","歪头思考","完成啦","戳一戳 · 鼓脸瞪你","额度见底","收到消息","眨一只眼","吓一跳","脸红","眼泪汪汪","打瞌睡","笑眯眯","冒冷汗","左右歪头 · 啊？"];
        for(int i=0;i<labels.Length;i++){var a=(Mood)i;Add(acts,labels[i],()=>Act(a),drive.Active==a);}
        var clothes=A("换衣服").DropDownItems;
        Add(clothes,"跟随时间   22:00 – 07:00",()=>prefs.Clothes=Outfit.Auto,prefs.Clothes==Outfit.Auto);
        Add(clothes,Core.UseCubism?"CLAY 舞台服":"晴日金羽",()=>prefs.Clothes=Outfit.Day,prefs.Clothes==Outfit.Day);
        Add(clothes,Core.UseCubism?"月牙睡衣":"星夜蓝羽",()=>prefs.Clothes=Outfit.Night,prefs.Clothes==Outfit.Night);
        var voice=A("声音与口型").DropDownItems;
        var pop=Add(voice,"戳戳音效   "+(prefs.PokeVolume==0?"静音":prefs.PokeVolume+"%")).DropDownItems;
        foreach(int level in new[]{0,25,55,80,100}){
            Add(pop,level==0?"静音":level+"%",()=>{
                prefs.PokeVolume=level;
                chime.PlayPoke(level);
            },prefs.PokeVolume==level);
        }
        Add(voice,"跟随 Synthesizer V Studio 2",()=>audio.Enabled=prefs.Audio=!prefs.Audio,prefs.Audio);
        Add(voice,audio.State).Enabled=false;
        if(prefs.Audio&&!audio.ScoreActive)Add(voice,"重新连接 SV2 音频",audio.Reconnect);
        if(audio.ScoreActive)Add(voice,"停止 SV2 口型脚本",()=>{
            try{File.WriteAllText(ScoreLip.PathFor("stop"),"stop");}
            catch(Exception ex){tray.ShowBalloonTip(4000,"脚本未停止",ex.Message,ToolTipIcon.Warning);}
        });
        else if(prefs.Audio)Add(voice,"SV2 → 脚本 → Shian → 诗岸口型同步").Enabled=false;
        Add(voice,"播放 WAV…",()=>{
            using OpenFileDialog ofd=new(){Filter="WAV 音频|*.wav",RestoreDirectory=true,Title="选择本机 WAV 文件"};
            if(ofd.ShowDialog()==DialogResult.OK)Play(ofd.FileName);
        });
        if(file!=null||decoding!=null||chat?.ReplyPlaying==true)Add(voice,"停止播放",StopVoice);
        var react=A("自动互动").DropDownItems;
        Add(react,"按住左键路过戳戳",()=>{prefs.SlidePoke=!prefs.SlidePoke;stroke.Reset();},prefs.SlidePoke);
        Add(react,"视线跟随鼠标",()=>prefs.AutoLook=!prefs.AutoLook,prefs.AutoLook);
        Add(react,"读取 Codex 用量与任务",()=>{prefs.Follow=!prefs.Follow;Listen();},prefs.Follow);
        Add(react,"读取本地 QQ 事件并挥手",()=>{prefs.QQ=!prefs.QQ;Listen();},prefs.QQ);
        Add(react,"空闲时偶尔偷看",()=>prefs.AutoPeek=!prefs.AutoPeek,prefs.AutoPeek);
        Add(react,"贴到物理屏幕底边",()=>prefs.Physical=!prefs.Physical,prefs.Physical);
        var data=A("用量手账").DropDownItems;
        var bell=Add(data,"开合音效   "+(prefs.BillVolume==0?"静音":prefs.BillVolume+"%")).DropDownItems;
        foreach(int level in new[]{0,25,55,80,100}){
            Add(bell,level switch{0=>"静音",25=>"轻声   25%",55=>"标准   55%",_=>level+"%"},()=>{
                prefs.BillVolume=level;chime.Play(true,level);
            },prefs.BillVolume==level);
        }
        if(chime.Error!="")Add(bell,"暂时无法输出声音").Enabled=false;
        Add(data,"开合动画与抬眼动作",()=>SetBillMotion(!prefs.BillMotion),prefs.BillMotion);
        data.Add(new ToolStripSeparator());
        Add(data,"近七日用量和费用",()=>OpenPage(Page.Week));
        Add(data,"今天的模型与缓存",()=>OpenPage(Page.Split));
        Add(data,"更新本机记录",()=>account.Refresh=true);
        var alarm=Add(data,"额度提醒   "+prefs.QuotaAlert+"%").DropDownItems;
        foreach(int n in new[]{5,10,15,20,25,30})Add(alarm,"剩余 "+n+"% 时没电",()=>prefs.QuotaAlert=n,prefs.QuotaAlert==n);
        if(usage!=null){
            data.Add(new ToolStripSeparator());
            Add(data,usage.Ready?$"今日   {usage.Today.Tokens:N0} Tokens":"正在读取本机用量…").Enabled=false;
            Add(data,$"API 等值   {usage.Money}    ·    {usage.Today.Coverage:P1} 已定价").Enabled=false;
            foreach(var m in usage.Today.Models.Take(5))Add(data,$"{m.Name}   {m.Requests:N0} 次    {m.Money}").Enabled=false;
            foreach(var slot in usage.Windows.Where(v=>v.ResetsAt==null||v.ResetsAt>DateTimeOffset.Now.ToUnixTimeMilliseconds()))Add(data,$"{slot.Label}   剩余 {slot.Remaining:0.#}%").Enabled=false;
            if(usage.Quota!=null)Add(data,$"额度更新于 {DateTimeOffset.FromUnixTimeMilliseconds(usage.Quota.Captured).ToLocalTime():MM.dd HH:mm}").Enabled=false;
            if(usage.Incomplete)Add(data,"部分用量记录暂时不可用").Enabled=false;
        }
        if(scanProblem)Add(data,"本地索引读取失败，稍后重试").Enabled=false;
        menu.Items.Add(new ToolStripSeparator());
        var scale=A($"大小与位置   {prefs.Zoom}%").DropDownItems;
        foreach(int percent in new[]{65,80,100,125,150,180,210})Add(scale,percent+"%",()=>ResizeTo(percent),prefs.Zoom==percent);
        Add(scale,"回到右下角",Home);
        if(Core.UseCubism)Add(scale,"显卡抗锯齿",()=>{prefs.Hardware=!prefs.Hardware;stage.SetHardware(prefs.Hardware);},prefs.Hardware);
        Add(scale,stage.Hardware?"显卡绘制 · "+stage.Backend.Split('/')[0]:"软件绘制").Enabled=false;
        A("鼠标穿透 · 托盘可恢复",()=>{prefs.Pass=!prefs.Pass;PassThrough(prefs.Pass);},prefs.Pass);
        var startup=LoginStartup.Enabled;
        A("开机自启动",()=>{
            try{LoginStartup.Set(startup!=true);}
            catch(Exception ex){tray.ShowBalloonTip(4500,"无法更改开机自启动",ex.Message,ToolTipIcon.Warning);}
        },startup==true);
        if(Visible)A("暂时隐藏",()=>Suspend(true));
        A("退出",Close);
        menu.Closed+=(_,_)=>menuVisible=false;
        menuVisible=true;menu.Show(Cursor.Position);
    }
    protected override void OnFormClosed(FormClosedEventArgs e){
        closing=true;timer.Stop();timer.Dispose();
        timeEndPeriod(1);SystemEvents.DisplaySettingsChanged-=OnDisplay;SystemEvents.SessionSwitch-=OnSession;
        if(!test)prefs.Save();
        chat?.Dispose();
        tray.Visible=false;tray.Dispose();menu?.Dispose();card.Dispose();chime.Dispose();audio.Dispose();account.Dispose();StopVoice();stage.Dispose();q.Dispose();portrait?.Dispose();
        chatArt?.Dispose();
        base.OnFormClosed(e);
    }
}
