namespace StoreDebt;

internal static class Touch
{
    static long last;
    public static bool Recent => Environment.TickCount64-last < 650;
    public static void Enable(Window window)
    {
        Stylus.SetIsPressAndHoldEnabled(window,false);
        Stylus.SetIsFlicksEnabled(window,false);
        window.ManipulationBoundaryFeedback+=(_,e)=>e.Handled=true;
        Point start=default;
        bool moved=false;
        Button? target=null;
        long time=0;
        static Button? FindButton(DependencyObject? d)
        {
            while(d is Visual && d is not Button)d=VisualTreeHelper.GetParent(d);
            return d as Button;
        }
        window.PreviewTouchDown+=(_,e)=>{
            time=last=Environment.TickCount64;start=e.GetTouchPoint(window).Position;
            target=FindButton(e.OriginalSource as DependencyObject);
            moved=false;
        };
        window.PreviewTouchMove+=(_,e)=>{
            last=Environment.TickCount64;
            moved|=(e.GetTouchPoint(window).Position-start).Length>12;
        };
        window.AddHandler(UIElement.PreviewTouchUpEvent,new EventHandler<TouchEventArgs>((_,e)=>{
            last=Environment.TickCount64;
            var button=target;target=null;
            var p=e.GetTouchPoint(window).Position;
            if(moved || (p-start).Length>12 || last-time>520 || button==null || !button.IsEnabled)return;
            if(FindButton(window.InputHitTest(p) as DependencyObject)!=button)return;
            // Keep vertical panning native. Deliver exactly one tap on release.
            window.Dispatcher.InvokeAsync(()=>{
                if(button.IsVisible && button.IsEnabled)
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
            });
        }),true);
        window.PreviewMouseDown+=(_,e)=>{
            if(Recent && e.StylusDevice!=null && FindButton(e.OriginalSource as DependencyObject)!=null)
                e.Handled=true;
        };
    }
}
