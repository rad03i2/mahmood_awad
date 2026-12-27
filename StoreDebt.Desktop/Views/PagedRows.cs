using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace StoreDebt;
public partial class Shell
{
    // Data is appended only on demand. The virtualizing panel creates controls only
    // for the viewport and its small cache, even after many "More" clicks.
    sealed class MoreRows<TItem> : ItemsControl where TItem:class
    {
        readonly ObservableCollection<object> entries=new();
        readonly object tail=new(),emptyItem=new();
        readonly Func<TItem,FrameworkElement> make;
        readonly string empty;
        readonly Action more;
        string tailText="المزيد";
        bool tailEnabled=true;
        int revision;
        public int RowCount {get;private set;}
        public bool HasMore=>entries.Count>0&&ReferenceEquals(entries[^1],tail);
        public ScrollViewer? Scroller=>Template?.FindName("ListScroll",this) as ScrollViewer;
        public MoreRows(Func<TItem,FrameworkElement> make,string empty,Action more)
        {
            this.make=make;this.empty=empty;this.more=more;
            ItemsSource=entries;
            Focusable=false;
            var panel=new FrameworkElementFactory(typeof(VirtualizingStackPanel));
            ItemsPanel=new ItemsPanelTemplate(panel);
            VirtualizingPanel.SetIsVirtualizing(this,true);
            VirtualizingPanel.SetVirtualizationMode(this,VirtualizationMode.Recycling);
            // Logical scrolling gives a stable row anchor even when the row heights vary.
            VirtualizingPanel.SetScrollUnit(this,ScrollUnit.Item);
            VirtualizingPanel.SetCacheLength(this,new VirtualizationCacheLength(.5));
            VirtualizingPanel.SetCacheLengthUnit(this,VirtualizationCacheLengthUnit.Page);
            ScrollViewer.SetCanContentScroll(this,true);
            ScrollViewer.SetVerticalScrollBarVisibility(this,ScrollBarVisibility.Hidden);
            var scroll=new FrameworkElementFactory(typeof(ScrollViewer),"ListScroll");
            scroll.SetValue(ScrollViewer.CanContentScrollProperty,true);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Hidden);
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);
            scroll.SetValue(ScrollViewer.PanningModeProperty,PanningMode.VerticalOnly);
            scroll.SetValue(ScrollViewer.PanningDecelerationProperty,.002);
            scroll.SetValue(UIElement.FocusableProperty,false);
            scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            Template=new ControlTemplate(typeof(ItemsControl)){VisualTree=scroll};
        }
        protected override bool IsItemItsOwnContainerOverride(object item)=>false;
        protected override DependencyObject GetContainerForItemOverride()=>new ContentPresenter();
        protected override void PrepareContainerForItemOverride(DependencyObject element,object item)
        {
            base.PrepareContainerForItemOverride(element,item);
            ((ContentPresenter)element).Content=Build(item);
        }
        protected override void ClearContainerForItemOverride(DependencyObject element,object item)
        {
            base.ClearContainerForItemOverride(element,item);
            ((ContentPresenter)element).ClearValue(ContentPresenter.ContentProperty);
        }
        FrameworkElement Build(object item)
        {
            if(ReferenceEquals(item,emptyItem))return Pad(T(empty,15,Muted,false,true),0,20);
            if(ReferenceEquals(item,tail))
            {
                var button=Btn(tailText,more,compact:true);
                button.HorizontalAlignment=HorizontalAlignment.Center;
                button.Margin=new Thickness(0,9,0,9);
                button.MinWidth=115;
                button.IsEnabled=tailEnabled;
                return button;
            }
            return make((TItem)item);
        }
        public void Reset(IReadOnlyList<TItem> rows,bool hasMore,string label="المزيد",bool enabled=true)
        {
            revision++;entries.Clear();RowCount=0;tailText=label;tailEnabled=enabled;
            foreach(var item in rows){entries.Add(item);RowCount++;}
            if(hasMore)entries.Add(tail);
            else if(RowCount==0)entries.Add(emptyItem);
            Scroller?.ScrollToTop();
        }
        public void Append(IReadOnlyList<TItem> rows,bool hasMore)
        {
            int stamp=++revision;
            double offset=Scroller?.VerticalOffset??0;
            if(entries.Count>0&&(ReferenceEquals(entries[^1],tail)||ReferenceEquals(entries[^1],emptyItem)))entries.RemoveAt(entries.Count-1);
            foreach(var item in rows){entries.Add(item);RowCount++;}
            tailText="المزيد";tailEnabled=true;
            if(hasMore)entries.Add(tail);
            else if(RowCount==0)entries.Add(emptyItem);
            // Hold the previous position; the next batch is directly below it.
            Scroller?.ScrollToVerticalOffset(offset);
            Dispatcher.InvokeAsync(()=>{if(stamp==revision)Scroller?.ScrollToVerticalOffset(offset);},DispatcherPriority.Loaded);
        }
        public void SetTail(string label,bool enabled)
        {
            tailText=label;tailEnabled=enabled;
            if(ItemContainerGenerator.ContainerFromItem(tail) is ContentPresenter host&&host.Content is Button b)
            {b.Content=label;b.IsEnabled=enabled;}
        }
        IEnumerable<ContentPresenter> Hosts()
        {
            // Only realized containers (including the virtualizing panel's cache).
            var presenter=FindPanel(this);
            if(presenter==null)yield break;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(presenter);i++)
                if(VisualTreeHelper.GetChild(presenter,i) is ContentPresenter host)yield return host;
            static VirtualizingStackPanel? FindPanel(DependencyObject parent)
            {
                if(parent is VirtualizingStackPanel p)return p;
                for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
                    if(FindPanel(VisualTreeHelper.GetChild(parent,i)) is VirtualizingStackPanel found)return found;
                return null;
            }
        }
        public void Repaint()
        {
            foreach(var host in Hosts().ToArray())
                if(ItemContainerGenerator.ItemFromContainer(host) is TItem item)host.Content=make(item);
        }
        public void VisitRealized(Action<TItem,FrameworkElement> visit)
        {
            foreach(var host in Hosts())
                if(ItemContainerGenerator.ItemFromContainer(host) is TItem item&&host.Content is FrameworkElement row)visit(item,row);
        }
    }
    sealed class PagedRows<TItem> where TItem:class
    {
        public const int Size=20;
        readonly MoreRows<TItem> rows;
        IReadOnlyList<TItem> items=[];
        int loaded;
        public FrameworkElement View=>rows;
        public PagedRows(Func<TItem,FrameworkElement> make,string empty)=>rows=new(make,empty,LoadMore);
        public void Reset(IReadOnlyList<TItem> result)
        {
            items=result;loaded=Math.Min(Size,items.Count);
            rows.Reset(items.Take(loaded).ToList(),loaded<items.Count);
        }
        void LoadMore()
        {
            if(loaded>=items.Count)return;
            var batch=items.Skip(loaded).Take(Size).ToList();
            loaded+=batch.Count;rows.Append(batch,loaded<items.Count);
        }
        public void Repaint()=>rows.Repaint();
        public void VisitRealized(Action<TItem,FrameworkElement> visit)=>rows.VisitRealized(visit);
    }
    static void Debounce(TextBox box,Action changed)
    {
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(220)};
        timer.Tick+=(_,_)=>{timer.Stop();changed();};
        box.TextChanged+=(_,_)=>{timer.Stop();timer.Start();};
        box.Unloaded+=(_,_)=>timer.Stop();
    }
}
