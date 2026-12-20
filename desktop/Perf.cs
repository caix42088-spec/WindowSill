using System.Diagnostics;
namespace WindowSill;
static class Perf{
    public static int Check(bool accelerated=false){
        foreach(var name in new[]{"ShianQ","Shian"}){
            bool mini=name=="ShianQ";var clock=Stopwatch.StartNew();
            using Core r=new("models",name,mini?1:2);
            var load=clock.ElapsedMilliseconds;
            using var stage=new Stage();stage.SetHardware(accelerated);
            using var baseline=new Stage();
            foreach(var aa in new[]{true,false}){
                Motion drive=new(144);
                int w=mini?290:582,h=mini?252:534;
                int ticks=mini?156:87;
                var list=new List<double>(); double steps=0;
                for(int i=0;i<ticks;i++){
                    var b=Stopwatch.GetTimestamp();
                    drive.Step(r,1/60f,i<ticks*.5?Mood.Think:Mood.QQ,MathF.Sin(i*.08f),-.5f,false,false);
                    var step=Stopwatch.GetTimestamp();
                    stage.Paint(r,drive,w,h,1,aa);
                    if(i==8&&aa&&accelerated){
                        Console.WriteLine(stage.Backend);
                        baseline.Paint(r,drive,w,h,1,aa);
                        Core.Save(stage.pixels,w,h,$"qa/{name}-gl.png");Core.Save(baseline.pixels,w,h,$"qa/{name}-cpu.png");
                        double diff=0;
                        for(int k=0;k<w*h;k++)for(int j=0;j<32;j+=8)
                            diff+=Math.Abs(((stage.pixels[k]>>j)&255)-(float)((baseline.pixels[k]>>j)&255));
                        Console.WriteLine($"GPU vs CPU mean error {diff/(4*w*h):F4}");
                    }
                    if(i>10){steps+=Stopwatch.GetElapsedTime(b,step).TotalMilliseconds;list.Add(Stopwatch.GetElapsedTime(b).TotalMilliseconds);}
                }
                list.Sort();
                Console.WriteLine($"{name} {w}x{h} AA={aa} init_ms={load} drive={steps/list.Count:F2} ms total_ms={list.Average():F2} p50={list[list.Count/2]:F2} p95={list[(int)(list.Count*.95)]:F2}");
            }
        }
        return 0;
    }
}
