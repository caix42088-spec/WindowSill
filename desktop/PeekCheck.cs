using System.Text.Json;
namespace WindowSill;
static class PeekCheck {
    public static int Run(){
        bool ok=true;
        using var stage=new Stage();
        stage.SetHardware(true);
        foreach(string model in new[]{"ShianQ","Shian"}){
            using var core=new Core("models",model);
            int h=model=="ShianQ"?252:534,w=model=="ShianQ"?290:582;
            var motion=new Motion(12);
            float last=0,jump=0,first=0,prev=0;
            int minPixels=int.MaxValue;
            // Release right at the deepest part of a dip; reverse direction twice.
            for(int i=0;i<366;i++){
                bool peek=i<258||i is >=266 and <274;
                float dt=i==258?.085f:1/60f;
                motion.Step(core,dt,Mood.Idle,0,0,peek,false,autoBlink:false);
                if(i<253)continue;
                stage.Paint(core,motion,w,h,1,false);
                int opaque=stage.pixels.Count(p=>(p>>24)>70);
                minPixels=Math.Min(minPixels,opaque);
                float eye=stage.center.Y+(680-h)*Math.Clamp(motion.Peek,0,1);
                if(i>253)jump=Math.Max(jump,Math.Abs(eye-last));
                if(i==258)first=Math.Abs(eye-last);
                last=eye;prev=motion.Peek;
            }
            bool passed=first<30&&jump<73&&minPixels>500&&prev<.002f;
            Console.WriteLine(JsonSerializer.Serialize(new{model,first,jump,minPixels,prev,passed}));
            ok&=passed;
        }
        return ok?0:1;
    }
}
