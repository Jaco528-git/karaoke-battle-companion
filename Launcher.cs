using System;
using System.ComponentModel;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Linq;

static class KBSync {
    const string Title = "Karaoke Battle 简中版";
    static readonly string home = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
    static readonly string app = Path.Combine(home, "App");
    static readonly string lib = Path.Combine(home, "Shared");
    static readonly string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KBSync", Hash(Encoding.UTF8.GetBytes(home.ToUpperInvariant())).Substring(0,12));
    static readonly string data = Path.Combine(local,"Data");
    static readonly string[] dirs = {"models","cuda_pack","sidecars","songs"};
    static bool Equal(string a, string b) {return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static string Hash(byte[] b) {using(var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-","");}
    static string HashFile(string path) {
        using(var h=SHA256.Create()) using(var f=File.OpenRead(path)) return BitConverter.ToString(h.ComputeHash(f)).Replace("-","");
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input,int length,IntPtr output,int outLength,out uint returned,IntPtr overlap);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFinalPathNameByHandle(SafeFileHandle h,StringBuilder name,uint count,uint flags);
    static string Real(string dir) {
        using(var h=CreateFile(dir,0,7,IntPtr.Zero,3,0x02000000,IntPtr.Zero)) {
            if(h.IsInvalid)throw new Win32Exception();
            var b=new StringBuilder(32768);
            if(GetFinalPathNameByHandle(h,b,32768,0)==0)throw new Win32Exception();
            return b.ToString();
        }
    }
    static void Connect(string dir, string dst) {
        if(!Directory.Exists(dst))throw new IOException("请等待百度网盘同步完成。\n"+dst);
        if(!Directory.Exists(dir) || ((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0 && !Directory.EnumerateFileSystemEntries(dir).Any())) {
            Directory.CreateDirectory(dir);
            using(var h=CreateFile(dir,0x40000000,7,IntPtr.Zero,3,0x02200000,IntPtr.Zero)){
                if(h.IsInvalid)throw new Win32Exception();
                byte[] a=Encoding.Unicode.GetBytes(@"\??\"+dst), b=Encoding.Unicode.GetBytes(dst);
                using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)) {
                    w.Write(0xA0000003u);w.Write((ushort)(12+a.Length+b.Length));w.Write((ushort)0);
                    w.Write((ushort)0);w.Write((ushort)a.Length);w.Write((ushort)(a.Length+2));w.Write((ushort)b.Length);
                    w.Write(a);w.Write((ushort)0);w.Write(b);w.Write((ushort)0);
                    byte[] buffer=ms.ToArray();
                    uint returned;
                    if(!DeviceIoControl(h,0x900A4,buffer,buffer.Length,IntPtr.Zero,0,out returned,IntPtr.Zero))
                        throw new Win32Exception();
                }
            }
        }
        if(!Equal(Real(dir),Real(dst)))throw new IOException("本机已有同名数据目录，已保留原文件。\n"+dir);
    }
    static void CheckFiles(){
        foreach(string dir in dirs)if(!Directory.Exists(Path.Combine(lib,dir)))throw new IOException("请先同步完整的 KaraokeBattle 文件夹。\n缺少 "+dir);
        using(var sr=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("check.txt"))){
            string line;
            while((line=sr.ReadLine())!=null){
                string[] s=line.Split('|');var f=new FileInfo(Path.Combine(home,s[1]));
                bool software=s[1].StartsWith(@"App\");
                if(!f.Exists || f.Length==0 || ((software || s[1].StartsWith(@"Shared\models\")) && f.Length!=long.Parse(s[0])) ||
                    (software && !Equal(HashFile(f.FullName),s[2])))
                    throw new IOException("程序或模型还未同步完整，或版本发生变化。请检查百度网盘后重试。\n"+s[1]);
            }
        }
    }
    static void Shortcut(){
        string desk=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string launcher=Assembly.GetExecutingAssembly().Location;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach(string label in new[]{Title,Title+"（同步）"}){
            string path=Path.Combine(desk,label+".lnk");
            dynamic link=shell.CreateShortcut(path);
            if(File.Exists(path)){
                if(Equal(link.TargetPath,launcher))return;
                continue;
            }
            link.TargetPath=launcher;
            link.WorkingDirectory=home;
            link.Description="从百度网盘同步空间启动 Karaoke Battle";
            link.IconLocation=Path.Combine(app,"karaoke_battle.exe")+",0";
            link.Save();
            return;
        }
    }
    [STAThread] static void Main(){
        try {
            bool created;
            using(var gate=new Mutex(true,@"Local\KaraokeBattleSyncStart",out created)){
                if(!created)return;
                if(Process.GetProcessesByName("karaoke_battle").Length>0)
                    throw new IOException("Karaoke Battle 已经在运行，请先退出再打开。");
                CheckFiles();
                Directory.CreateDirectory(data);
                foreach(string d in dirs) Connect(Path.Combine(data,d),Path.Combine(lib,d));
                string profile=Path.Combine(local,"Profile");
                Directory.CreateDirectory(profile);
                if(File.Exists(Path.Combine(profile,@"com.karaokebattle\karaoke_battle\KaraokeBattle\location.json")))
                    throw new IOException("数据位置已被手动更改，请先检查本机配置，避免曲库写入其他位置。");

                var start=new ProcessStartInfo(Path.Combine(app,"karaoke_battle.exe")){WorkingDirectory=app,UseShellExecute=false};
                start.EnvironmentVariables["APPDATA"]=profile;
                start.EnvironmentVariables["KE_APP_SUPPORT"]=data;
                var log=Path.Combine(data,@"logs\app.log");
                DateTime since=DateTime.UtcNow.AddSeconds(-1);
                using(var child=Process.Start(start)){
                    for(int i=0;i<240;i++){
                        Thread.Sleep(250);child.Refresh();
                        if(child.HasExited)return;
                        if(child.MainWindowHandle!=IntPtr.Zero && File.Exists(log) && File.GetLastWriteTimeUtc(log)>since){
                            Thread.Sleep(1800);
                            if(child.HasExited)return;
                            File.WriteAllText(Path.Combine(local,"started"),"1");
                            try{Shortcut();}catch(Exception e){MessageBox.Show("已启动。创建桌面快捷方式时遇到问题。\n"+e.Message,Title);}
                            return;
                        }
                    }
                    MessageBox.Show("未能核实启动状态。请检查程序主窗口，桌面快捷方式暂时保持原样。",Title);
                }
            }
        }catch(Exception ex){MessageBox.Show(ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}