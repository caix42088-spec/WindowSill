using System.IO.Pipes;
using System.Text;
namespace WindowSill;
static class Host {
    const string name="WindowSill_Community_1";
    public static int Serve(string[] args){
        using var owned=new Mutex(true,@"Local\"+name,out bool first);
        string command=args.Length!=0?args[0]:"show";
        // A delayed Windows sign-in launch must not recall an already hidden pet.
        if(!first&&command=="--autostart")return 0;
        if(!first){
            using NamedPipeClientStream pipe=new(".",name,PipeDirection.InOut,PipeOptions.CurrentUserOnly);
            pipe.Connect(5500);
            using(var writer=new StreamWriter(pipe,new UTF8Encoding(false),1024,true))writer.WriteLine(command);
            using var reader=new StreamReader(pipe,Encoding.UTF8);
            string? result=reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(6)).GetAwaiter().GetResult();
            if(command=="status")Console.WriteLine(result);
            return 0;
        }
        if(command is "status" or "exit" or "hide" or "stop"){
            if(command=="status")Console.WriteLine("{\"visible\":false,\"running\":false}");return 0;
        }
        using var pet=new Pet(false);
        using CancellationTokenSource stop=new();
        pet.Shown+=(_,_)=>{
            if(args.Length>0&&command!="--autostart")pet.BeginInvoke(()=>pet.Command(command));
            _=Task.Run(async ()=>{
                while(!stop.IsCancellationRequested){
                    try{
                        using NamedPipeServerStream server=new(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                        await server.WaitForConnectionAsync(stop.Token);
                        using StreamReader input=new(server,Encoding.UTF8,detectEncodingFromByteOrderMarks:true,bufferSize:1024,leaveOpen:true);
                        string? line=await input.ReadLineAsync(stop.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(4));
                        if(line!=null&&line.Length<2048&&!pet.IsDisposed){
                            string answer="ok";
                            if(line=="status")answer=(string)pet.Invoke(new Func<string>(pet.Status))!;
                            else if(line!="exit")pet.BeginInvoke(()=>pet.Command(line));
                            using(var output=new StreamWriter(server,new UTF8Encoding(false),1024,true))await output.WriteLineAsync(answer);
                            if(line=="exit"){pet.BeginInvoke(pet.Close);break;}
                        }
                    }catch(OperationCanceledException){break;} catch(InvalidOperationException){break;} catch(IOException){} catch(TimeoutException){}
                }
            });
        };
        Application.Run(pet);stop.Cancel();GC.KeepAlive(owned);return 0;
    }
}
