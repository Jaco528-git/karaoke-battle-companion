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
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibraryEx(string name,IntPtr file,int flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr AddDllDirectory(string path);
    [DllImport("karaoke_engine.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ke_runtime_create(byte[] dll,int ep,int device,int threads,out IntPtr runtime);
    [DllImport("karaoke_engine.dll",CallingConvention=CallingConvention.Cdecl)] static extern void ke_runtime_destroy(IntPtr runtime);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Callback(float fraction, IntPtr stage,IntPtr state);
    [DllImport("karaoke_engine.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ke_whisper(IntPtr runtime,byte[] model,byte[] wav,byte[] options,byte[] output,Callback cb,IntPtr user);
    static byte[] U(string s){return Encoding.UTF8.GetBytes(s+"\0");}
    static IntPtr engine;
    static void LoadEngine(){
        if(engine!=IntPtr.Zero)return;
        string f=Path.Combine(App,"karaoke_engine.dll");
        var version=FileVersionInfo.GetVersionInfo(Path.Combine(App,"karaoke_battle.exe"));
        if(version.FileMajorPart!=2 || version.FileMinorPart!=2 || version.FileBuildPart!=2)
            throw new InvalidOperationException("原生接口仅验证过 2.2.2。请先恢复兼容版，或关闭混响导出。");
        AddDllDirectory(App);
        engine=LoadLibraryEx(f,IntPtr.Zero,0x1100);
        if(engine==IntPtr.Zero)throw new IOException("无法载入本机音频引擎。");
    }
    // The model's vocabulary uses the reversible GPT-2 byte alphabet.
    static Func<object[],string> Decoder(string model){
        var table=(Json)((Json)Read(Path.Combine(model,"tokenizer.json"))["model"])["vocab"];
        var inverse=table.ToDictionary(x=>Convert.ToInt32(x.Value),x=>x.Key);
        int extra=256;var map=new Dictionary<char,byte>();
        for(int i=0;i<256;i++){
            bool literal=(i>=33&&i<=126)||(i>=161&&i<=172)||i>=174;
            map[(char)(literal?i:extra++)]=(byte)i;
        }
        return ids=>{
            var bytes=new List<byte>();
            foreach(object id in ids){
                string word;if(!inverse.TryGetValue(Convert.ToInt32(id),out word))continue;
                foreach(char c in word)bytes.Add(map[c]);
            }
            return Encoding.UTF8.GetString(bytes.ToArray()).Trim();
        };
    }
    public static string DecodeFile(string model,string file){
        var decode=Decoder(model);var lines=new List<string>();var seen=new HashSet<string>();
        foreach(Json part in (System.Collections.IEnumerable)Read(file)["segments"]){
            string text=decode(((System.Collections.IEnumerable)part["tokens"]).Cast<object>().ToArray()).Replace("\r"," ").Replace("\n"," ");
            if(text.Length==0||Regex.IsMatch(text,@"^(詞曲|词曲|作[詞词曲]|编曲|編曲|演唱|制作人|製作人|原唱)[\s:：]|字幕组|字幕組|amara\.org",RegexOptions.IgnoreCase))continue;
            var time=TimeSpan.FromSeconds(Math.Max(Num(part,"start"),0));
            lines.Add(String.Format("[{0:00}:{1:00}.{2:00}]{3}",(int)time.TotalMinutes,time.Seconds,time.Milliseconds/10,text));
            seen.Add(text);
        }
        if(lines.Count==0 || (lines.Count>=6 && seen.Count==1))throw new InvalidDataException("没有得到有效歌词，现有字幕已保留。请换用原曲或导入 LRC。");
        return String.Join(Environment.NewLine,lines);
    }
    public static string Recognize(string song,int language,bool mix,CancellationToken cancel,Action<string> status){
        string link=DataRoot();if(!Directory.Exists(Path.Combine(link,"models")))link=Shared;
        string model=Path.Combine(link,"models","whisper-large-v3");
        if(!File.Exists(Path.Combine(model,@"onnx\decoder_model_merged.onnx_data")))throw new IOException("需要先在简中版中下载 Whisper large-v3 模型。");
        string folder=NewJob(),wav=Path.Combine(folder,"input.wav"),outFile=Path.Combine(folder,"recognition.json");
        IntPtr rt=IntPtr.Zero;
        try{
            status("准备 16 kHz 单声道人声…");
            string audio=Path.Combine(song,mix?"mix.wav":"vocals.wav");
            Run("-v error -i "+Q(audio)+" -ac 1 -ar 16000 -af volume=4dB,alimiter=limit=0.95:level=false:latency=true -c:a pcm_s16le "+Q(wav),cancel);
            status("加载本机 Whisper 模型…");LoadEngine();
            string cuda=Path.Combine(link,"cuda_pack");
            bool gpu=File.Exists(Path.Combine(cuda,"onnxruntime_providers_cuda.dll"));
            if(gpu)AddDllDirectory(cuda);
            string dll=Path.Combine(gpu?cuda:App,"onnxruntime.dll");
            if(ke_runtime_create(U(dll),gpu?1:0,0,4,out rt)!=0){
                rt=IntPtr.Zero;
                if(!gpu || ke_runtime_create(U(Path.Combine(App,"onnxruntime.dll")),0,0,4,out rt)!=0)
                    throw new IOException("模型运行库加载失败，请先通过同步启动器启动一次简中版。");
            }
            int last=-1;
            Callback progress=(f,stage,data)=>{
                int percent=(int)(100*f);
                if(percent!=last && !cancel.IsCancellationRequested){last=percent;status("本机识别中   "+percent+"%   ·   不会自动替换已有歌词");}
                return cancel.IsCancellationRequested?1:0;
            };
            var opts=new Json{{"task_token",50360},{"prompt_tokens",new int[0]},{"condition_on_previous",false}};
            if(language>0)opts["language_token"]=language;
            int err=ke_whisper(rt,U(model),U(wav),U(JS().Serialize(opts)),U(outFile),progress,IntPtr.Zero);
            cancel.ThrowIfCancellationRequested();
            if(err!=0)throw new IOException("识别未完成，请核对模型、显存或在退出主程序后重试。");
            return DecodeFile(model,outFile);
        }finally{if(rt!=IntPtr.Zero)ke_runtime_destroy(rt);Clean(folder,wav,outFile);}
    }
}