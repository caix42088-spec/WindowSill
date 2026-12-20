using System.Text.Json;
using System.Numerics;
using System.Diagnostics;
namespace WindowSill;

unsafe partial class Core {
    static readonly JsonSerializerOptions reportOptions=new(){WriteIndented=true};
    public void BakeLayers(){
        var dir=Path.Combine("qa",Name+"-pose"); Directory.CreateDirectory(dir);
        Reset();Update();
        var rows=new List<object>();
        var alpha=new ReadOnlySpan<float>(opacity,count).ToArray();
        foreach(int i in sorted.ToArray()){
            string id=ids[i];Reset();
            if(id is "MouthInterior" or "Tongue" or "Teeth" or "TongueShade" or "LowerTeeth")Set("ParamMouthOpenY",1);
            if(id.StartsWith("Letter")||id=="Wax")Set("ParamMessage",1);
            if(id=="Droplet")Set("ParamSweat",1);
            if(id.StartsWith("Tear")||id.StartsWith("Drip"))Set("ParamTear",1);
            Update();
            var v=new ReadOnlySpan<Vector2>(positions[i],vcount[i]);
            var mi=Vector2.One*100000;var ma=-mi;
            foreach(var p in v){
                var pos=origin+p*new Vector2(ppu,-ppu);
                mi=Vector2.Min(pos,mi); ma=Vector2.Max(pos,ma);
            }
            int x=(int)MathF.Floor(mi.X)-1, y=(int)MathF.Floor(mi.Y)-1;
            int w=(int)MathF.Ceiling(ma.X)+1-x,h=(int)MathF.Ceiling(ma.Y)+1-y;
            uint[] buf=new uint[w*h];
            Render(buf,w,h,1,origin.X-x,-y,i);
            if(!buf.Any(v=>v>=0x1000000u))throw new InvalidDataException("Empty layer "+id);
            Save(buf,w,h,Path.Combine(dir,id+".png"));
            rows.Add(new{id,x,y,w,h,alpha=alpha[i],order=order[i],mask=maskcount[i]==1?ids[masks[i][0]]:""});
        }
        Reset();Update();
        File.WriteAllText(Path.Combine(dir,"pose.json"),JsonSerializer.Serialize(rows,reportOptions));
        Console.WriteLine($"baked {rows.Count} individual neutral poses.");
    }
    public void Audit(){
        Reset();Update();
        var moves=new List<object>();
        int vertices=0,triangles=0,masking=0;
        if(sorted.Distinct().Count()!=count) throw new InvalidDataException("drawing order");
        for(int i=0;i<count;i++){
            vertices+=vcount[i];triangles+=icount[i]/3;masking+=maskcount[i];
            for(int j=0;j<icount[i];j++)if(indices[i][j]>=vcount[i])throw new InvalidDataException("index "+ids[i]);
            for(int j=0;j<vcount[i];j++)if(!float.IsFinite(uv[i][j].X+uv[i][j].Y)||uv[i][j].X<0||uv[i][j].X>1||uv[i][j].Y<0||uv[i][j].Y>1)throw new InvalidDataException("UV "+ids[i]);
            if(maskcount[i]!=0&&order[masks[i][0]]>=order[i])throw new InvalidDataException("clip order "+ids[i]);
        }
        var unused=new List<string>();
        foreach(string p in parameters.Keys){
            var limits=Range(p);Reset();Set(p,limits[0]);Update();
            var v=Enumerable.Range(0,count).Select(i=>Points(i)).ToArray();
            var a=new ReadOnlySpan<float>(opacity,count).ToArray();
            Set(p,limits[2]);Update();
            float max=0,fader=0;var affected=new List<string>();
            for(int i=0;i<count;i++){
                float unit=0;
                for(int j=0;j<vcount[i];j++){
                    var orig=new Vector2(v[i][j*2],v[i][j*2+1]);
                    var n=Vector2.Distance(positions[i][j],orig)*ppu;
                    if(!float.IsFinite(n))throw new InvalidDataException("NaN "+ids[i]);
                    unit=Math.Max(unit,n);
                }
                var diff=Math.Abs(a[i]-opacity[i]);
                if(!float.IsFinite(diff))throw new InvalidDataException("NaN opacity "+ids[i]);
                if(unit>.001f||diff>.0001f)affected.Add(ids[i]);
                max=Math.Max(max,unit);fader=Math.Max(fader,diff);
            }
            if(affected.Count==0)unused.Add(p);
            moves.Add(new{p,limits,maxShift=max,opacity=fader,affected});
        }
        int frames=0;
        Motion driver=new(1386);var peaks=new float[parameters.Count];var floors=Enumerable.Repeat(float.PositiveInfinity,parameters.Count).ToArray();
        foreach(var mood in Enum.GetValues<Mood>()){
            for(int tick=0;tick<141;tick++){
                float t=frames/60f;frames++;
                driver.Step(this,1f/60,mood,MathF.Sin(t*1.93f),MathF.Cos(t*1.62f),tick<50,tick>80,tick<40?.7f:0);
                for(int i=0;i<parameters.Count;i++){
                    if(val[i]<low[i]-.0001f||val[i]>high[i]+.0001f||!float.IsFinite(val[i]))throw new InvalidDataException($"output {i}");
                    peaks[i]=Math.Max(peaks[i],val[i]);floors[i]=Math.Min(floors[i],val[i]);
                }
                for(int i=0;i<count;i++){
                    for(int j=0;j<vcount[i];j++)if(!float.IsFinite(positions[i][j].X+positions[i][j].Y))throw new InvalidDataException("XY "+ids[i]);
                    if(!float.IsFinite(opacity[i])||opacity[i]<-.001f||opacity[i]>1.001f)throw new InvalidDataException("opacity "+ids[i]);
                }
            }
        }
        var stationary=springs.Where(x=>peaks[parameters[x.id]]-floors[parameters[x.id]]<.01f).Select(s=>s.id).ToArray();
        var stat=new{Name,core=csmGetVersion().ToString("x"),consistent=true,meshes=count,parameters=parameters.Count,physics=springs.Length,vertices,triangles,masking,frames,unused,stationary};
        Console.WriteLine(JsonSerializer.Serialize(stat));
        File.WriteAllText($"qa/{Name}-check.json",JsonSerializer.Serialize(new{stat,moves},reportOptions));
    }
}
