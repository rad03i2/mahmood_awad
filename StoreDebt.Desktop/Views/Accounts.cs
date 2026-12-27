namespace StoreDebt;
public partial class Shell
{
    Button Add()=>Primary("＋  زبون جديد",()=>CustomerForm());
    Button Back()=>Btn("رجوع للرئيسية  ←",()=>Navigate(Screen.Home),Mint,Green,true);
    FrameworkElement Header(string title,string sub,FrameworkElement actions,bool back=true)=>
        Across("* a",Col(4,Row(16,T(title,23,Ink,true),back?Back():null),T(sub,14,Muted)),actions);
    Button Eye(Secret key,Action update)
    {
        Button? b=null;
        void UpdateIcon()
        {
            bool visible=vm.Visible(key);
            b!.Content=EyeIcon(visible);
            var label=visible?"إخفاء المبلغ":"إظهار المبلغ";
            b.ToolTip=label;
            System.Windows.Automation.AutomationProperties.SetName(b,label);
        }
        void Changed(){UpdateIcon();update();}
        b=Btn("",()=>{
            if(key==Secret.Total&&!vm.Visible(key)){TotalDebtPinDialog(Changed);return;}
            vm.Toggle(key);Changed();
        },Clear,Muted,true);
        b.Tag=key;
        b.Width=37;b.Padding=new Thickness(3);UpdateIcon();return b;
    }
    FrameworkElement Amount(Secret key,long value,double size,string color)
    {
        var number=T(vm.Display(key,value),size,color,true);
        var fit=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=number,
            HorizontalAlignment=HorizontalAlignment.Left,Height=size+11};
        return Across("* 38",fit,Eye(key,()=>number.Text=vm.Display(key,value)));
    }
    static FrameworkElement EyeIcon(bool visible)
    {
        // Draw in device-independent units so outlines remain sharp on high-DPI displays.
        var outline=visible
            ?"M 2,12 C 5,6 8.5,4.5 12,4.5 C 15.5,4.5 19,6 22,12 C 19,18 15.5,19.5 12,19.5 C 8.5,19.5 5,18 2,12 Z M 15,12 A 3,3 0 1 1 9,12 A 3,3 0 1 1 15,12 Z"
            :"M 2,12 C 3.3,9.4 5,7.4 7,6.1 M 10,4.7 C 14.6,3.8 19,6.4 22,12 C 21,14.1 19.7,15.7 18.2,17 M 15,19.1 C 9.7,20.7 5.1,17.6 2,12 M 10,10 A 3,3 0 0 0 14,14 M 3,3 L 21,21";
        return new Viewbox{Width=23,Height=23,FlowDirection=FlowDirection.LeftToRight,
            Child=new System.Windows.Shapes.Path{Data=Geometry.Parse(outline),Stroke=Brush(Muted),
                StrokeThickness=1.9,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                StrokeLineJoin=PenLineJoin.Round,Stretch=Stretch.None}};
    }
    FrameworkElement Metric(string label,string sub,FrameworkElement value)=>
        Card(Col(2,T(label,14,Ink,true),value,T(sub,12,Muted)),15);
    FrameworkElement Home()
    {
        var head=Header("إدارة حسابات الزبائن",Today,Row(9,Btn("تحديث البرنامج",CheckForUpdates),Add()),false);
        var cards=Across("* 16 * 16 *",
            Metric("إجمالي الديون","إجمالي المطلوب من الزبائن",Amount(Secret.Total,vm.Debt,27,Red)),new Border(),
            Metric("تحصيلات اليوم","التسديدات المسجلة منذ بداية اليوم",Amount(Secret.TodayPaid,vm.Collected,27,Green)),new Border(),
            Metric("عدد الزبائن","الحسابات المسجلة في البرنامج",new Border{Height=38,Child=T(Num(vm.People.Count),27,Ink,true)}));
        var account=new Border();
        var search=Input("بحث",vm.Search);
        PagedRows<Customer> list=null!;
        list=new PagedRows<Customer>(p=>{
            var badge=T(vm.Display(Secret.List,p.CurrentBalance),14,p.CurrentBalance>0?Red:Green,true,true);
            var avatar=new Border{Child=Avatar(p,39,p.Id==vm.Selected)};
            var layout=Across("48 * 104",avatar,
                Col(3,T(p.Name,15,Ink,true),string.IsNullOrEmpty(p.Phone)?null:T(p.Phone,13,Muted)),
                Col(1,T("الدين الحالي",12,Muted,false,true),badge));
            var b=Btn(layout,()=>{
                long old=vm.Selected;
                if(old==p.Id)return;
                vm.Select(p.Id);
                list.VisitRealized((person,row)=>{
                    if((person.Id==old||person.Id==p.Id)&&row is Button {Tag:Border host})
                        host.Child=Avatar(person,39,person.Id==p.Id);
                });
                ShowAccount();
            },White);
            b.Tag=avatar;
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.BorderThickness=new(0);
            b.Margin=new Thickness(0,2,0,2);b.Height=72;b.Padding=new Thickness(10,7,10,7);
            CustomerMenu(b,p);return b;
        },"لا توجد نتائج");
        void Fill(){list.Reset(vm.Matches().ToList());}
        void ShowAccount()
        {
            if(vm.Person is Customer person)account.Child=Account(person,false);
            else
            {
                var empty=Col(14,Glyph("\\uE8A5",44),T("ابدأ بإضافة أول زبون",21,Ink,true,true),
                    T("سجّل اسمه وأي دين سابق لتظهر حركاته هنا.",15,Muted,false,true),Add());
                empty.HorizontalAlignment=HorizontalAlignment.Center;empty.VerticalAlignment=VerticalAlignment.Center;
                account.Child=Card(empty);
            }
        }
        Debounce(search,()=>{vm.Search=search.Text;Fill();});
        Fill();ShowAccount();
        var directory=Card(Down("46 11 *",Across("* 42",search,Eye(Secret.List,list.Repaint)),new Border(),list.View),14);
        return Down("a 17 a 18 *",head,new Border(),cards,new Border(),Across("340 17 *",directory,new Border(),account));
    }

    void CustomerMenu(FrameworkElement item,Customer p)=>Menu(item,
        ("تعديل بيانات الزبون",()=>CustomerForm(p)),("كشف حساب",()=>Statement(p)),("حذف الزبون",()=>Delete(p)));
    void EntryMenu(FrameworkElement item,Entry e)=>Menu(item,
        ("تعديل الحركة",()=>Transaction(e.Customer,e.Type,e)),("حذف الحركة",()=>RemoveEntry(e)));

    FrameworkElement Account(Customer p,bool detail)
    {
        var name=Col(3,T(p.Name,21,Ink,true),p.Phone==""?null:T(p.Phone,15,Muted),
            string.IsNullOrWhiteSpace(p.Address)?null:T(p.Address,14,Muted));
        var box=Card(Col(0,T("الدين الحالي",13,p.CurrentBalance>0?Red:Green,true),
            Amount(Secret.Person,p.CurrentBalance,23,p.CurrentBalance>0?Red:Green)),11,p.CurrentBalance>0?Blush:Mint,13,false);
        var top=Across("* 200",Across(detail?"64 *":"0 *",detail?Avatar(p,54):new Border(),name),box);
        var actions=Across(detail?"* 9 * 9 * 9 74":"* 12 * 12 *",
            Btn("＋  إضافة دين",()=>Transaction(p,Kind.Debt),Blush,Red),new Border(),
            Primary("تسجيل تسديد",()=>Transaction(p,Kind.Payment)),new Border(),
            detail?Btn("تعديل الزبون",()=>CustomerForm(p)):Btn("كشف حساب",()=>Statement(p)),
            new Border(),Btn("حذف",()=>Delete(p),Blush,Red,true));
        if(detail)return Card(Col(19,top,actions));
        var heading=Across("* a",Col(2,T("سجل الحساب",17,Ink,true),T("انقر بالزر الأيمن على الحركة لتعديلها أو حذفها",12,Muted)),
            Btn("عرض السجل الكامل  ←",()=>Navigate(Screen.History,p.Id),Mint,Green,true));
        return Card(Down("a 16 50 17 a 10 *",top,new Border(),actions,new Border(),heading,new Border(),HistoryPanel(true)),19);
    }
    FrameworkElement DirectoryPage()
    {
        var search=Input("بحث...",vm.Search);
        var count=T("",15,Green,true);
        var list=new PagedRows<Customer>(p=>{
            var row=LineRow(Across("* 160 185 427",
                Across("54 *",Avatar(p),Col(3,T(p.Name,16,Ink,true),string.IsNullOrEmpty(p.Address)?null:T(p.Address,12,Muted))),
                T(p.Phone),T(vm.Display(Secret.List,p.CurrentBalance),16,p.CurrentBalance==0?Green:Red,true),
                Row(7,Btn("الملف المالي والسجل  ←",()=>Navigate(Screen.File,p.Id),Green,White,true),
                Btn("كشف حساب",()=>Statement(p),Mint,Green,true),Btn("تعديل",()=>CustomerForm(p),Soft,Ink,true),
                Btn("حذف",()=>Delete(p),Blush,Red,true))),16,13);
            CustomerMenu(row,p);return row;
        },"لا يوجد زبائن مطابقون");
        var ordered=vm.People.OrderByDescending(x=>x.CurrentBalance).ToList();
        void Fill()
        {
            var term=vm.Search.Trim();
            var people=term.Length==0?ordered:vm.Matches().OrderByDescending(x=>x.CurrentBalance).ToList();
            count.Text="إجمالي الزبائن  ·  "+Num(people.Count);
            list.Reset(people);
        }
        Debounce(search,()=>{vm.Search=search.Text;Fill();});Fill();
        var columns=Pad(Across("* 160 185 427",T("اسم الزبون"),T("رقم الهاتف"),
            Row(6,T("الدين الحالي"),Eye(Secret.List,list.Repaint)),T("عرض السجل والإجراءات")),16,6);
        return Down("a 15 a 16 *",Header("دليل الزبائن","الحسابات مرتبة حسب الدين الحالي من الأعلى إلى الأقل",Add()),
            new Border(),Across("380 * a",search,new Border(),Card(count,10,Mint,10,false)),
            new Border(),Card(Down("a *",columns,list.View),5));
    }
    FrameworkElement Profile()
    {
        if(vm.Person is not Customer p)return DirectoryPage();
        var debt=T("…",17,Red,true);var paid=T("…",17,Green,true);var count=T("…",17,Ink,true);
        FrameworkElement Total(string label,TextBlock value)=>Card(Across("* a",T(label,15,Muted),value),13);
        var totals=Col(10,Total("إجمالي الديون المسجلة",debt),
            Total("إجمالي المبالغ المسددة",paid),Total("إجمالي عدد العمليات",count));
        CancellationTokenSource? totalsRequest=null;
        async Task ReadTotals(CancellationTokenSource source)
        {
            try
            {
                var result=await ReadView(()=>{using var db=ledger.Open();return HistoryQuery.Totals(db,p.Id);},source.Token);
                if(source.IsCancellationRequested)return;
                debt.Text=Money(result.Debts);paid.Text=Money(result.Payments);count.Text=Num(result.Count);
            }
            catch(OperationCanceledException){}
            catch(Exception ex){BackupWorker.Log(ledger.Root,"totals",ex);if(totals.IsLoaded&&!source.IsCancellationRequested)Notice("تعذّر تحميل إجماليات الحساب.",true);}
            finally{if(ReferenceEquals(totalsRequest,source))totalsRequest=null;source.Dispose();}
        }
        totals.Loaded+=(_,_)=>{totalsRequest?.Cancel();totalsRequest=new CancellationTokenSource();TrackView(ReadTotals(totalsRequest));};
        totals.Unloaded+=(_,_)=>totalsRequest?.Cancel();
        var h=Header("الملف المالي وسجل الحركات","تفاصيل ديون الزبون وتسديداته وتاريخ تعاملاته",
            Row(8,Btn("دليل الزبائن",()=>Navigate(Screen.Customers)),Btn("عرض السجل الكامل",()=>Navigate(Screen.History,p.Id)),Primary("كشف حساب واتساب",()=>Statement(p))));
        var history=HistoryPanel(false);
        return Down("a 16 a 16 *",h,new Border(),Across("6* 16 4*",Account(p,true),new Border(),totals),new Border(),
            Card(Down("a a *",Pad(Col(3,T("السجل الزمني لكافة العمليات",17,Ink,true),
            T("انقر بالزر الأيمن على الحركة لتعديلها أو حذفها",13,Muted)),12,8),Columns(false),history),8));
    }
}
