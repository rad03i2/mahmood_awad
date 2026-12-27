using System.Windows.Media.Effects;
namespace StoreDebt;

public partial class Shell : Window
{
    const string Ink="#19293A", Muted="#62726F", Green="#10583F", Mint="#EBF7F1", White="#FFFFFF",
        Red="#BA3536", Blush="#FFF1F0", Line="#E0EAE5", Clear="Transparent", Soft="#F5F9F7";
    static SolidColorBrush Brush(string hex)
    {
        var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();return b;
    }
    static TextBlock T(string? text,double size=15,string color=Ink,bool bold=false,bool center=false) =>
        new(){Text=Digits(text),FontSize=size,Foreground=Brush(color),
            FontWeight=bold?FontWeights.Bold:FontWeights.Normal, VerticalAlignment=VerticalAlignment.Center,
            TextAlignment=center?TextAlignment.Center:TextAlignment.Right,
            TextTrimming=TextTrimming.CharacterEllipsis};
    static TextBlock P(string text,string color=Muted,double size=14,bool center=false)
    {
        var t=T(text,size,color,false,center);
        t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;return t;
    }
    static TextBlock Glyph(string code,double size=18,string color=Green)
    {
        var icon=T(code,size,color,false,true);
        icon.FontFamily=new FontFamily("Segoe MDL2 Assets");
        icon.FlowDirection=FlowDirection.LeftToRight;
        return icon;
    }
    static Image Pic(string asset,double width)=>new(){
        Source=new BitmapImage(new Uri("pack://application:,,,/Assets/"+asset+".png")),
        Width=width,Stretch=Stretch.Uniform,FlowDirection=FlowDirection.LeftToRight};
    static StackPanel Stack(Orientation o,double gap,params FrameworkElement?[] items)
    {
        var panel=new StackPanel{Orientation=o};
        foreach(var item in items)
        {
            if(item==null)continue;
            if(panel.Children.Count>0)item.Margin=o==Orientation.Vertical?new Thickness(0,gap,0,0):new Thickness(gap,0,0,0);
            panel.Children.Add(item);
        }
        return panel;
    }
    static StackPanel Col(double gap,params FrameworkElement?[] items)=>Stack(Orientation.Vertical,gap,items);
    static StackPanel Row(double gap,params FrameworkElement?[] items)=>Stack(Orientation.Horizontal,gap,items);
    static Grid Layout(bool rows,string sizes,params FrameworkElement[] items)
    {
        var grid=new Grid();
        int i=0;
        foreach(var def in sizes.Split(' ',StringSplitOptions.RemoveEmptyEntries))
        {
            var len=def=="a"?GridLength.Auto:def.EndsWith('*')?
                new GridLength(def=="*"?1:double.Parse(def[..^1],English),GridUnitType.Star)
                :new GridLength(double.Parse(def,English));
            if(rows)grid.RowDefinitions.Add(new(){Height=len});
            else grid.ColumnDefinitions.Add(new(){Width=len});
            if(i<items.Length)
            {
                if(rows)Grid.SetRow(items[i],i);else Grid.SetColumn(items[i],i);
                grid.Children.Add(items[i]);
            }
            i++;
        }
        return grid;
    }
    static Grid Across(string sizes,params FrameworkElement[] items)=>Layout(false,sizes,items);
    static Grid Down(string sizes,params FrameworkElement[] items)=>Layout(true,sizes,items);
    static Border Pad(FrameworkElement item,double x,double y)=>new(){Child=item,Padding=new Thickness(x,y,x,y)};
    static Border Card(FrameworkElement item,double pad=18,string bg=White,double radius=15,bool shadow=true)
    {
        var b=new Border{Child=item,Background=Brush(bg),CornerRadius=new(radius),
            Padding=new Thickness(pad),BorderThickness=new(1),BorderBrush=Brush(bg==White?Line:bg)};
        if(shadow)b.Effect=new DropShadowEffect{Color=Color.FromRgb(23,72,54),ShadowDepth=3,BlurRadius=14,Opacity=.055};
        return b;
    }
    static Border LineRow(FrameworkElement item,double x=12,double y=10)=>new(){
        Child=item,Background=Brush(White),Padding=new Thickness(x,y,x,y),BorderThickness=new(0,0,0,1),BorderBrush=Brush(Line)};
    static ScrollViewer Scroll(FrameworkElement item) => new(){
        Content=item,PanningMode=PanningMode.VerticalOnly,CanContentScroll=false,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
        PanningDeceleration=.002,Focusable=false};
    static Button Btn(object content,Action click,string bg=Mint,string fg=Green,bool compact=false)
    {
        var b=new Button{Content=content,Background=Brush(bg),Foreground=Brush(fg),HorizontalContentAlignment=HorizontalAlignment.Center};
        if(compact){b.Padding=new Thickness(11,5,11,5);b.MinHeight=36;b.FontSize=14;}
        b.Click+=(_,e)=>{e.Handled=true;click();};
        return b;
    }
    static Button Primary(object label,Action click)=>Btn(label,click,Green,White);
    static TextBox Input(string hint="",string? value="",int length=200)
    {
        var box=new TextBox{Tag=hint,Text=Digits(value),MaxLength=length,TextAlignment=TextAlignment.Right};
        box.TextChanged+=(_,_)=>{
            var s=Digits(box.Text);
            if(s!=box.Text){int i=box.CaretIndex;box.Text=s;box.CaretIndex=i;}
        };
        return box;
    }
    static FrameworkElement Avatar(Customer p,double d=42)
    {
        var a=Card(T(StringInfo.GetNextTextElement(p.Name),18,Green,true,true),0,"#E6F3ED",d/2,false);
        a.Width=a.Height=d;a.VerticalAlignment=VerticalAlignment.Center;return a;
    }
    static void Menu(FrameworkElement host,params (string name,Action action)[] options)
    {
        var menu=new ContextMenu{FlowDirection=FlowDirection.RightToLeft,FontSize=15,Padding=new Thickness(5)};
        foreach(var opt in options)
        {
            var m=new MenuItem{Header=opt.name,Padding=new Thickness(13,9,13,9),Foreground=Brush(opt.name.StartsWith("حذف")?Red:Ink)};
            m.Click+=(_,_)=>opt.action();menu.Items.Add(m);
        }
        host.ContextMenu=menu;
        host.ContextMenuOpening+=(_,e)=>{if(Touch.Recent)e.Handled=true;};
    }
}
