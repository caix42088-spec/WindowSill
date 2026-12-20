namespace WindowSill;

sealed partial class ChatWindow {
    readonly Panel strip=new(){BackColor=Paper,Visible=false};
    readonly Button listen=new(){Text="▶ 试听",AccessibleName="试听语音"},
        redo=new(){Text="重录"},dropVoice=new(){Text="×",AccessibleName="移除语音"};
    readonly Label duration=new(){TextAlign=ContentAlignment.MiddleCenter,ForeColor=Berry};
    readonly Panel samples=new(){BackColor=Paper,AccessibleName="语音波形"};
    internal Func<byte[],IAudition> PlayerFactory=ChatMedia.Player;
    byte[]? voice;
    string? voicePath,playingPath;
    IAudition? output;
    bool replyCard;
    internal Action? ReplyStarting;
    internal bool ReplyPlaying=>replyCard&&output is VoiceFile {Playing:true};
    internal void StopReply(){if(replyCard)StopOutput();}
    // Sample the same waveOut cursor that drives the card, including during quiet gaps.
    internal bool ReplyPose(out float open,out float form){
        open=form=0;
        if(!replyCard||output is not VoiceFile {Playing:true} sound)return false;
        try{(open,form)=sound.At(sound.Position+.018);return true;}
        catch(InvalidOperationException ex){PlaybackError(ex);return false;}
    }
    int playback;
    internal float[] bars=new float[56];
    float played;
    int ExtraSpace=>voice!=null||recording!=null?D(44):0;
    void WireVoice(){
        state.TextChanged+=(_,_)=>state.Cursor=Cursors.Default;
        state.Click+=(_,_)=>{
            if(state.Cursor!=Cursors.Hand||recording!=null)return;
            KeyMap.Edit(this);UpdateTips();
            if(state.Cursor==Cursors.Hand)state.Text=voice!=null?"待发送 · 可再试听":"请再次点击播放";
        };
        Controls.Add(strip);strip.Controls.AddRange([listen,samples,duration,redo,dropVoice]);
        duration.Font=small;
        foreach(var b in new[]{listen,redo,dropVoice}){
            b.Font=small;b.Cursor=Cursors.Hand;b.FlatStyle=FlatStyle.Flat;b.ForeColor=Berry;
            b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(250,232,234);
        }
        dropVoice.Font=close.Font;
        samples.Paint+=(_,e)=>ChatMedia.Draw(e.Graphics,samples.ClientRectangle,bars,recording!=null?1:played);
        mic.Click+=(_,_)=>BeginRecording();
        listen.Click+=(_,_)=>{
            if(recording!=null)StopRecording(true,false);
            if(voice==null)return;
            entry.Focus();
            if(output!=null&&playingPath==null){StopOutput();return;}
            StopOutput();
            try{StartOutput(PlayerFactory(voice),null);}
            catch(Exception ex){PlaybackError(ex);}
        };
        redo.Click+=(_,_)=>BeginRecording();
        dropVoice.Click+=(_,_)=>{ClearVoice();state.Text="已移除语音";};
        recordClock.Interval=40;recordClock.Tick+=(_,_)=>VoiceTick();
        VisibleChanged+=(_,_)=>{
            if(Visible)return;
            StopOutput();if(recording!=null)StopRecording(false);
        };
        log.OpenFile=(path,reply)=>OpenCard(path,log.LongAudio(path),reply);
    }
    void LayoutVoice(){
        bool live=recording!=null;
        strip.Visible=ExtraSpace>0;
        if(!strip.Visible)return;
        strip.SetBounds(D(23),Height-D(148),Width-D(46),D(37));
        listen.SetBounds(0,0,D(65),D(36));
        samples.SetBounds(D(69),D(4),strip.Width-D(live?126:204),D(28));
        duration.SetBounds(samples.Right+D(4),0,D(48),D(36));
        redo.SetBounds(strip.Width-D(79),0,D(47),D(36));
        dropVoice.SetBounds(strip.Width-D(31),0,D(30),D(36));
        redo.Visible=dropVoice.Visible=!live;
    }
    void BeginRecording(){
        if(posting||recording!=null||checking)return;
        StopOutput();
        try{
            recording=RecorderFactory();recording.Start();started=Environment.TickCount64;
            recordClock.Start();state.ForeColor=Berry;state.Text="● 正在录音";
            bars=new float[56];duration.Text="0:00";samples.Invalidate();
            RefreshInput();PlaceControls();
        }catch{StopRecording(false);state.Text="无法录音，请检查麦克风权限";}
    }
    internal void VoiceTick(){
        if(recording!=null){
            try{
                var data=recording.Read();
                double sec=(Environment.TickCount64-started)/1000d;
                if(sec>=ChatRecorder.Seconds||data.Length>=32000*ChatRecorder.Seconds){
                    StopRecording(true,false);state.Text=voice!=null?"录满 60 秒，待发送":"录音未保存";return;
                }
                duration.Text=ChatMedia.Time(sec);
                int n=Math.Clamp(data.Length/1280,1,56);
                var levels=ChatMedia.Levels(data.Span[^Math.Min(n*1280,data.Length)..],n);
                Array.Clear(bars);levels.CopyTo(bars,56-n);
                samples.Invalidate();
            }catch{StopRecording(false);state.Text="麦克风已断开";}
        }else if(output!=null){
            try{
                if(!output.Playing){StopOutput();return;}
                double sec=output.Position;
                if(playingPath==null&&voice!=null){
                    played=(float)Math.Clamp(sec*32000/(voice.Length-44),0,1);
                    duration.Text=ChatMedia.Time(sec);samples.Invalidate();
                }else log.Playhead(playingPath,sec,replyCard);
            }catch{StopOutput();state.Text="试听中断";}
        }
    }
    void StopRecording(bool keep,bool sendNow=true){
        if(recording==null)return;
        recordClock.Stop();state.ForeColor=Muted;
        var rec=recording;recording=null;
        bool submit=false;
        try{
            if(!keep){state.Text=voice==null?"已取消录音":"保留原录音";return;}
            voice=rec.Finish();voicePath=null;state.Text="待发送";submit=sendNow;
        }catch(IOException ex){state.Text=ex.Message;}
        catch{state.Text="录音失败，请检查设备";}
        finally{
            rec.Dispose();
            if(voice!=null){
                bars=ChatMedia.Levels(voice.AsSpan(44),42);
                duration.Text=ChatMedia.Time((voice.Length-44)/32000d);samples.Invalidate();
            }
            RefreshInput();PlaceControls();
        }
        if(Visible&&ContainsFocus)entry.Focus();
        if(submit)Submit();
    }
    void ClearVoice(){
        StopOutput();voice=null;voicePath=null;RefreshInput();PlaceControls();
    }
    string[] PreparePaths(){
        StopOutput();
        if(voice==null)return files.ToArray();
        if(voicePath==null||!File.Exists(voicePath)){
            Directory.CreateDirectory(VoiceFolder);
            string file=Path.Combine(VoiceFolder,$"语音_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.wav");
            File.WriteAllBytes(file,voice);voicePath=file;
        }
        return files.Append(voicePath).ToArray();
    }
    void PlaybackError(Exception ex){
        StopOutput();
        state.Text=ex is VoiceFile.EndpointBusy?"设备被独占 · 点击换输出":"无法播放 · 点击换输出";
        state.Cursor=Cursors.Hand;
        tooltips.SetToolTip(state,ex is VoiceFile.EndpointBusy
            ?"请将占用设备的软件切到共享模式，或点击这里换一个试听输出。"
            :"点击选择其他试听输出。");
    }
    string? outputStatus,beforeOutput;
    void StartOutput(IAudition player,string? path){
        output=player;playingPath=path;
        if(player is VoiceFile audio){
            var device=ChatOutput.Find(KeyMap.Current.OutputId);
            if(device==null)throw new IOException("试听设备不可用");
            audio.Play(device.Index);
            beforeOutput=state.Text;
            outputStatus=(replyCard?"语音回复中 · ":"播放中 · ")+device.Name.Split(" (")[0];
            state.Text=outputStatus;
        }else player.Play();
        recordClock.Start();
        if(path==null)listen.Text="■ 停止";else log.Playhead(path,0,replyCard);
    }
    void StopOutput(){
        playback++;playingPath=null;replyCard=false;
        if(output==null)return;
        output.Dispose();output=null;recordClock.Stop();
        if(outputStatus!=null&&state.Text==outputStatus)state.Text=beforeOutput??"";
        outputStatus=beforeOutput=null;
        log.Playhead(null,0);listen.Text="▶ 试听";played=0;
        if(voice!=null)duration.Text=ChatMedia.Time((voice.Length-44)/32000d);
        samples.Invalidate();
    }
    void OpenCard(string path,bool longAudio,bool reply=false){
        if(recording!=null)return;
        if(!File.Exists(path)){ShowFile(path);return;}
        if(ChatMedia.Audio(path)&&!longAudio){
            bool stop=playingPath==path&&replyCard==reply;StopOutput();
            if(stop)return;
            playingPath=path;replyCard=reply;int request=playback;
            Background(()=>ChatMedia.Listen(path),sound=>{
                if(request!=playback||!Visible){sound.Dispose();return;}
                try{
                    StartOutput(sound,path);
                    if(reply)ReplyStarting?.Invoke();
                }catch(Exception ex){PlaybackError(ex);}
            },()=>{if(request==playback){StopOutput();state.Text="播放失败，可从附件定位原件";}});
        }else if(ChatMedia.Video(path)||ChatMedia.Audio(path)){
            StopOutput();
            try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){UseShellExecute=true})?.Dispose();}
            catch{ShowFile(path);}
        }else ShowFile(path);
    }
}
