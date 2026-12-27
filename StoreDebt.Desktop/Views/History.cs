namespace StoreDebt;
public partial class Shell
{
    const string AllCols="130 100 210 125 155 *",FileCols="115 90 112 140 * * 142";
    static Border Columns(bool all)
    {
        var labels=all? new[]{"التاريخ","الوقت","اسم الزبون","نوع الحركة","المبلغ","التفاصيل"}
            : ["التاريخ","الوقت","نوع الحركة","المبلغ","التفاصيل","الملاحظات","الدين بعد الحركة"];
        var b=Pad(Across(all?AllCols:FileCols,labels.Select(x=>T(x,14,Muted,true)).ToArray()),12,12);
        b.Background=Brush(Soft);return b;
    }
    FrameworkElement HistoryPanel(bool mini,TextBlock? count=null,TextBox? search=null,DatePicker? date=null,Button? clear=null)
    {
        var list=new StackPanel();
        var scroll=Scroll(list);scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        var pageLabel=T("",13,Muted,true,true);
        var previousCursors=new Stack<HistoryCursor?>();
        HistoryCursor? cursor=null,next=null;
        CancellationTokenSource? request=null;
        bool loading=false;
        Button previous=null!,following=null!;
        previous=Btn("السابق",()=>{if(!loading&&previousCursors.Count>0){cursor=previousCursors.Pop();Start(false);}},compact:true);
        following=Btn("التالي",()=>{if(!loading&&next!=null){previousCursors.Push(cursor);cursor=next;Start(false);}},compact:true);
        var footer=Row(8,previous,pageLabel,following);
        footer.HorizontalAlignment=HorizontalAlignment.Center;footer.Margin=new Thickness(0,8,0,0);
        void Start(bool reset,int delay=0)
        {
            if(reset){previousCursors.Clear();cursor=null;next=null;if(count!=null)count.Text="جارٍ حساب الحركات…";}
            request?.Cancel();var source=new CancellationTokenSource();request=source;
            var filter=vm.CaptureHistory();var position=cursor;
            loading=true;previous.IsEnabled=following.IsEnabled=false;
            list.Children.Clear();list.Children.Add(Pad(T("جارٍ تحميل الحركات…",15,Muted,false,true),0,22));
            TrackView(Load());
            async Task Load()
            {
                try
                {
                    if(delay>0)await Task.Delay(delay,source.Token);
                    var result=await ReadView(()=>{
                        using var db=ledger.Open();
                        return HistoryQuery.Read(db,filter,position,reset&&count!=null);
                    },source.Token);
                    if(source.IsCancellationRequested||!ReferenceEquals(source,request))return;
                    list.Children.Clear();
                    foreach(var e in result.Rows)list.Children.Add(HistoryRow(e,mini,filter.All));
                    if(result.Rows.Count==0)list.Children.Add(Pad(T("لا توجد حركات",15,Muted,false,true),0,25));
                    if(count!=null&&result.Total is int total)count.Text="عدد الحركات  ·  "+Num(total);
                    next=result.Next;
                    pageLabel.Text="صفحة "+Num(previousCursors.Count+1);
                    scroll.ScrollToTop();
                }
                catch(OperationCanceledException){}
                catch(Exception ex)
                {
                    if(source.IsCancellationRequested||!ReferenceEquals(source,request))return;
                    BackupWorker.Log(ledger.Root,"history",ex);
                    next=null;list.Children.Clear();list.Children.Add(Pad(T("تعذّر تحميل الحركات. حاول مجددًا.",15,Red,false,true),0,22));
                    list.Children.Add(Btn("إعادة المحاولة",()=>Start(true)));
                    if(count!=null)count.Text="تعذّر حساب الحركات";
                }
                finally
                {
                    if(ReferenceEquals(source,request))
                    {
                        loading=false;request=null;
                        previous.IsEnabled=previousCursors.Count>0;following.IsEnabled=next!=null;
                    }
                    source.Dispose();
                }
            }
        }
        list.Loaded+=(_,_)=>Start(true);
        list.Unloaded+=(_,_)=>request?.Cancel();
        if(search!=null)
            search.TextChanged+=(_,_)=>{vm.ChangeQuery(search.Text);Start(true,250);};
        if(date!=null)
            date.SelectedDateChanged+=(_,_)=>{vm.Date=date.SelectedDate?.Date;Start(true,120);};
        if(clear!=null)clear.Click+=(_,_)=>Start(true,120);
        return Down("* a",scroll,footer);
    }
    FrameworkElement HistoryRow(Entry e,bool mini,bool all)
    {
        string color=e.Payment?Green:Red;
        var amount=T(e.Signed,16,color,true);
        string detail=string.IsNullOrWhiteSpace(e.Details)?e.Label:e.Details;
        Border row;
        if(mini)
        {
            var body=Across("* 155",Col(4,Row(9,T(e.Label,14,color,true),T(Stamp(e.CreatedAt),13,Muted)),T(detail,14)),
                Col(3,amount,T("الدين  "+Money(e.BalanceAfter),12,Muted)));
            row=Card(body,11,White,10,false);row.Margin=new Thickness(0,0,0,8);
        }
        else
        {
            var type=Card(T(e.Label,13,color,true,true),6,e.Payment?Mint:Blush,8,false);
            type.Width=80;type.HorizontalAlignment=HorizontalAlignment.Left;
            var d=T(Day(e.CreatedAt),14);var time=T(Clock(e.CreatedAt),14);
            row=LineRow(all?
                Across(AllCols,d,time,Across("43 *",Avatar(e.Customer,32),T(e.Customer.Name,15,Ink,true)),type,amount,
                    Col(3,T(detail),string.IsNullOrWhiteSpace(e.Notes)?null:T(e.Notes,12,Muted))):
                Across(FileCols,d,time,type,amount,T(detail,14),T(e.Notes,13,Muted),T(Money(e.BalanceAfter),14,Ink)),12,12);
        }
        row.ToolTip=(detail+"\n"+e.Notes).Trim();
        EntryMenu(row,e);return row;
    }
    FrameworkElement HistoryPage()
    {
        var count=T("",15,Green,true);
        var search=Input("بحث في الحركات أو اسم الزبون",vm.Query);
        var date=new DatePicker{SelectedDate=vm.Date,SelectedDateFormat=DatePickerFormat.Short,
            FontSize=16,VerticalContentAlignment=VerticalAlignment.Center,FlowDirection=FlowDirection.LeftToRight,
            Language=System.Windows.Markup.XmlLanguage.GetLanguage("en-GB")};
        date.Loaded+=(_,_)=>{
            if(date.Template?.FindName("PART_TextBox",date) is DatePickerTextBox box &&
                box.Template?.FindName("PART_Watermark",box) is ContentControl mark)mark.Content="اختر التاريخ";
        };
        var clear=Btn("مسح الفلتر",()=>{vm.ChangeQuery("");search.Clear();date.SelectedDate=null;});
        var history=HistoryPanel(false,count,search,date,clear);
        return Down("a 16 a 16 *",Header("سجل الحركات العام","الديون والتسديدات حسب التاريخ واسم الزبون",
            Row(12,vm.Person!=null?Btn("رجوع لملف الزبون",()=>Navigate(Screen.File,vm.Selected)):null,Card(count,12,Mint,10,false))),
            new Border(),Card(Across("* 14 210 14 a",search,new Border(),date,new Border(),clear),14),
            new Border(),Card(Down("a *",Columns(true),history),6));
    }
}
