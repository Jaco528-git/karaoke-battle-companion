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

internal sealed class Dial : Control {
    readonly int low, high, home;
    readonly string caption, accent, unit;
    int current, start;
    double origin;
    public int Value {
        get { return current; }
        set { current = Math.Max(low, Math.Min(high, value)); InvalidateVisual(); }
    }
    public Dial(string title, string color, int min, int max, int initial, string suffix) {
        low=min; high=max; home=initial; current=home;
        caption=title; accent=color; unit=suffix;
        Cursor=Cursors.SizeNS;
        AutomationProperties.SetName(this, title);
        Focusable=true;
        ToolTip=(min<0?"正值让人声晚一点，负值让人声早一点。\n":"")+"上下拖动调节，滚轮或方向键微调，双击复位";
    }
    public void Reset(){Value=home;}
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
        Focus(); e.Handled=true;
        if(e.ClickCount==2){Reset();return;}
        origin=e.GetPosition(this).Y; start=Value; CaptureMouse();
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        if(IsMouseCaptured) Value=start+(int)Math.Round((origin-e.GetPosition(this).Y)*(high-low)/190.0);
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){ReleaseMouseCapture();}
    protected override void OnMouseWheel(MouseWheelEventArgs e){Value+=Math.Sign(e.Delta);e.Handled=true;}
    protected override void OnKeyDown(KeyEventArgs e) {
        switch(e.Key){
            case Key.Right:case Key.Up:Value++;break;
            case Key.Left:case Key.Down:Value--;break;
            case Key.Home:Reset();break;
            default:return;
        }
        e.Handled=true;
    }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e){base.OnGotKeyboardFocus(e);InvalidateVisual();}
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e){base.OnLostKeyboardFocus(e);InvalidateVisual();}
    static Point At(double radius,double f){
        double angle=Math.PI*(.75+1.5*f);
        return new Point(95+radius*Math.Cos(angle),108+radius*Math.Sin(angle));
    }
    static Pen Stroke(string color,double size){
        return new Pen(Skin.Ink(color),size){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
    }
    static void Ring(DrawingContext dc,double f,string color){
        if(f<=0)return;
        var arc=new ArcSegment(At(53,f),new Size(53,53),0,f>2.0/3,SweepDirection.Clockwise,true);
        var figure=new PathFigure(At(53,0),new[]{arc},false);
        dc.DrawGeometry(null,Stroke(color,4),new PathGeometry(new[]{figure}));
    }
    void Caption(DrawingContext dc,string text,double y,double size,string color){
        var label=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface(Skin.Face,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),
            size,Skin.Ink(color),VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(label,new Point(95-label.Width/2,y-label.Height/2));
    }
    protected override void OnRender(DrawingContext dc){
        dc.DrawRoundedRectangle(Brushes.Transparent,IsKeyboardFocused?Stroke(accent,1):null,new Rect(3,3,184,193),12,12);
        double f=(double)(Value-low)/(high-low);
        Caption(dc,caption,19,16,"D5D6E0");
        for(int j=0;j<=40;j++){
            double r=j/40.0;
            dc.DrawLine(Stroke(r<=f?accent:"565666",1.3),At(60,r),At(j%5==0?68:64,r));
        }
        Ring(dc,1,"373747"); Ring(dc,f,accent);
        var center=new Point(95,108);
        dc.DrawEllipse(Skin.Ink("8004060E"),null,new Point(95,111),45,45);
        dc.DrawEllipse(Skin.Blend("565865","20202A"),Stroke("0D0F15",2),center,44,44);
        dc.DrawEllipse(Skin.Blend("383947","191A24"),Stroke("4B4D5D",1),center,40,40);
        dc.DrawLine(Stroke(accent,4),At(23,f),At(35,f));
        Caption(dc,Value+unit,170,19,accent);
    }
}

internal static class Skin {
    public static readonly FontFamily Face=new FontFamily("Segoe UI, Microsoft YaHei UI");
    public static SolidColorBrush Ink(string hex){
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+hex));
        brush.Freeze();return brush;
    }
    public static Brush Blend(string a,string b,double angle=90){
        return new LinearGradientBrush(Ink(a).Color,Ink(b).Color,angle);
    }
    public static DrawingImage Logo(string color){
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            int x=0;
            foreach(int h in new[]{9,21,30,17,8}){
                dc.DrawRoundedRectangle(Ink(color),null,new Rect(x,15-h*.5,4,h),2,2);x+=6;
            }
        }
        group.Freeze();return new DrawingImage(group);
    }
    public static T Put<T>(Panel panel,T child,double x,double y,double w,double h) where T:FrameworkElement{
        child.Width=w;child.Height=h;
        Canvas.SetLeft(child,x);Canvas.SetTop(child,y);panel.Children.Add(child);
        return child;
    }
    public static Border Box(Panel parent,double x,double y,double w,double h,double radius,Brush fill,string edge=null){
        return Put(parent,new Border{CornerRadius=new CornerRadius(radius),Background=fill,
            BorderThickness=new Thickness(edge==null?0:1),BorderBrush=edge==null?null:Ink(edge)},x,y,w,h);
    }
    public static TextBlock Text(Panel parent,string text,double x,double y,double w,double size,string color,bool bold=false){
        var label=new TextBlock{Text=text,FontSize=size,Foreground=Ink(color),TextTrimming=TextTrimming.CharacterEllipsis,
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,FontFamily=Face,LineHeight=size*1.55,
            LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
        return Put(parent,label,x,y-size*.8,w,size*1.65);
    }
    // Round the entire hit area, including hover, focus and disabled states.
    public static Button ButtonAt(Panel panel,object caption,double x,double y,double w,double h,Action click,
        string bg="00000000",string fg="F8F7FF",double size=15,double radius=10) {
        var content=new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty,new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));
        border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
        border.AppendChild(content);
        var template=new ControlTemplate(typeof(Button)){VisualTree=border};
        foreach(var prop in new[]{UIElement.IsMouseOverProperty,UIElement.IsKeyboardFocusedProperty}){
            var trigger=new Trigger{Property=prop,Value=true};
            trigger.Setters.Add(new Setter(Control.BackgroundProperty,Ink(fg=="211635"?"D8C8FF":"49415F")));
            template.Triggers.Add(trigger);
        }
        var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.48));template.Triggers.Add(disabled);
        var btn=new Button{HorizontalContentAlignment=HorizontalAlignment.Center,Padding=new Thickness(0),Content=caption,Template=template,FontSize=size,Background=Ink(bg),Foreground=Ink(fg),
            FontWeight=FontWeights.SemiBold,Cursor=Cursors.Hand};
        btn.Click+=(o,e)=>click();
        return Put(panel,btn,x,y,w,h);
    }
}
