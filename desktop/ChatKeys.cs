using System.Text.Json;
namespace WindowSill;

sealed class KeyMap {
    public static readonly string[] Commands=["发送 / 完成录音","换行","开始或结束录音","试听 / 停止","添加附件","收起 / 取消录音"];
    public static readonly string[] Clicks=["打开聊天","开合用量手账","切换立绘","戳一戳"];
    public static readonly Keys[] Modifiers=[Keys.None,Keys.Control,Keys.Alt,Keys.Shift,Keys.Control|Keys.Alt,
        Keys.Control|Keys.Shift,Keys.Alt|Keys.Shift,Keys.Control|Keys.Alt|Keys.Shift];
    public Keys[] Bindings {get;set;}=[Keys.Enter,Keys.Shift|Keys.Enter,Keys.Control|Keys.R,Keys.Control|Keys.P,Keys.Control|Keys.O,Keys.Escape];
    public Keys[] Click {get;set;}=[Keys.None,Keys.Alt,Keys.Control,Keys.Shift];
    public string OutputId {get;set;}="";
    public bool Review {get;set;}
    static string PathName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WindowSill","chat-keys.json");
    public static KeyMap Current {get;private set;}=Load(PathName);
    public static string Name(Keys k){
        var parts=new List<string>();
        if(k.HasFlag(Keys.Control))parts.Add("Ctrl");
        if(k.HasFlag(Keys.Alt))parts.Add("Alt");
        if(k.HasFlag(Keys.Shift))parts.Add("Shift");
        var code=k&Keys.KeyCode;
        if(code!=Keys.None)parts.Add(code switch{Keys.Enter=>"Enter",Keys.Escape=>"Esc",_=>code.ToString()});
        else parts.Add("左键");
        return string.Join(" + ",parts);
    }
    public static bool Allowed(Keys key){
        var code=key&Keys.KeyCode;
        if(code is Keys.Enter or Keys.Escape or >=Keys.F1 and <=Keys.F12)return key!=(Keys.Alt|Keys.F4);
        if((key&(Keys.Control|Keys.Alt))==0)return false;
        if(key is (Keys.Control|Keys.C) or (Keys.Control|Keys.V) or (Keys.Control|Keys.X) or (Keys.Control|Keys.Z) or (Keys.Control|Keys.A))return false;
        return code is >=Keys.A and <=Keys.Z or >=Keys.D0 and <=Keys.D9 or Keys.Space;
    }
    public bool Valid()=>Bindings.Length==Commands.Length&&Bindings.All(Allowed)&&Bindings.Distinct().Count()==Bindings.Length&&
        Click.Length==Clicks.Length&&Click.All(Modifiers.Contains)&&Click.Distinct().Count()==Click.Length;
    public static KeyMap Load(string path){
        try{var map=JsonSerializer.Deserialize<KeyMap>(File.ReadAllText(path));if(map?.Valid()==true)return map;}catch{}
        return new();
    }
    public void Save(string? path=null){
        if(!Valid())throw new InvalidDataException();
        string file=path??PathName;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file+".tmp",JsonSerializer.Serialize(this));File.Move(file+".tmp",file,true);
        if(path==null)Current=this;
    }
    // Capture Enter/Esc here before WinForms treats them as dialog navigation.
    internal sealed class ShortcutBox:TextBox {
        public Action<Keys>? Pick;
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
            if((keyData&Keys.KeyCode)==Keys.Tab||keyData==(Keys.Alt|Keys.F4))return base.ProcessCmdKey(ref msg,keyData);
            if((keyData&Keys.KeyCode) is not (Keys.ControlKey or Keys.Menu or Keys.ShiftKey))Pick?.Invoke(keyData);
            return true;
        }
    }
    public static void Edit(Form? owner,Action<Form>? inspect=null){
        using var dialog=new Form{Text="按键映射与录音",ClientSize=new Size(418,612),StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent,
            AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96,96),ShowInTaskbar=false,TopMost=true,FormBorderStyle=FormBorderStyle.FixedDialog,
            MaximizeBox=false,MinimizeBox=false,Font=new Font("Microsoft YaHei UI",10),BackColor=Color.FromArgb(255,250,247),ForeColor=Color.FromArgb(65,43,59)};
        var fields=new ShortcutBox[Commands.Length];var combos=new ComboBox[Clicks.Length];
        var review=new CheckBox{Text="录完先预览，再点发送",Bounds=new(22,13,368,30)};
        var info=new Label{Text="点输入框后按新组合键，可使用 Ctrl、Alt 或 F1–F12。",Bounds=new(20,490,382,54),ForeColor=Color.FromArgb(157,59,90)};
        dialog.Controls.AddRange([review,info]);
        void LabelAt(string s,int y)=>dialog.Controls.Add(new Label{Text=s,Bounds=new(22,y,156,28),TextAlign=ContentAlignment.MiddleLeft});
        for(int i=0;i<fields.Length;i++){
            int y=54+i*36;LabelAt(Commands[i],y);
            var box=fields[i]=new ShortcutBox{ReadOnly=true,BackColor=Color.White,Bounds=new(182,y,213,27)};
            box.Pick=key=>{
                if(!Allowed(key)){info.Text="请用 Ctrl 或 Alt 加字母、数字、空格，或选择 Enter、Esc、F1–F12。保留常用编辑键。";return;}
                box.Tag=key;box.Text=Name(key);info.Text="保存后在聊天框内生效。";
            };
            dialog.Controls.Add(box);
        }
        LabelAt("桌宠点击操作",269);
        for(int i=0;i<combos.Length;i++){
            int y=301+i*36;LabelAt(Clicks[i],y);
            var box=combos[i]=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new(182,y,213,28)};
            box.Items.AddRange(Modifiers.Select(Name).ToArray());dialog.Controls.Add(box);
        }
        LabelAt("试听输出",445);
        var outputs=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new(120,446,275,28),DropDownWidth=343};
        var devices=ChatOutput.Devices();
        var system=ChatOutput.Find("",devices);
        outputs.Items.Add(new ChatOutput(uint.MaxValue,"","跟随系统 · "+(system?.Name.Split(" (")[0]??"默认设备")));
        foreach(var device in devices)outputs.Items.Add(device);
        dialog.Controls.Add(outputs);
        void Apply(KeyMap m){
            var choice=ChatOutput.Find(m.OutputId,devices);
            outputs.SelectedIndex=0;
            if(!string.IsNullOrEmpty(m.OutputId)){
                if(choice==null){
                    choice=new ChatOutput(uint.MaxValue,m.OutputId,"设备已断开 · 请重新选择");
                    outputs.Items.Add(choice);
                }
                outputs.SelectedItem=choice;
            }
            review.Checked=m.Review;
            for(int i=0;i<fields.Length;i++){fields[i].Tag=m.Bindings[i];fields[i].Text=Name(m.Bindings[i]);}
            for(int i=0;i<combos.Length;i++)combos[i].SelectedIndex=Array.IndexOf(Modifiers,m.Click[i]);
        }
        Apply(Current);
        Button ButtonAt(string name,int x){
            var b=new Button{Text=name,Bounds=new(x,556,109,36),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
                BackColor=Color.FromArgb(247,228,232)};b.FlatAppearance.BorderSize=0;dialog.Controls.Add(b);return b;
        }
        ButtonAt("恢复默认",21).Click+=(_,_)=>{Apply(new());info.Text="点击保存以恢复默认设置。";};
        ButtonAt("取消",168).DialogResult=DialogResult.Cancel;
        var save=ButtonAt("保存",286);save.ForeColor=Color.White;save.BackColor=Color.FromArgb(178,69,100);
        save.Click+=(_,_)=>{
            var m=new KeyMap{Review=review.Checked,OutputId=((ChatOutput)outputs.SelectedItem!).Id,Bindings=fields.Select(b=>(Keys)b.Tag!).ToArray(),Click=combos.Select(b=>Modifiers[b.SelectedIndex]).ToArray()};
            if(!m.Valid()){info.Text="有重复的按键或点击组合，请为每个操作选择不同的组合。";return;}
            try{m.Save();dialog.DialogResult=DialogResult.OK;}catch{info.Text="保存失败，请检查本机用户目录。";}
        };
        if(inspect!=null){dialog.Opacity=0;dialog.Shown+=(_,_)=>{inspect(dialog);dialog.Close();};}
        dialog.ShowDialog(owner);
    }
}
sealed partial class ChatWindow {
    internal void UpdateTips(){
        var k=KeyMap.Current.Bindings;
        tooltips.SetToolTip(entry,KeyMap.Name(k[0])+" 发送 · "+KeyMap.Name(k[1])+" 换行");
        tooltips.SetToolTip(mic,"录制语音 · "+KeyMap.Name(k[2])+" · 最长 60 秒");
        tooltips.SetToolTip(listen,"录完试听 · "+KeyMap.Name(k[3]));
    }
    internal bool ChatKey(Keys key,bool repeat=false){
        if(entry.Composing)return false;
        if(repeat&&KeyMap.Current.Bindings.Contains(key))return true;
        switch(Array.IndexOf(KeyMap.Current.Bindings,key)){
            case 0:if(entry.Focused||recording!=null||voice!=null&&key!=Keys.Enter){if(send.Enabled)Submit();return true;}return false;
            case 1:if(!entry.Focused)return false;
                if(!entry.ReadOnly)entry.SelectedText=Environment.NewLine;return true;
            case 2:if(recording!=null)StopRecording(true,false);else if(mic.Enabled)mic.PerformClick();return true;
            case 3:if(strip.Visible&&listen.Enabled)listen.PerformClick();return true;
            case 4:if(add.Enabled)add.PerformClick();return true;
            case 5:if(recording!=null)StopRecording(false);else if(output!=null)StopOutput();else Hide();return true;
            default:return false;
        }
    }
}
