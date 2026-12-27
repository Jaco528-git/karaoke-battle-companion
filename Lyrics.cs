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
    static string MatchKey(string s){
        return Regex.Replace(s.Normalize(NormalizationForm.FormKC),@"[\s_\-–—·]+","").ToLowerInvariant();
    }
    public static string Candidate(string song,string extra){
        var j=Read(Path.Combine(song,"meta.json"));string name=Convert.ToString(j["title"]);
        string artist=j.ContainsKey("artist")?Convert.ToString(j["artist"]):"";
        string music=Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        var dirs=new List<string>{song,extra,music,Path.Combine(music,"VipSongsDownload"),Path.Combine(music,"CloudMusic"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads")};
        var keys=new[]{name,artist+" - "+name,name+" - "+artist}.Select(MatchKey).ToArray();
        foreach(string dir in (extra==null?dirs.Distinct():new[]{extra})){
            if(String.IsNullOrEmpty(dir)||!Directory.Exists(dir))continue;
            try{
                var matches=Directory.EnumerateFiles(dir,"*.lrc").Where(f=>keys.Contains(MatchKey(Path.GetFileNameWithoutExtension(f)))).Take(2).ToArray();
                if(matches.Length==1)return matches[0];
                if(matches.Length>1)return null;
            }catch(UnauthorizedAccessException){}catch(IOException){}
        }
        return null;
    }
    public static string ReadLrc(string path){
        var file=new FileInfo(path);if(file.Length>2097152)throw new IOException("字幕文件过大。");
        try{return File.ReadAllText(path,new UTF8Encoding(false,true));}
        catch(DecoderFallbackException){return File.ReadAllText(path,Encoding.GetEncoding(936));}
    }
    public static List<Json> Parse(string input,double duration){
        var stamps=new SortedDictionary<double,string>();
        double delta=0;
        foreach(string row in input.Split('\n')){
            var offset=Regex.Match(row,@"\[offset:([+-]?\d+)\]",RegexOptions.IgnoreCase);
            if(offset.Success){delta=double.Parse(offset.Groups[1].Value,CultureInfo.InvariantCulture)/1000;continue;}
            var times=Regex.Matches(row,@"\[(\d{1,3}):(\d{1,2})(?:[\.:](\d{1,3}))?\]");
            if(times.Count==0)continue;
            var last=times[times.Count-1];
            string words=Regex.Replace(row.Substring(last.Index+last.Length),@"<\d+:\d+(?:[.:]\d+)?>","").Trim();
            foreach(Match t in times){
                double at=int.Parse(t.Groups[1].Value)*60+int.Parse(t.Groups[2].Value)+int.Parse(t.Groups[3].Value.PadRight(3,'0'))/1000.0;
                if(!stamps.ContainsKey(at)||stamps[at]=="")stamps[at]=words;
                else if(words.Length>0&&stamps[at]!=words)stamps[at]+=" / "+words;
            }
        }
        var lines=new List<Json>();var keys=stamps.Keys.ToArray();
        for(int i=0;i<keys.Length;i++){
            string text=stamps[keys[i]];if(text.Length==0)continue;
            double start=Math.Max(0,keys[i]-delta),end=Math.Min(duration,Math.Min(start+10,i+1<keys.Length?keys[i+1]-delta:start+6));
            if(end>start)lines.Add(new Json{{"start",start},{"end",end},{"text",text}});
        }
        if(lines.Count==0)throw new IOException("没有可用的时间行，请使用带时间的 LRC 文件。");
        return lines;
    }
    public static int Apply(string song,string input,string label,string fingerprint){
        string path=Path.Combine(song,"lyrics.json");
        if(!File.Exists(path))throw new IOException("请先在主程序内完成备歌。");
        string before=File.ReadAllText(path);
        if(before!=fingerprint)throw new IOException("字幕已经变化。请刷新后重新确认。");
        var obj=JS().Deserialize<Json>(before);
        if(Num(obj,"version")!=1||!(obj["tracks"] is System.Collections.IList))throw new IOException("不兼容的歌词格式。");
        var tracks=((System.Collections.IEnumerable)obj["tracks"]).Cast<object>().ToList();
        var lines=Parse(input,Num(Read(Path.Combine(song,"meta.json")),"duration_sec"));
        string lang="und-x-companion-"+Guid.NewGuid().ToString("N").Substring(0,8);
        tracks.Add(new Json{{"lang",lang},{"label",label},{"auto",false},{"source","imported"},{"lines",lines}});
        obj["primary"]=lang;obj["tracks"]=tracks;
        string local=Path.Combine(Cache,"Backups",Path.GetFileName(song));Directory.CreateDirectory(local);
        string id=Guid.NewGuid().ToString("N");
        string backup=Path.Combine(local,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+id+".json");
        File.Copy(path,backup,false);
        string tmp=path+"."+id+".tmp";
        try{
            File.WriteAllText(tmp,JS().Serialize(obj),new UTF8Encoding(false));
            if(!lang.Equals(Read(tmp)["primary"])||File.ReadAllText(path)!=before)throw new IOException("字幕已被修改，请刷新曲库。");
            File.Replace(tmp,path,null);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
        return lines.Count;
    }
}