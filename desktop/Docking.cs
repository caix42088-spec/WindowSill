using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace WindowSill;

enum SeatCorner { BottomRight, BottomLeft, TopRight, TopLeft }
static class Seat {
    public static Point Corner(Rectangle rect,Size pet,SeatCorner side,float dpi){
        int space=Math.Min(Math.Max(0,rect.Width-pet.Width),(int)Math.Round(8*dpi));
        int topGap=Math.Min(Math.Max(0,rect.Height-pet.Height),(int)Math.Round(37*dpi));
        int x=side is SeatCorner.BottomLeft or SeatCorner.TopLeft?rect.Left+space:rect.Right-pet.Width-space;
        int y=side is SeatCorner.TopLeft or SeatCorner.TopRight?rect.Top+topGap:rect.Bottom-pet.Height;
        return new Point(x,y);
    }
    public static SeatCorner? Near(Rectangle rect,Rectangle pet,float scale){
        if(rect.Width<pet.Width||rect.Height<pet.Height)return null;
        SeatCorner? found=null;double best=56*scale;
        foreach(var a in Enum.GetValues<SeatCorner>()){
            var corner=Corner(rect,pet.Size,a,scale);
            double dist=Math.Max(Math.Abs(corner.X-pet.Left),Math.Abs(corner.Y-pet.Top));
            if(dist<best){best=dist;found=a;}
        }
        return found;
    }
}
sealed class GptWindow {
    // The lifecycle check uses a transparent window in its own process.
    // Production discovery only includes native ChatGPT and Codex windows.
    readonly bool localFixture;
    public GptWindow(bool localFixture=false){this.localFixture=localFixture;}
    [StructLayout(LayoutKind.Sequential)]struct RectI{public int l,t,r,b;}
    [DllImport("user32.dll")]static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint h,out uint id);
    [DllImport("user32.dll")]static extern bool IsWindow(nint h);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")]static extern bool IsIconic(nint h);
    [DllImport("user32.dll")]static extern int GetWindowLongW(nint h,int prop);
    [DllImport("user32.dll")]static extern bool GetWindowRect(nint h,out RectI r);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]static extern int Bounds(nint h,int attr,out RectI r,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]static extern int Cloak(nint h,int attr,out int flags,int size);
    delegate bool EachWindow(nint h,nint arg);
    [DllImport("user32.dll")]static extern bool EnumWindows(EachWindow fn,nint arg);
    nint target;
    uint owner;
    readonly HashSet<(nint hwnd,uint pid)> siblings=[];
    public long Handle=>target.ToInt64();
    public uint Owner=>owner;
    public void Release(){
        target=0;owner=0;App="";searchAt=0;siblings.Clear();
    }
    public void Restore(long handle,uint pid,string name){
        if(handle==0||pid==0||name==""||!IsWindow((nint)handle))return;
        GetWindowThreadProcessId((nint)handle,out uint actual);
        if(actual!=pid)return;
        try{
            using var process=Process.GetProcessById((int)pid);
            if(process.ProcessName!=name)return;
            target=(nint)handle;owner=pid;App=name;
        }catch(ArgumentException){}catch(InvalidOperationException){}
    }
    long searchAt;
    nint prevFront;
    string lastFilter="";
    public string App{get;private set;}="";
    public static bool ReadFrame(nint hwnd,out Rectangle frame){
        frame=Rectangle.Empty;
        if(hwnd==0||!IsWindow(hwnd)||!IsWindowVisible(hwnd)||IsIconic(hwnd))return false;
        if(Cloak(hwnd,14,out int cloak,4)==0&&cloak!=0)return false;
        if(Bounds(hwnd,9,out var rect,16)!=0&&!GetWindowRect(hwnd,out rect))return false;
        var win=Rectangle.FromLTRB(rect.l,rect.t,rect.r,rect.b);
        if(win.Width<280||win.Height<200)return false;
        // Keep the active character and popup on one visible desktop, including negative monitor coordinates.
        var screen=Screen.FromRectangle(win).WorkingArea;
        frame=Rectangle.Intersect(win,screen);
        return frame.Width>=265&&frame.Height>=195;
    }
    bool Active(out Rectangle frame){
        frame=Rectangle.Empty;
        if(target==0)return false;
        GetWindowThreadProcessId(target,out uint pid);
        return owner==pid&&ReadFrame(target,out frame);
    }
    // Process names and public frame rectangles only. Never open the window contents.
    void Find(nint front,string filter,bool lostHost){
        var ids=new Dictionary<uint,string>();
        if(localFixture)ids[(uint)Environment.ProcessId]="Codex";
        else foreach(var name in new[]{"ChatGPT","Codex","OpenAI.ChatGPT","OpenAI.Codex"}){
            if(filter!=""&&Family(name)!=Family(filter))continue;
            foreach(var p in Process.GetProcessesByName(name)){
                using(p){try{ids[(uint)p.Id]=name;}catch(InvalidOperationException){}}
            }
        }
        long rank=-1;nint winner=0;uint picked=0;
        siblings.RemoveWhere(s=>!IsWindow(s.hwnd)||GetWindowThreadProcessId(s.hwnd,out uint id)==0||id!=s.pid);
        EnumWindows((hwnd,_)=>{
            GetWindowThreadProcessId(hwnd,out uint pid);
            if(!ids.ContainsKey(pid)||(GetWindowLongW(hwnd,-20)&(0x80|0x08000000))!=0)return true;
            // Don't migrate to a sibling that already existed when our host closed.
            if(lostHost&&pid==owner)siblings.Add((hwnd,pid));
            if(siblings.Contains((hwnd,pid))||!ReadFrame(hwnd,out var r))return true;
            long score=(long)r.Width*r.Height;
            if(hwnd==target)score+=1L<<38;
            if(hwnd==front)score+=1L<<42;
            if(score>rank){rank=score;winner=hwnd;picked=pid;}
            return true;
        },0);
        target=winner;owner=picked;App=ids.GetValueOrDefault(picked,"");
    }
    static string Family(string app)=>app.StartsWith("OpenAI.",StringComparison.OrdinalIgnoreCase)?app[7..]:app;
    public bool Locate(out Rectangle bounds,bool force=false,string filter="",bool keep=false){
        if(keep&&target!=0&&IsWindow(target)){
            GetWindowThreadProcessId(target,out uint actual);
            // A minimized/cloaked window is still our host. Do not let a
            // foreground sibling take over when its frame is temporarily absent.
            if(owner==actual)return ReadFrame(target,out bounds);
        }
        long now=Environment.TickCount64;
        nint foreground=GetForegroundWindow();
        bool valid=Active(out bounds);
        if(!force&&filter==lastFilter&&now<searchAt&&foreground==prevFront&&(valid||target==0))return valid;
        prevFront=foreground;lastFilter=filter;
        Find(foreground,filter,keep&&target!=0);
        searchAt=now+(target==0?750:4200);
        return Active(out bounds);
    }
    public static int Check(){
        Directory.CreateDirectory("qa");
        var picker=new GptWindow();bool live=picker.Locate(out var real,true);
        var tests=new List<object>();
        foreach(var dpi in new[]{1f,1.25f,1.5f,2f}){
            foreach(var rect in new[]{new Rectangle(-1644,-112,1385,953),new Rectangle(15,20,924,780),new Rectangle(215,129,860,708)}){
                foreach(var side in Enum.GetValues<SeatCorner>()){
                    var size=new Size((int)(290*dpi),(int)(252*dpi));
                    var point=Seat.Corner(rect,size,side,dpi);Rectangle p=new(point,size);
                    if(!rect.Contains(p)||Seat.Near(rect,p,dpi)!=side)throw new Exception($"Snap failed {rect} {side}");
                    p.Offset(9,-13);
                    if(Seat.Near(rect,p,dpi)!=side)throw new Exception("Magnet");
                    var moved=rect;moved.Offset(186,-19);
                    Point a=Seat.Corner(moved,size,side,dpi);
                    if(a.X-point.X!=186||a.Y-point.Y!=-19)throw new Exception("Follow");
                    tests.Add(new{dpi,rect=rect.ToString(),corner=side.ToString()});
                }
            }
        }
        if(Seat.Near(new Rectangle(30,20,1200,720),new Rectangle(500,300,250,245),1)!=null)throw new Exception("Unintended snap");
        var result=new {live,app=picker.App,target=real.ToString(),placements=tests.Count,release=true};
        string report=JsonSerializer.Serialize(result);
        File.WriteAllText("qa/snap.json",report);Console.WriteLine(report);
        return 0;
    }
}
