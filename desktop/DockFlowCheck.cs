using System.Diagnostics;
using System.Text.Json;
namespace WindowSill;

// Run the actual WinForms timer with a dedicated, transparent target. No input,
// activation, saved preferences or messages to any other process are needed.
static class DockFlowCheck {
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern nint SendMessageW(nint hwnd,uint msg,nint wParam,nint lParam);
    sealed class Target:Form {
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle&=~(0x80|0x08000000);return p;}
        }
        internal Target(){
            Text="WindowSill.DockFixture";
            ShowInTaskbar=false;Opacity=0;StartPosition=FormStartPosition.Manual;
            var area=Screen.PrimaryScreen!.WorkingArea;
            Bounds=new Rectangle(area.X+30,area.Y+30,Math.Min(area.Width-60,870),Math.Min(area.Height-60,701));
        }
    }
    static void Pump(int ms){
        var timer=Stopwatch.StartNew();
        while(timer.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(4);}
    }
    public static int Run(){
        Directory.CreateDirectory("qa");
        // Exercise a remapped ledger double-click without changing the user's saved bindings.
        var keys=new KeyMap {Click=[Keys.Alt,Keys.None,Keys.Control,Keys.Shift]};
        using var pet=new Pet(true,null,new GptWindow(true),keys);
        using var first=new Target();using var next=new Target();
        var log=new List<object>();
        JsonElement State()=>JsonSerializer.Deserialize<JsonElement>(pet.Status());
        JsonElement Expect(string name,bool visible,bool attached,bool waiting=false,bool manual=false,bool bill=false,bool? moving=null){
            var t=Stopwatch.StartNew();
            while(true){
                Pump(25);
                var s=State();
                bool Check(string id,bool val)=>s.GetProperty(id).GetBoolean()==val;
                if(Check("visible",visible)&&Check("docked",attached)&&Check("waitingForHost",waiting)&&Check("manualHide",manual)
                    &&Check("card",bill)&&(!moving.HasValue||Check("cardMoving",moving.Value))&&s.GetProperty("frames").GetInt32()>0){
                    log.Add(new{name,visible,attached,waiting,manual,bill,ms=t.ElapsedMilliseconds});
                    Console.WriteLine($"{name} OK ({t.ElapsedMilliseconds}ms)");
                    return s;
                }
                if(t.ElapsedMilliseconds>4000)throw new InvalidDataException(name+" "+s.GetRawText());
            }
        }
        void Stroke(string rig){
            var seat=pet.LiveRect;
            var face=pet.FaceCenter;
            Point At(int offset)=>pet.PointToScreen(new Point(face.X+pet.Width*offset/100,face.Y));
            var outside=pet.PointToScreen(new Point(-12,face.Y));
            var left=At(-5);
            var start=Environment.TickCount64;
            // A Shift-only mouse move and a brief left-button pass must be inert.
            foreach(int x in new[]{face.X-12,face.X+12})SendMessageW(pet.Handle,0x200,4,x|(face.Y<<16));
            pet.SampleStroke(outside,true,start);
            pet.SampleStroke(left,true,start+35);
            pet.SampleStroke(left,false,start+50);
            Pump(65);
            if(State().GetProperty("animation").GetString()=="Poke")throw new Exception("stroke false positive");
            pet.SampleStroke(outside,true,Environment.TickCount64);
            Pump(180);
            pet.SampleStroke(left,true,Environment.TickCount64);
            Pump(290);
            var s=State();
            if(s.GetProperty("animation").GetString()!="Poke"||s.GetProperty("pokeSide").GetInt32()!=-1)
                throw new Exception($"{rig} first stroke at {face}, {s.GetProperty("animation")}, side {s.GetProperty("pokeSide")}");
            pet.SampleStroke(left,true,Environment.TickCount64);
            if(State().GetProperty("pokeAge").GetSingle()<.20f)throw new Exception("stationary retrigger");
            face=pet.FaceCenter;
            pet.SampleStroke(outside,true,Environment.TickCount64);
            pet.SampleStroke(At(6),true,Environment.TickCount64);
            Pump(75);
            s=State();
            if(s.GetProperty("pokeSide").GetInt32()!=1||s.GetProperty("pokeAge").GetSingle()>.23f||seat!=pet.LiveRect)
                throw new Exception(rig+" return stroke");
            pet.SampleStroke(At(6),false,Environment.TickCount64);
            Console.WriteLine(rig+" left hold pass OK");
        }
        void DoubleTap(string rig,bool pinned,bool wasOpen){
            var wait=Stopwatch.StartNew();
            while((Control.ModifierKeys&(Keys.Control|Keys.Shift))!=0&&wait.ElapsedMilliseconds<3000)Pump(30);
            int xy=(pet.Width/2)|((pet.Height/2)<<16);
            // Win32 sends WM_LBUTTONDBLCLK in place of the second WM_LBUTTONDOWN.
            void Tap(uint msg){
                SendMessageW(pet.Handle,msg,1,xy);
                SendMessageW(pet.Handle,0x202,0,xy);
            }
            Tap(0x201);Pump(108);
            if(State().GetProperty("cardWanted").GetBoolean()==wasOpen)throw new Exception("first tap did not toggle bill");
            Tap(0x203);Pump(425);
            var s=Expect($"double tap {rig} pinned={pinned} bill={wasOpen}",true,true,bill:wasOpen,moving:false);
            if(s.GetProperty("model").GetString()!=rig||s.GetProperty("pinned").GetBoolean()!=pinned||
                !s.GetProperty("ready").GetBoolean()||s.GetProperty("cardWanted").GetBoolean()!=wasOpen)
                throw new Exception("double tap changed model, pose or bill state");
        }
        try{
            pet.Show();Expect("no target before first dock",true,false);
            first.Show();Expect("first dock",true,true);
            using(var sibling=new Target()){
                sibling.Size=new Size(first.Width+130,first.Height+50);sibling.Show();
                first.Hide();Expect("locked even with visible sibling",false,false,true);
                first.Show();var original=Expect("original restored despite larger sibling",true,true);
                if(original.GetProperty("hostHandle").GetInt64()!=first.Handle.ToInt64())throw new Exception("switched host");
                int xy=pet.Width/2|(pet.Height/2<<16);
                SendMessageW(pet.Handle,0x201,1,xy);
                var drag=Cursor.Position;drag.Offset(-190,-108);
                pet.DragTo(drag);
                SendMessageW(pet.Handle,0x202,0,xy);
                Pump(150);var free1=Expect("drag retains binding",true,true);
                if(free1.GetProperty("dockX").GetDouble() is <=0 or >=1||free1.GetProperty("dockY").GetDouble() is <=0 or >=1)throw new Exception("not a free drag");
                var seat=pet.LiveRect;
                first.Left+=32;first.Top+=21;Pump(220);seat.Offset(32,21);
                if(pet.LiveRect!=seat)throw new Exception("did not stay relative");
                var originalSize=first.Size;first.Size=new Size(620,460);Pump(225);
                if(!GptWindow.ReadFrame(first.Handle,out var small)||!small.Contains(pet.LiveRect))throw new Exception("outside resized host");
                first.Size=originalSize;Pump(225);
                if(pet.LiveRect!=seat)throw new Exception("resize drift");
                pet.Command("peek-on");Pump(430);
                first.WindowState=FormWindowState.Minimized;Expect("minimize in free peek",false,false,true);
                first.WindowState=FormWindowState.Normal;Expect("free peek back",true,true);
                pet.Command("peek-off");Pump(1200);
                if(pet.LiveRect!=seat||State().GetProperty("peekAmount").GetSingle()>.002)throw new Exception("return drift");
                Expect("free position restored",true,true);
            }
            Stroke("ShianQ");
            DoubleTap("ShianQ",false,false);
            pet.Command("bill-on");Expect("bill visible",true,true,bill:true,moving:false);
            DoubleTap("ShianQ",false,true);
            pet.Command("bust");
            var loading=Stopwatch.StartNew();
            while(State().GetProperty("model").GetString()!="Shian"&&loading.ElapsedMilliseconds<5000)Pump(35);
            Pump(300);
            Stroke("Shian");
            DoubleTap("Shian",false,true);
            pet.Command("mini");Pump(550);
            first.Hide();var paused=Expect("target hidden with bill",false,false,true);
            Pump(520);
            if(State().GetProperty("frames").GetInt32()!=paused.GetProperty("frames").GetInt32())throw new Exception("hidden pet still rendering");
            first.Show();Expect("return from tray, no stale bill",true,true);
            first.WindowState=FormWindowState.Minimized;
            Expect("minimize",false,false,true);
            first.WindowState=FormWindowState.Normal;
            Expect("restore",true,true);
            pet.Command("bill-more");Expect("expanded",true,true,bill:true);
            using var stillOpen=new Target();
            stillOpen.Show();Pump(100);
            first.Close();Expect("close",false,false,true);
            Pump(1010);Expect("no takeover by existing sibling after close",false,false,true);
            var corner=State().GetProperty("corner").GetString();
            next.Location=new Point(next.Left+23,next.Top+5);
            next.Show();var back=Expect("new window handle",true,true);
            stillOpen.Close();
            if(corner!=back.GetProperty("corner").GetString()||!GptWindow.ReadFrame(next.Handle,out var r)||r.ToString()!=back.GetProperty("area").GetString())throw new Exception("lost new frame");
            pet.Command("hide");Expect("manual hide",false,true,manual:true);
            next.Hide();Pump(270);next.Show();Pump(1120);
            Expect("manual hide survives reopen",false,true,manual:true);
            pet.Command("show");Expect("manual recall",true,true);
            pet.Command("dock-desktop");next.Hide();Expect("optional desktop fallback",true,false);
            next.Show();Expect("reattach in fallback mode",true,true);
            pet.Command("dock-hide");next.Hide();Expect("hide enabled again",false,false,true);
            pet.Command("show");Expect("recall cannot cancel binding",false,false,true);
            pet.Command("undock");Expect("manual unbind",true,false);
            next.Show();Pump(965);
            var free=Expect("undock respected",true,false);
            if(free.GetProperty("snap").GetBoolean())throw new Exception("unexpected redock");
            pet.Command("dock-tl");Expect("top-left",true,true);
            pet.Command("peek-on");pet.Command("bill-today");
            Expect("bill in peek",true,true,bill:true,moving:false);
            DoubleTap("ShianQ",true,true);
            next.Hide();Expect("hidden from peek",false,false,true);
            pet.Command("undock");Expect("undock from tray",true,false);
            if(!State().GetProperty("pinned").GetBoolean())throw new Exception("lost peek preference");
            pet.Command("dock");next.Show();Expect("last dock",true,true);
            next.Close();Expect("last close",false,false,true);
            var report=new{passed=log.Count,checks=log,ownWindowsOnly=true};
            File.WriteAllText("qa/dock-flow.json",JsonSerializer.Serialize(report));
            return 0;
        }finally{pet.Close();}
    }
}
