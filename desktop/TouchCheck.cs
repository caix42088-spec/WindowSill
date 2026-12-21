using System.Numerics;
using System.Text.Json;
namespace WindowSill;
static class TouchCheck {
    static void CheckStroke(){
        foreach(int width in new[]{174,290,580,1220}){
            var stroke=new PokeStroke();
            bool Move(int x,int y,long ms,bool hit=true,bool held=true,long last=-1000)=>
                stroke.Sample(new Point(x,y),held,hit,width,ms,last);
            void Check(bool ok,string why){if(!ok)throw new InvalidDataException($"stroke {width}: {why}");}
            Check(!Move(0,0,0)&&!Move(20,0,300,false)&&!Move(0,0,600),"press on pet stays drag");
            Check(!Move(0,0,620,held:false)&&!Move(-50,0,650,false)&&!Move(0,0,705),"short press");
            Check(!Move(0,0,860)&&!Move(1,2,880),"stationary and jitter");
            Check(Move(12,0,900),"first stroke");
            Check(!Move(15,0,920,last:900)&&!Move(90,0,1110,last:900),"cooldown");
            Check(!Move(90,0,1170)&&!Move(91,1,1200),"stop");
            Check(Move(15,0,1300)&&Move(15,80,1600),"reverse and vertical");
            Check(!Move(16,82,1900)&&!Move(15,80,2100),"hold");
            Check(!Move(-800,40,2200,false)&&Move(-812,40,2230),"re-entry");
            Check(!Move(-100,0,2500,held:false)&&!Move(25,0,2900,held:false),"released");
            Check(!Move(-12,0,3000,false)&&!Move(-12,0,3200),"moving host");
            Check(Move(12,0,3216),"single sample crossing");
            stroke.Reset();
            Check(!Move(100,0,3600),"reset");
        }
    }
    public static int Verify(){
        CheckStroke();
        Directory.CreateDirectory("qa");
        using var stage=new Stage();
        stage.SetHardware(true);
        var summary=new List<object>();
        static Point P(Vector2 xy)=>new((int)MathF.Round(xy.X),(int)MathF.Round(xy.Y));
        foreach(string name in new[]{"ShianQ","Shian"}){
            int frames=0,pokes=0,pins=0,normal=0;
            bool q=name=="ShianQ";
            using var model=new Core("models",name,q?1:2);
            var drive=new Motion(651);
            foreach(float zoom in new[]{.60f,1f,1.8f}){
                int h=(int)((q?252:534)*zoom),w=(int)(h*(q?1.15:1.09));
                foreach(Mood mood in Enum.GetValues<Mood>()){
                    for(int tick=0;tick<90;tick++){
                        float t=tick/60f;
                        drive.Step(model,1/60f,mood,-MathF.Cos(t*5),MathF.Sin(t*6),false,zoom>1);
                        if(tick!=10&&tick!=28&&tick!=67)continue;
                        stage.Paint(model,drive,w,h,1,false);
                        frames++;
                        foreach(var r in new[]{stage.rougeLeft,stage.rougeRight}){
                            var point=P(r);
                            if(!stage.Hit(point)||!stage.Cheek(point,q)||stage.Pin(point))
                                throw new InvalidDataException($"{name} {mood} {tick} cheek {point}");
                            pokes++;
                        }
                        // The center of the triangular clip is hollow. Its hit target also includes the hair below it.
                        var c=P(stage.clip);
                        if(!stage.Hit(c)||!stage.Pin(c)||stage.Cheek(c,q))
                            throw new InvalidDataException($"{name} {mood} {tick} clip {c}");
                        pins++;
                        var n=P(stage.center);
                        if(!stage.Hit(n)||stage.Pin(n)||stage.Cheek(n,q))
                            throw new InvalidDataException($"{name} {mood} {tick} normal {n}");
                        normal++;
                    }
                }
            }
            summary.Add(new{name,frames,pokes,pins,normal});
        }
        var report=JsonSerializer.Serialize(new{stage.Backend,summary});
        File.WriteAllText("qa/touch.json",report);Console.WriteLine(report);
        return 0;
    }
}
