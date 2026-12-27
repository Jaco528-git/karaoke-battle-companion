using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using Microsoft.Win32;
using System.Globalization;
using Forms = System.Windows.Forms;
internal partial class MainWindow {
    void OpenFolder(){
        if(!Directory.Exists(lastFolder))throw new IOException("暂时找不到导出目录，请先导出一次。");
        Process.Start(new ProcessStartInfo(lastFolder){UseShellExecute=true});
    }
    void LoadLrc(string file){
        string text=Studio.ReadLrc(file);int n=Studio.Parse(text,Duration()).Count;
        editor.Text=String.Join(Environment.NewLine,text.Split('\n').Where(line=>!line.TrimStart().StartsWith("{")).Select(line=>line.TrimEnd('\r')));dirty=false;indicator.Text="尚未写入";label=Path.GetFileName(file);
        source.Text="已匹配 "+label+"   ·   "+n+" 行";
    }
    double Duration(){return Studio.Num(Studio.Read(Path.Combine(Song,"meta.json")),"duration_sec");}
    void Pick(){if(Song==null||!CanDiscard())return;var d=new OpenFileDialog{Filter="同步歌词|*.lrc"};if(d.ShowDialog(this)==true)LoadLrc(d.FileName);}
    void MatchFolder(){
        if(Song==null)return;
        using(var d=new Forms.FolderBrowserDialog{Description="选择放有同名 LRC 的文件夹"})if(CanDiscard()&&d.ShowDialog()==Forms.DialogResult.OK){
            string path=Studio.Candidate(Song,d.SelectedPath);
            if(path==null)Warn("该目录没有唯一匹配项，可以直接选择 LRC 文件。");else LoadLrc(path);
        }
    }
    string SongTitle(){return Studio.Safe(Convert.ToString(Studio.Read(Path.Combine(Song,"meta.json"))["title"]));}
    string Choose(string basename,string ext){
        var d=new SaveFileDialog{FileName=basename+"."+ext,DefaultExt=ext,Filter=ext.ToUpperInvariant()+"|*."+ext,InitialDirectory=lastFolder,RestoreDirectory=true,OverwritePrompt=false};
            if(d.ShowDialog(this)!=true)return null;
            if(File.Exists(d.FileName))throw new IOException("同名文件已存在，请另取文件名。");
            if(!String.Equals(Path.GetExtension(d.FileName),"."+ext,StringComparison.OrdinalIgnoreCase))throw new IOException("文件扩展名与选择的格式不一致。");
            return d.FileName;
    }
    void SaveLrc(){
        if(Song==null)return;Studio.Parse(editor.Text,Duration());
        string dest=Choose(SongTitle()+" - 校对","lrc");if(dest==null)return;
        using(var fs=new FileStream(dest,FileMode.CreateNew))using(var w=new StreamWriter(fs,new UTF8Encoding(true)))w.Write(editor.Text);
        dirty=false;indicator.Text="已另存草稿";status.Text="已保存 "+dest;
    }
    void Apply(){
        if(Song==null)return;
        int n=Studio.Parse(editor.Text,Duration()).Count;
        if(MessageBox.Show(this,"将 "+n+" 行歌词添加到「"+SongTitle()+"」并设为主要字幕？\n原字幕仍可选择，百度同步目录内的更改会同步到其他设备。","写入歌词",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        Studio.Apply(Song,editor.Text,String.IsNullOrWhiteSpace(label)?"助手校对":label,initial);
        initial=File.ReadAllText(Path.Combine(Song,"lyrics.json"));source.Text="已写入 "+n+" 行歌词";
        dirty=false;indicator.Text="已设为主歌词";status.Text="重新打开该歌曲即可查看。";
    }
    void PlayLast(){
        if(File.Exists(lastOutput))Process.Start(new ProcessStartInfo(lastOutput){UseShellExecute=true});
        else Warn("找不到上次导出的文件。");
    }
    void Export(){
        if(current==null)return;
        string dir=current.PathName;
        string dest=Choose(SongTitle()+" - "+Studio.Safe(Path.GetFileName(dir)),new[]{"mp3","wav","flac"}[formatIndex]);
        if(dest==null)return;
        int a=dials[0].Value,b=dials[1].Value,c=dials[2].Value,d=dials[3].Value;
        Work((t,report)=>Studio.Export(dir,dest,a,b,c,d,t,report),msg=>{lastOutput=dest;lastFolder=Path.GetDirectoryName(dest);listen.IsEnabled=true;status.Text=msg;});
    }
    void Recognize(){
        if(Song==null)return;
        int language=new[]{50260,0,50358,50266,50259}[langIndex];
        string song=Song;bool useMix=original.IsChecked==true;
        if(dirty&&MessageBox.Show(this,"识别成功后将更新编辑框，是否继续？","未保存的文字",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        Work((t,report)=>Studio.Recognize(song,language,useMix,t,report),text=>{
            int lines=Studio.Parse(text,Duration()).Count;
            editor.Text=text;dirty=true;indicator.Text="尚未写入";label="本地 AI 识别";
            source.Text="AI 草稿   ·   "+lines+" 行";
            status.Text="请先检查识别结果，可以另存为 LRC，或设为主歌词。";
        });
    }
    async void Work(Func<CancellationToken,Action<string>,string> worker,Action<string> done){
        if(cts!=null)return;
        cts=new CancellationTokenSource();var token=cts.Token;
        library.IsEnabled=audio.IsEnabled=lyrics.IsEnabled=exportTab.IsEnabled=lyricTab.IsEnabled=false;abort.Visibility=Visibility.Visible;
        try{
            var result=await Task.Run(()=>worker(token,msg=>Dispatcher.BeginInvoke(new Action(()=>{if(cts!=null && token==cts.Token)status.Text=msg;}))));
            done(result);
        }catch(OperationCanceledException){status.Text="已取消。";}
        catch(Exception e){status.Text="处理失败，原始文件已保留。";Warn(e.Message);}
        finally{cts.Dispose();cts=null;abort.Visibility=Visibility.Collapsed;library.IsEnabled=audio.IsEnabled=lyrics.IsEnabled=exportTab.IsEnabled=lyricTab.IsEnabled=true;}
    }
}
