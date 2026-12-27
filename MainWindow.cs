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
[assembly:System.Reflection.AssemblyVersion("1.1.1.0")]
[assembly:System.Reflection.AssemblyProduct("K 歌助手")]
internal partial class MainWindow: Window {
    const string White="F8F7FF",Muted="ACADC2",Purple="C0AAFF",Edge="30303E",Surface="1C1D28";
    readonly Canvas root=new Canvas{Width=1080,Height=704,Background=Ink("12131B")};
    readonly Canvas library=new Canvas(), audio=new Canvas(), lyrics=new Canvas();
    readonly StackPanel entries=new StackPanel();
    readonly Dial[] dials={
        new Dial("我的人声",Purple,0,180,100,"%"),
        new Dial("纯伴奏","87DAD9",0,160,88,"%"),
        new Dial("立体声混响","F6B193",0,55,13,"%"),
        new Dial("人声对齐","A9BFFF",-500,500,0," ms")
    };
    readonly Button[] formats=new Button[3];
    readonly string[] types={"MP3","WAV","FLAC"};
    readonly string[] locales={"中文","自动检测","粤语","日语","英语"};
    readonly Canvas wave=new Canvas();
    readonly ScrollViewer scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    Button mix,listen,abort,takes,language,exportTab,lyricTab,write,manual,folder,recognize,save;
    TextBox editor,search;
    CheckBox original;
    Border cover,underline;
    TextBlock status,headline,lyricTitle,length,source,rate,indicator;
    int formatIndex,langIndex;
    string initial="",label="",lastOutput="",lastFolder=Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
    bool dirty;
    CancellationTokenSource cts;
    string Song {get{return selected==null?null:selected.PathName;}}
    MainWindow(){
        Title="K 歌助手 · 录音棚";FontFamily=Skin.Face;FontSize=15;Background=Ink("12131B");
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanMinimize;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Resources[SystemColors.ScrollBarBrushKey]=Ink("232431");
        Resources[SystemColors.ControlBrushKey]=Ink("38384D");
        double scale=Math.Min(1, Math.Min((SystemParameters.WorkArea.Width-16)/1080,(SystemParameters.WorkArea.Height-16)/704));
        Width=1080*scale;Height=704*scale;
        Content=new Viewbox{Child=root,Stretch=Stretch.Uniform};
        ImageSource mark=Skin.Logo(Purple);
        // Keep the taskbar and the in-app mark in sync with the executable's icon.
        try{
            using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(typeof(MainWindow).Assembly.Location)){
                if(icon!=null){
                    mark=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                        icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    mark.Freeze();
                }
            }
        }catch(System.ComponentModel.Win32Exception){ /* Keep the vector mark if the shell is unavailable. */ }
        catch(ArgumentException){ /* The shell may reject some network paths. */ }
        Icon=mark;
        Put(root,library,0,0,250,704);
        library.Background=Ink("191A24");
        Put(root,new Image{Source=mark,Stretch=Stretch.Uniform},21,19,38,38);
        Text(root,"K 歌助手",66,38,160,20,White,true);
        var grip=Box(root,0,0,976,70,0,Brushes.Transparent);
        grip.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed) DragMove();};
        Box(root,250,69,830,1,0,Ink(Edge));
        exportTab=ButtonAt(root,"音频导出",267,13,98,45,()=>Tab(false),"00000000",White,17);
        lyricTab=ButtonAt(root,"同步歌词",375,13,98,45,()=>Tab(true),"00000000",Muted,17);
        underline=Box(root,283,66,66,3,1.5,Ink(Purple));
        Symbol(root,"\uE921","最小化",982,14,()=>WindowState=WindowState.Minimized);
        Symbol(root,"\uE8BB","关闭",1028,14,Close);
        Put(root,audio,250,70,830,585);Put(root,lyrics,250,70,830,585);
        Box(root,282,655,766,1,0,Ink(Edge));
        status=Text(root,"正在读取曲库…",282,678,652,13,Muted);
        status.ToolTipOpening+=(s,e)=>status.ToolTip=status.Text;
        status.ToolTip="状态";
        abort=ButtonAt(root,"取消处理",942,662,106,33,()=>{if(cts!=null)cts.Cancel();},"423659",White,14);
        abort.Visibility=Visibility.Collapsed;
        BuildLibrary();BuildAudio();BuildLyrics();Tab(false);
        Loaded+=(s,e)=>SafeRun(Reload);
        Closing+=(s,e)=>{
            if(cts!=null){cts.Cancel();e.Cancel=true;status.Text="正在取消，结束后可以关闭。";return;}
            if(!CanDiscard()){e.Cancel=true;return;}
            StopPreview();
        };
    }
    void Symbol(Canvas panel,string glyph,string title,int x,int y,Action action){
        var btn=ButtonAt(panel,glyph,x,y,40,40,action,"00000000",Muted,15);
        btn.FontFamily=new FontFamily("Segoe MDL2 Assets");btn.ToolTip=title;
        AutomationProperties.SetName(btn,title);
    }
    void BuildLibrary(){
        Box(library,17,88,216,40,10,Ink("232430"),Edge);
        var glass=Text(library,"\uE721",29,108,25,16,Muted);
        glass.FontFamily=new FontFamily("Segoe MDL2 Assets");
        var hint=Text(library,"搜索歌曲",57,107,140,14,Muted);
        hint.IsHitTestVisible=false;
        search=Put(library,Input(),54,89,169,38);
        AutomationProperties.SetName(search,"搜索歌曲");
        search.TextChanged+=(s,e)=>{hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Filter();};
        search.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape)search.Clear();
            if(e.Key==Key.Enter && entries.Children.Count>0){
                var first=entries.Children[0] as Button;
                if(first!=null)first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        };
        Text(library,"我的曲库",25,162,140,14,Muted,true);
        Symbol(library,"\uE72C","刷新曲库",189,142,()=>SafeRun(Reload));
        scroll.Content=entries;
        Put(library,scroll,12,186,237,426);
        Box(library,24,625,201,1,0,Ink(Edge));
        ButtonAt(library,"打开导出目录",20,640,207,44,()=>SafeRun(OpenFolder),"252633","DBD9EB",15);
    }
    TextBox Input(){
        var t=new TextBox{Background=Brushes.Transparent,Foreground=Ink(White),CaretBrush=Ink(Purple),
            BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,
            FontSize=15,SelectionBrush=Ink("9470E5")};
        t.SpellCheck.IsEnabled=false;
        return t;
    }
    void BuildAudio(){
        Box(audio,32,25,766,185,18,Blend("342D52","212230",18),"413B5A");
        cover=Box(audio,53,46,143,143,11,Ink("302849"));
        headline=Text(audio,"请选择歌曲",221,68,394,25,White,true);
        takes=ButtonAt(audio,"暂无录音",216,89,394,36,()=>ChooseTake(),"00000000","D3CEE8",14);
        takes.HorizontalContentAlignment=HorizontalAlignment.Left;
        takes.Padding=new Thickness(6,0,0,0);
        Put(audio,wave,223,131,484,56);
        length=Text(audio,"--:--",708,159,68,14,"DAD5F3",true);
        length.TextAlignment=TextAlignment.Right;
        listen=ButtonAt(audio,"▷  试听上次导出",626,51,148,38,()=>SafeRun(PlayLast),"25FFFFFF",White,14,19);
        listen.IsEnabled=false;
        Text(audio,"混音台",32,251,153,21,White,true);
        ButtonAt(audio,"恢复默认",684,232,114,39,()=>{foreach(var d in dials)d.Reset();},"00000000",Muted,14);
        Box(audio,32,287,766,200,16,Ink(Surface),Edge);
        for(int i=0;i<4;i++){
            if(i>0)Box(audio,32+191*i,323,1,127,0,Ink(Edge));
            Put(audio,dials[i],33+191*i,287,190,200);
        }
        Box(audio,32,516,233,46,11,Ink("20212D"),Edge);
        for(int i=0;i<3;i++){
            int idx=i;
            formats[i]=ButtonAt(audio,types[i],36+76*i,520,73,38,()=>SetFormat(idx));
        }
        rate=Text(audio,"",282,539,202,14,Muted);
        mix=ButtonAt(audio,"导出 MP3",571,513,227,52,()=>SafeRun(Export),Purple,"211635",18,13);
        mix.Background=Blend("CEBCFF","B097FF",10);
        mix.IsEnabled=false;
        SetFormat(0);
    }
    void SetFormat(int i){
        formatIndex=i;
        for(int j=0;j<3;j++){
            formats[j].Background=i==j?Ink("423659"):Brushes.Transparent;
            formats[j].Foreground=Ink(i==j?Purple:Muted);
        }
        rate.Text=new[]{"320 kbps","24 bit  ·  PCM","24 bit  ·  无损"}[i];
        mix.Content="↓    导出 "+types[i];
    }
    void Tab(bool l){
        lyrics.Visibility=l?Visibility.Visible:Visibility.Collapsed;
        audio.Visibility=l?Visibility.Collapsed:Visibility.Visible;
        Canvas.SetLeft(underline,l?391:283);
        exportTab.Foreground=Ink(l?Muted:White);lyricTab.Foreground=Ink(l?White:Muted);
    }
    void BuildLyrics(){
        lyricTitle=Text(lyrics,"请选择歌曲",32,50,580,23,White,true);
        indicator=Text(lyrics,"",609,51,184,14,"87DAD9",true);indicator.TextAlignment=TextAlignment.Right;
        Box(lyrics,32,86,766,78,14,Ink(Surface),Edge);
        manual=ButtonAt(lyrics,"选择 LRC",46,104,107,41,()=>SafeRun(Pick),"333348");
        folder=ButtonAt(lyrics,"匹配文件夹",162,104,116,41,()=>SafeRun(MatchFolder),"333348");
        language=ButtonAt(lyrics,"中文   ▾",303,104,120,41,()=>Menu(language,locales,i=>{langIndex=i;language.Content=locales[i]+"   ▾";}),"333348");
        original=Put(lyrics,new CheckBox{Content="用原曲识别",Foreground=Ink(White),VerticalContentAlignment=VerticalAlignment.Center},444,114,139,25);
        recognize=ButtonAt(lyrics,"本地 AI 识别",600,104,181,41,()=>SafeRun(Recognize),Purple,"211635");
        source=Text(lyrics,"",34,198,750,14,Muted);
        Box(lyrics,32,223,766,243,15,Ink(Surface),Edge);
        editor=Put(lyrics,Input(),49,235,731,219);
        editor.VerticalContentAlignment=VerticalAlignment.Top;editor.AcceptsReturn=true;editor.AcceptsTab=false;
        editor.TextWrapping=TextWrapping.Wrap;editor.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        editor.MaxLength=1000000;editor.FontSize=16;editor.TextChanged+=(s,e)=>{dirty=true;indicator.Text="草稿有改动";};
        AutomationProperties.SetName(editor,"带时间的歌词草稿");
        Text(lyrics,"校对后再写入，原歌词仍保留在字幕列表里。",34,489,760,14,Muted);
        save=ButtonAt(lyrics,"另存为 LRC",32,518,156,45,()=>SafeRun(SaveLrc),"333348");
        write=ButtonAt(lyrics,"设为主歌词并写入",575,515,223,50,()=>SafeRun(Apply),Purple,"211635",16);
        LyricsEnabled(false);
    }
    void LyricsEnabled(bool on){
        foreach(var item in new Control[]{manual,folder,language,original,recognize,save,write,editor})item.IsEnabled=on;
    }
    void Menu(Button target,string[] options,Action<int> choose){
        var menu=new ContextMenu{PlacementTarget=target,Placement=PlacementMode.Bottom,FontFamily=Skin.Face,FontSize=14,MaxHeight=330};
        for(int i=0;i<options.Length;i++){
            int idx=i;var option=new MenuItem{Header=options[i].Replace("_","__"),Padding=new Thickness(10,6,10,6)};
            option.Click+=(s,e)=>SafeRun(()=>choose(idx));menu.Items.Add(option);
        }
        menu.IsOpen=true;
    }
    [STAThread] public static void Main(){
        var app=new Application();
        app.Run(new MainWindow());
    }
}
