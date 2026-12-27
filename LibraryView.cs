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
using static Skin;
internal partial class MainWindow {
    sealed class Track {
        internal string PathName,Title,Id;
        internal int Count;
        internal BitmapImage Art;
    }
    sealed class Take {
        internal string PathName,Description;
        internal double Seconds;
    }
    readonly List<Track> tracks=new List<Track>();
    readonly List<Take> recordings=new List<Take>();
    Track selected;
    Take current;
    CancellationTokenSource coverJob,waveJob;
    void SafeRun(Action action){
        try{action();}catch(Exception e){Warn(e.Message);}
    }
    void Warn(string message){MessageBox.Show(this,message,"K 歌助手",MessageBoxButton.OK,MessageBoxImage.Information);}
    bool CanDiscard(){
        return !dirty || MessageBox.Show(this,"歌词草稿还没保存，继续将丢弃草稿。","保留这份草稿吗？",
            MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)==MessageBoxResult.OK;
    }
    void Reload(){
        if(!CanDiscard())return;
        string originalPath=Song;
        var directory=Path.Combine(Studio.Shared,"songs");
        if(!Directory.Exists(directory)){
            status.Text="未找到曲库，请把助手放在 Shared 文件夹旁，并等待同步完成。";return;
        }
        var found=new List<Track>();int bad=0;
        foreach(string dir in Directory.GetDirectories(directory)){
            try{
                var meta=Studio.Read(Path.Combine(dir,"meta.json"));
                string takesDir=Path.Combine(dir,"takes"),id=Path.GetFileName(dir);
                var count=Directory.Exists(takesDir)?Directory.GetDirectories(takesDir).Count(t=>File.Exists(Path.Combine(t,"take.wav"))):0;
                found.Add(new Track{Title=Convert.ToString(meta["title"]),PathName=dir,Count=count,Id=id.Substring(0,Math.Min(6,id.Length))});
            }catch{bad++;}
        }
        tracks.Clear();tracks.AddRange(found.OrderByDescending(t=>t.Count>0).ThenBy(t=>t.Title).ThenBy(t=>t.Id));
        search.Clear();
        SelectTrack(tracks.FirstOrDefault(t=>t.PathName==originalPath)??tracks.FirstOrDefault());
        if(bad>0)status.Text+="  已跳过 "+bad+" 个未完整同步的目录。";
    }
    void Filter(){
        entries.Children.Clear();
        foreach(var t in tracks){
            string q=search.Text.Trim();
            if((t.Title+" "+t.Id).IndexOf(q,StringComparison.CurrentCultureIgnoreCase)<0)continue;
            bool active=t==selected;
            var line=new Canvas{Width=211,Height=58};
            var square=Box(line,10,10,38,38,6,Blend("514581","282846"));
            Artwork(square,t.Art);
            Text(line,t.Title,59,18,147,15,active?Purple:White,true);
            Text(line,t.Count+" 条录音   ·   "+t.Id,59,40,144,12,Muted);
            var button=ButtonAt(entries,line,0,0,211,58,()=>SafeRun(()=>{
                if(t!=selected && CanDiscard())SelectTrack(t);
            }),active?"35304C":"00000000");
            button.ToolTip=t.Title+"  ·  "+t.Id;
            AutomationProperties.SetName(button,t.Title+"，"+t.Count+" 条录音，"+t.Id);
            button.HorizontalAlignment=HorizontalAlignment.Left;button.Margin=new Thickness(2,0,0,6);
        }
        if(entries.Children.Count==0)entries.Children.Add(new TextBlock{Text="   没有匹配的歌曲",Foreground=Ink(Muted)});
    }
    static void Artwork(Border frame,BitmapImage bitmap){
        if(bitmap!=null){
            frame.Child=null;frame.Background=new ImageBrush(bitmap){Stretch=Stretch.UniformToFill};
        }else{
            frame.Background=Blend("584D89","272940",52);
            frame.Child=new Image{Source=Skin.Logo("DDD1FF"),Width=frame.Width*.45,Height=frame.Height*.45};
        }
    }
    static void Stop(ref CancellationTokenSource job){
        if(job!=null){job.Cancel();job.Dispose();job=null;}
    }
    void StopPreview(){Stop(ref coverJob);Stop(ref waveJob);}
    async void LoadArt(Track track){
        coverJob=new CancellationTokenSource();var token=coverJob.Token;
        try{
            var art=await Task.Run(()=>MediaPreview.Cover(track.PathName,token));
            if(art==null||token.IsCancellationRequested||selected!=track)return;
            track.Art=art;Artwork(cover,art);Filter();
        }catch(Exception){/* Missing artwork must never block export. */}
    }
    void SelectTrack(Track track){
        StopPreview();selected=track;current=null;recordings.Clear();Filter();
        lastOutput="";listen.IsEnabled=mix.IsEnabled=takes.IsEnabled=false;
        takes.Content="暂无录音";length.Text="--:--";wave.Children.Clear();
        LyricsEnabled(track!=null);
        headline.Text=lyricTitle.Text=track==null?"请选择歌曲":track.Title;
        headline.ToolTip=lyricTitle.ToolTip=headline.Text;
        if(track!=null)lyricTitle.Text=track.Title+"    ·    "+track.Id;
        initial=label=source.Text=editor.Text=indicator.Text="";dirty=false;
        editor.IsUndoEnabled=false;editor.IsUndoEnabled=true;
        Artwork(cover,track==null?null:track.Art);
        status.Text="曲库里暂时没有歌曲。";
        if(track==null)return;
        if(track.Art==null)LoadArt(track);
        string folderName=Path.Combine(Song,"takes");
        if(Directory.Exists(folderName))foreach(string dir in Directory.GetDirectories(folderName).OrderByDescending(x=>x)){
            if(!File.Exists(Path.Combine(dir,"take.wav")))continue;
            try{
                var json=Studio.Read(Path.Combine(dir,"take.json"));
                double pitch=Studio.Num(json,"pitch_shift");
                string desc=Path.GetFileName(dir).Replace('T',' ').Replace('_',':')+"    ·    "+
                    (pitch==0?"原调":(pitch>0?"升 ":"降 ")+Math.Abs(pitch)+" 个半音");
                recordings.Add(new Take{PathName=dir,Description=desc,Seconds=Studio.Num(json,"duration")});
            }catch{continue;}
        }
        if(recordings.Count>0)SelectTake(0);
        else{
            status.Text="没有可用的录音。请先在主程序保存演唱记录，等同步完成后刷新曲库。";
            Text(wave,"尚无录音波形",0,26,460,14,Muted);
        }
        try{
            string file=Path.Combine(Song,"lyrics.json");
            if(File.Exists(file))initial=File.ReadAllText(file);
            var lrc=Studio.Candidate(Song,null);
            if(lrc!=null)LoadLrc(lrc);
            else source.Text="未找到同名 LRC 文件，可以选择歌词文件，或用本地 AI 识别。";
        }catch(Exception e){source.Text=e.Message;}
    }
    void ChooseTake(){
        if(recordings.Count>0)Menu(takes,recordings.Select(t=>t.Description).ToArray(),SelectTake);
    }
    void SelectTake(int index){
        current=recordings[index];takes.Content=current.Description+"     ▾";takes.IsEnabled=true;
        lastOutput="";listen.IsEnabled=false;
        int sec=(int)Math.Max(0,current.Seconds);length.Text=(sec/60).ToString("00")+":"+(sec%60).ToString("00");
        mix.IsEnabled=File.Exists(Path.Combine(Song,"inst.wav"));
        status.Text=mix.IsEnabled?"上下拖动旋钮调节，滚轮微调，双击复位。导出只包含你的人声和伴奏。":"缺少伴奏，请确认备歌及同步已经完成。";
        LoadWave(current);
    }
    async void LoadWave(Take take){
        Stop(ref waveJob);waveJob=new CancellationTokenSource();var token=waveJob.Token;
        wave.Children.Clear();Text(wave,"读取录音波形…",0,27,450,14,Muted);
        try{
            var bars=await Task.Run(()=>MediaPreview.Peaks(take.PathName,token));
            if(token.IsCancellationRequested||current!=take)return;
            wave.Children.Clear();
            for(int i=0;i<bars.Length;i++){
                double height=Math.Max(3,52*bars[i]);
                Box(wave,i*5,28-height/2,3,height,1.5,Blend("DAC5FF","9C8CE8"));
            }
            wave.ToolTip="本次麦克风录音的峰值波形";
        }catch(Exception){
            if(token.IsCancellationRequested||current!=take)return;
            wave.Children.Clear();Text(wave,"暂时无法预览波形，请检查录音文件和 FFmpeg。",0,27,475,14,Muted);
        }
    }
}
