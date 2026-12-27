using System.Windows.Media.Effects;
namespace StoreDebt;

public partial class Shell : Window
{
    const string Ink="#0B182B", Muted="#394D54", Green="#006C43", Mint="#D5F7E8", White="#FFFFFF",
        Red="#CE142B", Blush="#FFE3E6", Line="#CFDED9", Clear="Transparent", Soft="#ECF4F1";
    static readonly Dictionary<string,SolidColorBrush> brushes=new(StringComparer.OrdinalIgnoreCase);
    static SolidColorBrush Brush(string hex)
    {
        if(brushes.TryGetValue(hex,out var cached))return cached;
        var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        b.Freeze();return brushes[hex]=b;
    }
    static TextBlock T(string? text,double size=15,string color=Ink,bool bold=false,bool center=false) =>
        new(){Text=Digits(text),FontSize=size,Foreground=Brush(color),
            FontWeight=bold?FontWeights.Bold:FontWeights.Normal, VerticalAlignment=VerticalAlignment.Center,
            TextAlignment=center?TextAlignment.Center:TextAlignment.Left,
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
        var surface=new Border{Background=Brush(bg),CornerRadius=new(radius),
            BorderBrush=Brush(bg==White?Line:bg),BorderThickness=new(1)};
        if(!shadow)
        {
            surface.Padding=new Thickness(pad);
            surface.Child=item;
            return surface;
        }
        // Rasterize only the background so the type stays sharp at fractional DPI.
        surface.IsHitTestVisible=false;
        surface.Effect=new DropShadowEffect{Color=Color.FromRgb(0,53,35),ShadowDepth=2,BlurRadius=12,Opacity=.08};
        var layers=new Grid();
        layers.Children.Add(surface);
        layers.Children.Add(Pad(item,pad+1,pad+1));
        return new Border{Child=layers};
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
        b.Click+=(_,e)=>{e.Handled=true;UiSounds.Play(SoundEffect.Touch);click();};
        return b;
    }
    static Button Primary(object label,Action click)=>Btn(label,click,Green,White);
    static TextBox Input(string hint="",string? value="",int length=200)
    {
        var box=new TextBox{Tag=hint,Text=Digits(value),MaxLength=length,TextAlignment=TextAlignment.Left};
        box.TextChanged+=(_,_)=>{
            var s=Digits(box.Text);
            if(s!=box.Text){int i=box.CaretIndex;box.Text=s;box.CaretIndex=i;}
        };
        return box;
    }
    static FrameworkElement Avatar(Customer p,double d=42,bool selected=false)
    {
        var a=Card(T(StringInfo.GetNextTextElement(p.Name),18,selected?White:Green,true,true),0,selected?Green:Mint,d/2,false);
        a.Width=a.Height=d;a.VerticalAlignment=VerticalAlignment.Center;return a;
    }
    static void Menu(FrameworkElement host,params (string name,Action action)[] options)
    {
        var menu=new ContextMenu{FlowDirection=FlowDirection.RightToLeft,FontSize=15,Padding=new Thickness(5)};
        foreach(var opt in options)
        {
            var m=new MenuItem{Header=opt.name,Padding=new Thickness(13,9,13,9),Foreground=Brush(opt.name.StartsWith("حذف")?Red:Ink)};
            m.Click+=(_,_)=>{UiSounds.Play(SoundEffect.Touch);opt.action();};menu.Items.Add(m);
        }
        host.ContextMenu=menu;
        host.ContextMenuOpening+=(_,e)=>{if(Touch.Recent)e.Handled=true;};
    }
}
