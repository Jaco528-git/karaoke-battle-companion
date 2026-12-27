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

// Decode only local media. Inputs are read-only, no thumbnail or PCM files are written.
internal static class MediaPreview {
    static byte[] Decode(string file,string options,int limit,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var ffmpeg=Path.Combine(Studio.Shared,"sidecars","ffmpeg.exe");
        var info=new ProcessStartInfo(ffmpeg,"-nostdin -v error -protocol_whitelist file,pipe -i "+Studio.Q(file)+" "+options+" pipe:1"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        using(var process=Process.Start(info))
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
            timeout.CancelAfter(15000);
            using(timeout.Token.Register(()=>{try{if(!process.HasExited)process.Kill();}catch{}}))
            using(var data=new MemoryStream()){
                try{
                    process.BeginErrorReadLine();
                    var pipe=process.StandardOutput.BaseStream;
                    var block=new byte[16384]; int count;
                    while((count=pipe.Read(block,0,block.Length))>0){
                        if(data.Length+count>limit)throw new IOException("媒体文件超出预览范围");
                        data.Write(block,0,count);
                    }
                    process.WaitForExit();
                    timeout.Token.ThrowIfCancellationRequested();
                    return process.ExitCode==0?data.ToArray():null;
                }finally{try{if(!process.HasExited)process.Kill();}catch{}}
            }
        }
    }
    public static BitmapImage Cover(string song,CancellationToken token){
        foreach(string name in new[]{"cover.jpg","cover.png","thumbnail.jpg","video.mp4","source.mp3","source.flac","source.m4a"}){
            token.ThrowIfCancellationRequested();
            string file=Path.Combine(song,name);
            if(!File.Exists(file))continue;
            try{
                var raw=Decode(file,"-map 0:v:0 -frames:v 1 -vf scale=340:340:force_original_aspect_ratio=decrease -c:v png -f image2pipe",2000000,token);
                if(raw==null||raw.Length==0)continue;
                using(var stream=new MemoryStream(raw)){
                    var frame=new BitmapImage();
                    frame.BeginInit();frame.CacheOption=BitmapCacheOption.OnLoad;
                    frame.StreamSource=stream;frame.EndInit();frame.Freeze();
                    return frame;
                }
            }catch(OperationCanceledException){throw;}catch(Exception){continue;}
        }
        return null;
    }
    public static double[] Peaks(string take,CancellationToken token){
        byte[] samples=Decode(Path.Combine(take,"take.wav"),"-map 0:a:0 -ac 1 -ar 4000 -f s16le",64000000,token);
        if(samples==null||samples.Length<2)throw new IOException("未能读取波形");
        var peaks=new double[96];
        int count=samples.Length/2;
        for(int i=0;i<count;i++){
            int slot=(int)((long)i*peaks.Length/count);
            peaks[slot]=Math.Max(peaks[slot],Math.Abs((int)BitConverter.ToInt16(samples,2*i)));
        }
        double peak=Math.Max(1,peaks.Max());
        return peaks.Select(v=>Math.Sqrt(v/peak)).ToArray();
    }
}
