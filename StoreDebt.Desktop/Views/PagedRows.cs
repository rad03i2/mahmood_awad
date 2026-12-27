using System.Windows.Threading;

namespace StoreDebt;
public partial class Shell
{
    // A fixed-size page keeps the number of controls bounded on every screen.
    sealed class PagedRows<TItem>
    {
        public const int Size=20;
        readonly StackPanel rows=new();
        readonly ScrollViewer scroll;
        readonly Button previous,next;
        readonly TextBlock label=T("",13,Muted,true,true);
        readonly StackPanel footer;
        readonly Func<TItem,FrameworkElement> make;
        readonly Action? before;
        readonly string empty;
        IReadOnlyList<TItem> items=[];
        int page;
        public FrameworkElement View {get;}
        public PagedRows(Func<TItem,FrameworkElement> make,string empty,Action? before=null)
        {
            this.make=make;this.empty=empty;this.before=before;
            scroll=Scroll(rows);scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            previous=Btn("السابق",()=>{if(page>0){page--;Paint();}},compact:true);
            next=Btn("التالي",()=>{if((page+1)*Size<items.Count){page++;Paint();}},compact:true);
            footer=Row(8,previous,label,next);
            footer.HorizontalAlignment=HorizontalAlignment.Center;
            footer.Margin=new Thickness(0,8,0,0);
            View=Down("* a",scroll,footer);
        }
        public void Reset(IReadOnlyList<TItem> result,bool reset=true)
        {
            items=result;
            page=reset?0:Math.Min(page,Math.Max(0,(items.Count-1)/Size));
            Paint(reset);
        }
        public void Repaint()=>Paint(false);
        void Paint(bool resetScroll=true)
        {
            double offset=scroll.VerticalOffset;
            before?.Invoke();rows.Children.Clear();
            foreach(var item in items.Skip(page*Size).Take(Size))rows.Children.Add(make(item));
            if(items.Count==0)rows.Children.Add(Pad(T(empty,15,Muted,false,true),0,20));
            int pages=Math.Max(1,(items.Count+Size-1)/Size);
            label.Text=$"{Num(page+1)} / {Num(pages)}";
            previous.IsEnabled=page>0;next.IsEnabled=page+1<pages;
            footer.Visibility=pages>1?Visibility.Visible:Visibility.Collapsed;
            scroll.ScrollToVerticalOffset(resetScroll?0:offset);
        }
    }
    static void Debounce(TextBox box,Action changed)
    {
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(220)};
        timer.Tick+=(_,_)=>{timer.Stop();changed();};
        box.TextChanged+=(_,_)=>{timer.Stop();timer.Start();};
        box.Unloaded+=(_,_)=>timer.Stop();
    }
}
