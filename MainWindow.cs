using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.IO;
using System.Globalization;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Drawing;
using Json = System.Collections.Generic.Dictionary<string,object>;

class MainWindow:Form {
    static readonly Color Ink=Color.FromArgb(33,39,66), Accent=Color.FromArgb(78,62,184), Muted=Color.FromArgb(83,96,121), Paper=Color.FromArgb(245,246,251);
    class Entry { public string PathName,Label;public override string ToString(){return Label;} }
    Panel audio,lyric,head;
    ComboBox songs,takes,format,languages;
    Label status,source,info;
    Button mix,write,abort,exportTab,lyricTab,listen;
    TrackBar voice,back,verb,shift;
    TextBox editor;
    CheckBox original;
    string Song{get{return songs.SelectedItem==null?null:((Entry)songs.SelectedItem).PathName;}}
    string initial="", label="", lastOutput="";
    CancellationTokenSource cts;
    Label TextAt(Control panel,string s,int x,int y,int w,int h=25,bool bold=false){
        var l=new Label{Text=s,Left=x,Top=y,Width=w,Height=h,ForeColor=bold?Ink:Muted,AutoEllipsis=true,UseMnemonic=false,TextAlign=ContentAlignment.MiddleLeft};
        if(bold)l.Font=new Font(Font,FontStyle.Bold);panel.Controls.Add(l);return l;
    }
    Button Btn(Control panel,string text,int x,int y,int width,Action click,bool dark=false){
        var b=new Button{Left=x,Top=y,Width=width,Height=38,Text=text,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
        b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>{try{click();}catch(Exception ex){Warn(ex.Message);}};PaintBtn(b,dark);panel.Controls.Add(b);return b;
    }
    static void PaintBtn(Button b,bool dark){b.BackColor=dark?Accent:Color.FromArgb(233,232,247);b.ForeColor=dark?Color.White:Accent;}
    ComboBox Drop(Control p,int x,int y,int width,params string[] items){
        var c=new ComboBox{Left=x,Top=y,Width=width,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.System,ForeColor=Ink};
        p.Controls.Add(c);if(items.Length>0){c.Items.AddRange(items);c.SelectedIndex=0;}return c;
    }
    TrackBar Slider(string name,int y,int min,int max,int val,string unit){
        TextAt(audio,name,26,y,110,32,true);
        var t=new TrackBar{Left=141,Top=y+1,Width=405,Minimum=min,Maximum=max,Value=val,LargeChange=5,TickStyle=TickStyle.None,Height=33,AutoSize=false,AccessibleName=name};
        audio.Controls.Add(t);
        var n=TextAt(audio,val+unit,562,y,94,32);
        t.ValueChanged+=(s,e)=>n.Text=t.Value+unit;return t;
    }
    MainWindow(){
        Text="K 歌助手  ·  音频导出与歌词";StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.None;Font=new Font("Microsoft YaHei UI",10);BackColor=Paper;
        ClientSize=new Size(716,648);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        head=new Panel{Left=22,Top=14,Width=672,Height=143,BackColor=Paper};Controls.Add(head);
        TextAt(head,"K 歌助手",0,0,200,37,true).Font=new Font(Font.FontFamily,17,FontStyle.Bold);
        TextAt(head,"KARAOKE BATTLE    /    1.0",451,4,219,32);
        songs=Drop(head,0,50,558);
        Btn(head,"刷新曲库",568,44,104,Reload);
        exportTab=Btn(head,"音频导出",0,98,144,()=>Tab(false),true);
        lyricTab=Btn(head,"同步歌词",150,98,144,()=>Tab(true));
        TextAt(head,"独立工具   ·   不修改原始录音",400,101,277,32);
        audio=new Panel{Left=22,Top=163,Width=672,Height=410,BackColor=Color.White};
        lyric=new Panel{Bounds=audio.Bounds,BackColor=Color.White,Visible=false};Controls.Add(audio);Controls.Add(lyric);
        TextAt(audio,"演唱记录",26,21,92,30,true);takes=Drop(audio,142,23,499);
        info=TextAt(audio,"",26,60,618,31);
        voice=Slider("我的人声",104,0,180,100,"%");back=Slider("纯伴奏",154,0,160,88,"%");
        verb=Slider("立体声混响",204,0,55,13,"%");shift=Slider("人声微调",254,-500,500,0," ms");
        TextAt(audio,"正值让人声晚一点。默认按录制时的调号和麦克风延迟对齐。",26,295,625,31);
        format=Drop(audio,26,349,198,"MP3 · 320 kbps","WAV · 24 bit","FLAC · 无损");
        listen=Btn(audio,"试听上次导出",234,343,145,PlayLast);listen.Enabled=false;
        mix=Btn(audio,"导出人声 + 伴奏",390,343,251,Export,true);
        Btn(lyric,"选择 LRC",18,16,111,Pick);
        languages=Drop(lyric,139,21,126,"中文","自动检测","粤语","日语","英语");
        original=new CheckBox{Text="用原曲识别",Left=280,Top=20,Width=147,Height=30,ForeColor=Ink};lyric.Controls.Add(original);
        Btn(lyric,"本地 AI 识别",457,16,194,Recognize,true);
        source=TextAt(lyric,"",18,59,630,30);
        editor=new TextBox{Left=20,Top=96,Width=631,Height=218,Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,Font=new Font("Microsoft YaHei UI",10),ForeColor=Ink,BackColor=Paper,BorderStyle=BorderStyle.FixedSingle,MaxLength=1000000};lyric.Controls.Add(editor);
        TextAt(lyric,"先校对，再写入。原歌词会保留在字幕列表里。",18,316,627,31);
        Btn(lyric,"另存为 LRC",20,353,175,SaveLrc);
        Btn(lyric,"匹配文件夹",206,353,150,MatchFolder);
        write=Btn(lyric,"作为主歌词写入曲库",367,353,284,Apply,true);
        status=TextAt(this,"",22,582,550,55);
        abort=Btn(this,"取消处理",581,589,112,()=>{if(cts!=null)cts.Cancel();});abort.Enabled=false;
        songs.SelectedIndexChanged+=(s,e)=>RefreshSong();
        takes.SelectedIndexChanged+=(s,e)=>{if(takes.SelectedItem!=null)info.Text="仅使用伴奏和你的录音，自动平衡音量，不叠加原唱。";};
        FormClosing+=(s,e)=>{if(cts!=null){cts.Cancel();e.Cancel=true;status.Text="正在结束任务，完成后即可关闭。";}};
        Shown+=(s,e)=>{try{Reload();}catch(Exception ex){Warn(ex.Message);}};
    }
    void Tab(bool l){lyric.Visible=l;audio.Visible=!l;PaintBtn(lyricTab,l);PaintBtn(exportTab,!l);}
    void Warn(string msg){MessageBox.Show(this,msg,"K 歌助手",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    void Reload(){
        string was=Song;songs.Items.Clear();takes.Items.Clear();mix.Enabled=false;editor.Clear();
        var list=new List<Entry>();int bad=0;
        string dir=Path.Combine(Studio.Shared,"songs");
        if(!Directory.Exists(dir))throw new IOException("请将本工具放在启动简中版.exe 旁边，并等待同步完成。");
        foreach(string song in Directory.GetDirectories(dir)){
            try{
                var j=Studio.Read(Path.Combine(song,"meta.json"));
                int count=Directory.Exists(Path.Combine(song,"takes"))?Directory.GetFiles(Path.Combine(song,"takes"),"take.wav",SearchOption.AllDirectories).Length:0;
                string id=Path.GetFileName(song);
                list.Add(new Entry{PathName=song,Label=j["title"]+"   ·   "+count+" 次演唱   ·   "+id.Substring(0,Math.Min(id.Length,6))});
            }catch{bad++;}
        }
        var sorted=list.OrderByDescending(x=>Directory.Exists(Path.Combine(x.PathName,"takes"))&&Directory.GetFiles(Path.Combine(x.PathName,"takes"),"take.wav",SearchOption.AllDirectories).Length>0).ThenBy(x=>x.Label).ToList();
        songs.Items.AddRange(sorted.ToArray());
        if(sorted.Count>0)songs.SelectedIndex=Math.Max(0,sorted.FindIndex(t=>t.PathName==was));
        status.Text="已读取 "+sorted.Count+" 首歌曲"+(bad>0?"，跳过 "+bad+" 个未完整同步的目录。":"。")+"  新录音请先在主程序里结束并保存。";
    }
    void RefreshSong(){
        takes.Items.Clear();mix.Enabled=false;editor.Clear();source.Text="";initial="";
        if(Song==null)return;
        string dir=Path.Combine(Song,"takes");
        if(Directory.Exists(dir))foreach(string d in Directory.GetDirectories(dir).OrderByDescending(x=>x)){
            if(!File.Exists(Path.Combine(d,"take.wav")))continue;
            try{
                var m=Studio.Read(Path.Combine(d,"take.json"));
                double pitch=Studio.Num(m,"pitch_shift");
                takes.Items.Add(new Entry{PathName=d,Label=Path.GetFileName(d).Replace('T',' ').Replace('_',':')+"   ·   "+Math.Round(Studio.Num(m,"duration"),1)+" 秒   ·   "+(pitch>0?"+":"")+pitch+" 半音"});
            }catch{continue;}
        }
        if(takes.Items.Count>0){takes.SelectedIndex=0;mix.Enabled=File.Exists(Path.Combine(Song,"inst.wav"));}
        if(!mix.Enabled)info.Text="暂无可导出的演唱记录，或伴奏尚未就绪。";
        try{
            string path=Path.Combine(Song,"lyrics.json");
            if(File.Exists(path))initial=File.ReadAllText(path);
            string lrc=Studio.Candidate(Song,null);
            if(lrc!=null)LoadLrc(lrc);
            else source.Text="未找到同名 LRC。可以选择歌词文件，或用本机模型识别。";
        }catch(Exception e){source.Text=e.Message;}
    }
    void LoadLrc(string file){
        string text=Studio.ReadLrc(file);int n=Studio.Parse(text,Duration()).Count;
        editor.Text=String.Join(Environment.NewLine,text.Split('\n').Where(line=>!line.TrimStart().StartsWith("{")).Select(line=>line.TrimEnd('\r')));editor.Modified=false;label=Path.GetFileName(file);
        source.Text="已匹配 "+label+"   ·   "+n+" 行，尚未写入";
    }
    double Duration(){return Studio.Num(Studio.Read(Path.Combine(Song,"meta.json")),"duration_sec");}
    void Pick(){if(Song==null)return;using(var d=new OpenFileDialog{Filter="同步歌词|*.lrc"})if(d.ShowDialog()==DialogResult.OK)LoadLrc(d.FileName);}
    void MatchFolder(){
        if(Song==null)return;
        using(var d=new FolderBrowserDialog{Description="选择放有同名 LRC 的文件夹"})if(d.ShowDialog()==DialogResult.OK){
            string path=Studio.Candidate(Song,d.SelectedPath);
            if(path==null)Warn("该目录没有唯一匹配项，可以直接选择 LRC 文件。");else LoadLrc(path);
        }
    }
    string Title(){return Studio.Safe(Convert.ToString(Studio.Read(Path.Combine(Song,"meta.json"))["title"]));}
    string Choose(string basename,string ext){
        using(var d=new SaveFileDialog{FileName=basename+"."+ext,DefaultExt=ext,Filter=ext.ToUpperInvariant()+"|*."+ext,InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),RestoreDirectory=true,OverwritePrompt=false}){
            if(d.ShowDialog(this)!=DialogResult.OK)return null;
            if(File.Exists(d.FileName))throw new IOException("同名文件已存在，请另取文件名。");
            if(!String.Equals(Path.GetExtension(d.FileName),"."+ext,StringComparison.OrdinalIgnoreCase))throw new IOException("文件扩展名与选择的格式不一致。");
            return d.FileName;
        }
    }
    void SaveLrc(){
        if(Song==null)return;Studio.Parse(editor.Text,Duration());
        string dest=Choose(Title()+" - 校对","lrc");if(dest==null)return;
        using(var fs=new FileStream(dest,FileMode.CreateNew))using(var w=new StreamWriter(fs,new UTF8Encoding(true)))w.Write(editor.Text);
        status.Text="已保存 "+dest;
    }
    void Apply(){
        if(Song==null)return;
        int n=Studio.Parse(editor.Text,Duration()).Count;
        if(MessageBox.Show(this,"将 "+n+" 行歌词添加到「"+Title()+"」并设为主要字幕？\n原字幕仍可选择，百度同步目录内的更改会同步到其他设备。","写入歌词",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
        Studio.Apply(Song,editor.Text,String.IsNullOrWhiteSpace(label)?"助手校对":label,initial);
        initial=File.ReadAllText(Path.Combine(Song,"lyrics.json"));source.Text="已写入 "+n+" 行歌词";
        status.Text="重新打开该歌曲即可查看。";
    }
    void PlayLast(){
        if(File.Exists(lastOutput))Process.Start(new ProcessStartInfo(lastOutput){UseShellExecute=true});
        else Warn("找不到上次导出的文件。");
    }
    void Export(){
        if(takes.SelectedItem==null)return;
        string dir=((Entry)takes.SelectedItem).PathName;
        string dest=Choose(Title()+" - "+Studio.Safe(Path.GetFileName(dir)),new[]{"mp3","wav","flac"}[format.SelectedIndex]);
        if(dest==null)return;
        int a=voice.Value,b=back.Value,c=verb.Value,d=shift.Value;
        Work((t,report)=>Studio.Export(dir,dest,a,b,c,d,t,report),msg=>{lastOutput=dest;listen.Enabled=true;status.Text=msg;});
    }
    void Recognize(){
        if(Song==null)return;
        int language=new[]{50260,0,50358,50266,50259}[languages.SelectedIndex];
        string song=Song;bool useMix=original.Checked;
        if(editor.Modified&&MessageBox.Show("识别成功后将更新编辑框，是否继续？","未保存的文字",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
        Work((t,report)=>Studio.Recognize(song,language,useMix,t,report),text=>{
            editor.Text=text;editor.Modified=false;label="本地 AI 识别";
            source.Text="AI 草稿   ·   "+Studio.Parse(text,Duration()).Count+" 行，尚未写入";
            status.Text="请先检查识别结果，可以另存为 LRC，或设为主歌词。";
        });
    }
    async void Work(Func<CancellationToken,Action<string>,string> worker,Action<string> done){
        if(cts!=null)return;
        cts=new CancellationTokenSource();var token=cts.Token;
        head.Enabled=audio.Enabled=lyric.Enabled=false;abort.Enabled=true;
        try{
            var result=await Task.Run(()=>worker(token,msg=>BeginInvoke(new Action(()=>status.Text=msg))));
            done(result);
        }catch(OperationCanceledException){status.Text="已取消。";}
        catch(Exception e){status.Text="处理失败，原始文件已保留。";Warn(e.Message);}
        finally{cts.Dispose();cts=null;abort.Enabled=false;head.Enabled=audio.Enabled=lyric.Enabled=true;}
    }
    [STAThread] public static void Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainWindow());
    }
}