namespace StoreDebt;

public partial class Shell
{
    readonly Ledger ledger;
    readonly MainViewModel vm;
    readonly BackupWorker worker;
    readonly Voice voice;
    readonly Grid root=new();
    readonly Grid overlay=new(){Background=Brush("#79071411"),Visibility=Visibility.Collapsed};
    readonly Border content=new();
    readonly Border nav=new();
    readonly Border toast=new(){Visibility=Visibility.Collapsed,CornerRadius=new(12),
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom,
        Padding=new Thickness(22,12,22,12),Margin=new Thickness(0,0,0,22),IsHitTestVisible=false};
    bool busy;
    bool fullscreen;
    int toastNo;
    Action? cancel;

    public Shell(Ledger ledger, BackupWorker worker,Voice voice,bool preview=false)
    {
        this.ledger=ledger;this.worker=worker;this.voice=voice;
        DataContext=vm=new(ledger);
        Title="دفتر ديون المحل  ·  StoreDebt Desktop";
        FlowDirection=FlowDirection.RightToLeft;
        FontFamily=new FontFamily("Segoe UI");
        FontSize=15;
        Language=System.Windows.Markup.XmlLanguage.GetLanguage("en-US");
        NumberSubstitution.SetSubstitution(this,NumberSubstitutionMethod.European);
        UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        Background=Brush("#F4F9F7");
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Width=1366;Height=768;MinWidth=850;MinHeight=520;
        if(!preview)SetFullscreen(true);
        root.Children.Add(Across("245 *",nav,content));
        root.Children.Add(overlay);root.Children.Add(toast);
        root.FlowDirection=FlowDirection.RightToLeft;
        Content=new Border{FlowDirection=FlowDirection.LeftToRight,Child=new Border{Background=Background,Child=root}};
        SizeChanged+=(_,_)=>{
            var factor=Math.Min(ActualWidth/1340,ActualHeight/728);
            factor=Math.Clamp(factor,.60,1.6);
            root.LayoutTransform=new ScaleTransform(factor,factor);
        };
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.F11 && !busy)
            {
                SetFullscreen(!fullscreen);nav.Child=Sidebar();e.Handled=true;return;
            }
            if(e.Key==Key.Escape && !busy)
            {
                if(overlay.IsVisible)(cancel??CloseModal)();
                else Navigate(Screen.Home);
                e.Handled=true;
            }
        };
        Closing+=(_,e)=>e.Cancel=busy;
        Touch.Enable(this);
        DateTime loaded=DateTime.Today;
        Activated+=(_,_)=>{
            if(DateTime.Today==loaded || busy || overlay.IsVisible)return;
            loaded=DateTime.Today;Refresh();
        };
        worker.Updated+=()=>{
            if(worker.HasError && !Dispatcher.HasShutdownStarted)
                Dispatcher.InvokeAsync(()=>Notice(worker.LocalStatus,true));
        };
        vm.Refresh();Draw();
    }
    void SetFullscreen(bool value)
    {
        fullscreen=value;
        WindowState=WindowState.Normal;
        WindowStyle=value?WindowStyle.None:WindowStyle.SingleBorderWindow;
        ResizeMode=value?ResizeMode.NoResize:ResizeMode.CanResize;
        WindowState=value?WindowState.Maximized:WindowState.Normal;
    }
    void Navigate(Screen page,long? id=null)
    {
        vm.Go(page,id);Draw();
    }
    void Refresh(){vm.Refresh(); Draw();}
    void Draw()
    {
        nav.Child=Sidebar();
        content.Child=Pad(vm.Page switch{
            Screen.Home=>Home(),Screen.Customers=>DirectoryPage(),Screen.File=>Profile(),
            Screen.History=>HistoryPage(),_=>Settings()
        },24,20);
    }
    void Notice(string text,bool error=false)
    {
        var current=++toastNo;
        toast.Background=Brush(error?"#B20D21":Green);
        toast.Child=P(text,White,15,true);toast.MaxWidth=760;
        toast.Visibility=Visibility.Visible;
        _=Hide();
        async Task Hide(){await Task.Delay(error?5800:2600);if(current==toastNo)toast.Visibility=Visibility.Collapsed;}
    }
    void Modal(FrameworkElement panel,double width=550,Control? focus=null,Action? close=null)
    {
        cancel=close;
        if(panel.Parent is Border previous)previous.Child=null;
        var box=Card(panel,26,White,20);
        box.Width=width;box.HorizontalAlignment=HorizontalAlignment.Center;
        box.VerticalAlignment=VerticalAlignment.Center;box.MaxHeight=655;
        overlay.Children.Clear();overlay.Children.Add(box);
        nav.IsEnabled=content.IsEnabled=false;
        overlay.Visibility=Visibility.Visible;
        KeyboardNavigation.SetTabNavigation(overlay,KeyboardNavigationMode.Cycle);
        Dispatcher.InvokeAsync(()=>{if(focus!=null)focus.Focus();else box.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));});
    }
    void CloseModal()
    {
        overlay.Children.Clear();cancel=null;
        nav.IsEnabled=content.IsEnabled=true;overlay.Visibility=Visibility.Collapsed;
    }
    void Ask(string title,string message,string ok,Action confirm,Action? back=null,bool danger=true)
    {
        var no=Btn("إلغاء",back??CloseModal);
        Modal(Col(22,T(title,21,Ink,true),P(message,Ink,16),Across("* 12 *",
            Btn(ok,confirm,danger?Red:Green,White),new Border(),no)),490,no,back);
    }
    async Task Run(Action work,Action done)
    {
        if(busy)return;
        busy=true;root.IsEnabled=false;
        try{await Task.Run(work);}
        catch(Exception e){Notice(e is ArgumentException or InvalidOperationException or InvalidDataException?
            e.Message:"تعذّر إكمال العملية. افحص مساحة التخزين وصلاحيات المجلد.",true);return;}
        finally{root.IsEnabled=true;busy=false;}
        done();
    }
    void Save(Action work,Action? done=null)=>_=Run(work,()=>{
        CloseModal();vm.Refresh();done?.Invoke();Draw();Notice("تم الحفظ بنجاح");
    });
    FrameworkElement Sidebar()
    {
        FrameworkElement Link(Screen page,string glyph,string name)
        {
            bool active=page==vm.Page || page==Screen.Customers && vm.Page==Screen.File;
            var b=Btn(Row(16,Glyph(glyph,19,active?"#63FDC2":"#D8F8EA"),T(name,17,White,active)),
                ()=>Navigate(page),Clear,White);
            b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.Height=54;b.Padding=new Thickness(17,5,17,5);return b;
        }
        var brand=Btn(Row(10,Pic("shop",49),Col(2,T("دفتر ديون المحل",19,White,true),
            T("إدارة الديون وحسابات الزبائن",11.8,"#E3FFF4"))),About,Clear,White);
        brand.Padding=new Thickness(0);brand.Height=78;brand.ToolTip="حول البرنامج";
        var add=Btn(Row(13,Glyph("\uE710",17,White),T("زبون جديد",16,White,true)),()=>CustomerForm(),"#00764E",White);
        var website=Btn("rdwan.dev",()=>Launch("https://rdwan.dev"),Clear,"#93FFCF",true);
        website.MinHeight=24;website.Padding=new Thickness(4);website.FontSize=12;
        var info=Card(Col(3,T("الإصدار "+Fmt.Version,12,White,true,true),
            T("إدارة ديون وحسابات الزبائن",12,"#DCF7EB",false,true),
            T("رضوان عبدالهادي",12,White,false,true),website,
            Row(5,Btn(fullscreen?"نافذة (F11)":"ملء الشاشة (F11)",()=>{SetFullscreen(!fullscreen);nav.Child=Sidebar();},Clear,White,true),
                Btn("خروج",Close,Clear,White,true))),11,"#003325",14,false);
        var block=Pad(Down("a 34 a * a",Col(14,brand,new Border{Height=1,Background=Brush("#217154")}),new Border(),
            Col(6,Link(Screen.Home,"\uE80F","الرئيسية"),Link(Screen.Customers,"\uE716","الزبائن"),
            Link(Screen.History,"\uE81C","سجل الحركات"),Link(Screen.Settings,"\uE713","الإعدادات"),
            new Border{Height=12},add),new Border(),info),17,17);
        block.Background=new LinearGradientBrush(Brush("#005538").Color,Brush("#003120").Color,85);
        return block;
    }
    void Launch(string path)
    {
        try{Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
        catch(Exception){Notice("تعذّر فتح الرابط أو المجلد على هذا الجهاز.",true);}
    }
    void About()
    {
        FrameworkElement Pair(string key,string value)=>Across("145 *",T(key,15,Muted),T(value,15,Ink,true));
        Modal(Col(22,Pic("logo",240),Card(Col(13,Pair("اسم البرنامج","دفتر ديون المحل"),
            Pair("الوصف","برنامج لإدارة ديون وحسابات الزبائن"),
            Pair("رقم الإصدار",Fmt.Version),Pair("التطوير والتصميم","رضوان عبدالهادي"),
            Pair("نظام التشغيل","Windows 10 / Windows 11"),Pair("قاعدة البيانات","SQLite محلية تعمل دون إنترنت")),18,Soft),
            T("© 2026 رضوان عبدالهادي  ·  جميع الحقوق محفوظة",14,Muted,false,true),Primary("إغلاق",CloseModal)),580);
    }
}
