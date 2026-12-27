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

static partial class Studio {
    public static readonly string Root=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    public static readonly string Shared=Path.Combine(Root,"Shared");
    public static readonly string App=Path.Combine(Root,"App");
    static readonly string Cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KBCompanion");
    static readonly string Ffmpeg=Path.Combine(Shared,"sidecars","ffmpeg.exe");
    public static string DataRoot(){
        using(var hash=SHA256.Create()){
            string key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Root.ToUpperInvariant()))).Replace("-","").Substring(0,12);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KBSync",key,"Data");
        }
    }
    public static JavaScriptSerializer JS(){return new JavaScriptSerializer{MaxJsonLength=32000000,RecursionLimit=100};}
    public static Json Read(string f){return JS().Deserialize<Json>(File.ReadAllText(f,Encoding.UTF8));}
    public static double Num(Json j,string k,double fallback=0){return j.ContainsKey(k)&&j[k]!=null?Convert.ToDouble(j[k],CultureInfo.InvariantCulture):fallback;}
    public static string F(double d){return d.ToString("0.######",CultureInfo.InvariantCulture);}
    public static string NewJob(){
        string dir=Path.Combine(Cache,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);return dir;
    }
    public static string Safe(string s){foreach(char c in Path.GetInvalidFileNameChars())s=s.Replace(c,'_');return s.Trim(' ','.');}
    public static string Q(string s){return "\""+s.Replace("\"","")+"\"";}
    public static string Run(string args,CancellationToken cancel){
        var psi=new ProcessStartInfo(Ffmpeg,"-nostdin -hide_banner -n "+args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8};
        using(var p=Process.Start(psi)){
            var err=p.StandardError.ReadToEndAsync();
            while(!p.WaitForExit(170))if(cancel.IsCancellationRequested){try{p.Kill();}catch{}p.WaitForExit();break;}
            cancel.ThrowIfCancellationRequested();
            string msg=err.Result;
            if(p.ExitCode!=0)throw new IOException("音频处理失败\n"+msg.Substring(Math.Max(0,msg.Length-460)));
            return msg;
        }
    }
    static double Level(string file,double length,CancellationToken cancel){
        var m=Regex.Match(Run("-t "+F(length)+" -i "+Q(file)+" -vn -af volumedetect -f null -",cancel),@"mean_volume:\s*(-?[\d.]+) dB");
        if(!m.Success)throw new IOException("不能读取音量，请确认音频已同步。");
        return double.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture);
    }
    public static string Export(string take,string output,int vocal,int music,int wet,int fine,CancellationToken cancel,Action<string> status){
        if(File.Exists(output))throw new IOException("目标文件已存在，请选一个新文件名。");
        string song=Directory.GetParent(take).Parent.FullName;
        string voice=Path.Combine(take,"take.wav"), backing=Path.Combine(song,"inst.wav");
        var meta=Read(Path.Combine(take,"take.json"));
        string info=voice+".json";var wav=File.Exists(info)?Read(info):new Json();
        double offset=Num(wav,"track_start_offset")-Num(wav,"latency",Num(meta,"latency"))+fine/1000.0;
        double pitch=Num(meta,"pitch_shift"),length=Num(wav,"duration",Num(meta,"duration"));
        double dur=length+offset;
        if(length<=0.1 || dur<=0.1 || dur>43200 || Math.Abs(pitch)>24 || Math.Abs(offset)>43200)throw new IOException("录音时间或调号异常。");
        if(!File.Exists(voice)||!File.Exists(backing))throw new IOException("录音或纯伴奏文件不完整，请等同步完成。");
        if(music==0 && vocal==0)throw new IOException("至少保留一个声部。");
        string ext=Path.GetExtension(output).ToLowerInvariant();
        if(!new[]{".mp3",".wav",".flac"}.Contains(ext))throw new IOException("请选择 MP3、WAV 或 FLAC。");
        string folder=NewJob(),raw=Path.Combine(folder,"dry.wav"),room=Path.Combine(folder,"room.wav"),result=Path.Combine(folder,"mix"+ext);
        try{
            status("测量人声与伴奏音量…");
            double b=Level(backing,dur,cancel),v=Level(voice,length,cancel);
            if(v<-80)throw new IOException("这次录音中几乎没有人声，请检查麦克风。");
            double gain=Math.Pow(10,Math.Min(24,Math.Max(-12,b-v-2))/20.0);
            string shift="aresample=44100";
            if(Math.Abs(pitch)>0.001){
                double ratio=Math.Pow(2,pitch/12);
                shift+=",asetrate="+F(44100*ratio)+",aresample=44100,atempo="+F(1/ratio);
            }
            string align=offset<0?"atrim=start="+F(-offset)+",asetpts=PTS-STARTPTS":"adelay="+Math.Round(offset*1000)+":all=1";
            status("按录制时的调号和麦克风延迟对齐…");
            Run("-v error -i "+Q(voice)+" -af "+Q("aformat=channel_layouts=mono,aresample=44100,"+align)+" -c:a pcm_f32le "+Q(raw),cancel);
            if(wet>0){
                status("渲染立体声混响…");Hall(raw,room,wet/100f,cancel);
            }
            string enc=ext==".mp3"?"libmp3lame -b:a 320k":ext==".flac"?"flac -sample_fmt s32":"pcm_s24le";
            double stop=Math.Min(dur+(wet>0?1.2:0),Num(Read(Path.Combine(song,"meta.json")),"duration_sec",dur)+1.2);
            string filter="[0:a]"+shift+",volume="+F(music/100.0)+",apad[bg];[1:a]"+(wet>0?"":"pan=stereo|c0=c0|c1=c0,")+"volume="+F(vocal*gain/100)+",apad[fg];[bg][fg]amix=inputs=2:normalize=0,atrim=duration="+F(stop)+",afade=t=out:st="+F(Math.Max(0,stop-.32))+":d=0.32,alimiter=limit=0.92:level=false:latency=true[out]";
            status("合成人声与伴奏，写入 "+ext.ToUpperInvariant()+"…");
            Run("-v error -i "+Q(backing)+" -i "+Q(wet>0?room:raw)+" -filter_complex "+Q(filter)+" -map "+Q("[out]")+" -map_metadata -1 -ar 44100 -ac 2 -c:a "+enc+" "+Q(result),cancel);
            if(new FileInfo(result).Length<1000)throw new IOException("输出文件不完整。");
            cancel.ThrowIfCancellationRequested();
            string pending=output+"."+Guid.NewGuid().ToString("N")+".part";
            try{
                using(var src=File.OpenRead(result))
                using(var dst=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    src.CopyTo(dst);dst.Flush(true);
                }
                if(new FileInfo(pending).Length!=new FileInfo(result).Length)throw new IOException("文件写入不完整。");
                File.Move(pending,output);
            }finally{if(File.Exists(pending))File.Delete(pending);}
            return "已导出 "+Path.GetFileName(output)+"   ·   "+F(Math.Round(stop,1))+" 秒";
        }finally{Clean(folder,raw,room,result);}
    }

    // Four damped feedback combs per side followed by two all-pass diffusers.
    static void Hall(string input,string output,float wet,CancellationToken cancel){
        const int rate=44100;
        using(var src=new BinaryReader(File.OpenRead(input)))
        using(var dst=new BinaryWriter(File.Open(output,FileMode.CreateNew))){
            if(src.ReadUInt32()!=0x46464952)throw new InvalidDataException("需要 WAV 格式。");
            src.BaseStream.Position=12;int n=0;
            while(src.BaseStream.Position<src.BaseStream.Length){
                uint tag=src.ReadUInt32();int size=src.ReadInt32();
                if(tag==0x61746164){n=size/4;break;}
                if(size<0)throw new InvalidDataException();
                src.BaseStream.Position+=size+(size&1);
            }
            if(n<=0)throw new InvalidDataException();
            int total=n+rate*12/10;
            dst.Write(0x46464952);dst.Write(36+8*total);dst.Write(0x45564157);
            dst.Write(0x20746d66);dst.Write(16);dst.Write((short)3);dst.Write((short)2);
            dst.Write(rate);dst.Write(rate*8);dst.Write((short)8);dst.Write((short)32);
            dst.Write(0x61746164);dst.Write(total*8);
            int[] lens={1283,1559,1847,1999,347,173,1307,1583,1871,2039,379,211};
            float[][] mem=lens.Select(x=>new float[x]).ToArray();
            float[] low=new float[12],feedback=lens.Select(x=>(float)Math.Pow(.001,x/(rate*1.15))).ToArray();
            for(int i=0;i<total;i++){
                if((i&16383)==0)cancel.ThrowIfCancellationRequested();
                float x=i<n?src.ReadSingle():0;
                for(int j=0;j<=6;j+=6){
                    float y=0;
                    for(int k=j;k<j+4;k++){
                        int ix=i%lens[k];float v=mem[k][ix];low[k]=v*.62f+low[k]*.38f;
                        mem[k][ix]=x+low[k]*feedback[k];y+=v*.39f;
                    }
                    for(int k=j+4;k<j+6;k++){
                        int ix=i%lens[k];float z=mem[k][ix];
                        mem[k][ix]=y+z*.5f;y=z-.5f*mem[k][ix];
                    }
                    dst.Write((1-wet)*x+wet*y);
                }
            }
        }
    }

    static void Clean(string folder,params string[] files){
        try{foreach(var f in files)if(File.Exists(f))File.Delete(f);Directory.Delete(folder,false);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}