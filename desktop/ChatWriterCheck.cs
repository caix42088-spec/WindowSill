using System.Text.Json;
namespace WindowSill;
static partial class ChatCheck {
    sealed class BlockedCli:IChatCli {
        public int Attempts;
        public bool Unknown,Question;
        public Task<(string id,string reply)> Send(string id,string text,string[] files,bool stream,
                Action<string> display,Action<string> status,CancellationToken ct){
            Attempts++;
            if(Question)throw new ChatCli.InputNeeded();
            if(Unknown)throw new IOException();
            throw new ChatCli.WriterBusy();
        }
        public void Dispose(){}
    }
    static void CheckWriter(Icon icon,Action<bool,string> test){
        var id=Guid.NewGuid().ToString();
        var err=JsonSerializer.SerializeToElement(new{error=new{code=-32600,message=$"thread {id} already has an active writer"}});
        test(ChatCli.WriterConflict("thread/resume",id,err)&&!ChatCli.WriterConflict("turn/start",id,err)
            &&!ChatCli.WriterConflict("thread/resume",Guid.NewGuid().ToString(),err),"writer conflict only before submission and same id");
        JsonElement Info(string type)=>JsonSerializer.SerializeToElement(new{id,status=new{type}});
        test(ChatBridge.Loaded(Info("idle"),id)&&ChatBridge.Loaded(Info("active"),id)
             &&!ChatBridge.Loaded(Info("notLoaded"),id)&&!ChatBridge.Loaded(Info("idle"),"other"),"only loaded desktop owner with exact id");
        var cli=new BlockedCli();
        var main=new Stub();
        var owner=new Stub{Busy=true};
        var cfg=new ChatOptions(Cli:true,CliId:id);
        var actions=new List<Mood>();
        ChatWindow Open()=>new(actions.Add,icon,main,cfg){Opacity=0,Location=new Point(-5000,-5000),
            CliFactory=()=>cli,RelayFactory=value=>value==id?owner:throw new InvalidDataException()};
        using var window=Open();window.Show();
        var editor=window.Controls.OfType<TextBox>().Single();
        var button=window.Controls.OfType<Button>().Single(b=>b.Text=="发送");
        var feed=window.Controls.OfType<ChatWindow.Feed>().Single();
        editor.Text="同一对话";button.PerformClick();
        Until(()=>owner.Ticket!=null&&!editor.ReadOnly);
        test(owner.Sent==1&&main.Sent==0&&owner.Last=="同一对话"&&cli.Attempts==1&&feed.Count==1,"locked CLI goes once to correct desktop thread");
        editor.Text="再补一句";button.PerformClick();Until(()=>owner.Sent==2&&!editor.ReadOnly);
        test(owner.Last=="再补一句"&&main.Sent==0&&cli.Attempts==1&&feed.Count==2,"pending append stays on same route");
        window.Dispose();owner.Busy=false;
        using var resumed=Open();resumed.Show();
        Until(()=>resumed.Connection=="cli"&&owner.Ticket==null&&!resumed.Waiting);
        test(owner.Ticket==null&&resumed.Controls.OfType<ChatWindow.Feed>().Single().Count==1&&resumed.Connection=="cli",
            "resume pending desktop ticket and return to CLI");
        editor=resumed.Controls.OfType<TextBox>().Single();
        button=resumed.Controls.OfType<Button>().Single(b=>b.Text=="发送");
        owner.Offline=true;
        editor.Text="保留草稿";button.PerformClick();Until(()=>!resumed.Waiting);
        test(editor.Text=="保留草稿"&&owner.Sent==2&&main.Sent==0&&cli.Attempts==2,"unavailable owner keeps original draft");
        cli.Unknown=true;owner.Offline=false;
        button.PerformClick();Until(()=>!resumed.Waiting);
        test(editor.Text=="保留草稿"&&owner.Sent==2&&main.Sent==0&&cli.Attempts==3,"transport failure never resends");
        cli.Question=true;actions.Clear();button.PerformClick();Until(()=>!resumed.Waiting);
        test(actions.SequenceEqual(new[]{Mood.Think,Mood.Question})&&editor.Text=="保留草稿"&&owner.Sent==2&&main.Sent==0,"CLI question keeps draft without answering");
    }
}
