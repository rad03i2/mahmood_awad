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
        TextBlock Icon()=>Glyph(vm.Visible(key)?"\uED1A":"\uE7B3",17,Muted);
        b=Btn(Icon(),()=>{vm.Toggle(key);b!.Content=Icon();update();},Clear,Muted,true);
        b.Width=37;b.Padding=new Thickness(3);b.ToolTip="إظهار المبلغ أو إخفاؤه";return b;
    }
    FrameworkElement Amount(Secret key,long value,double size,string color)
    {
        var number=T(vm.Display(key,value),size,color,true);
        var fit=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=number,
            HorizontalAlignment=HorizontalAlignment.Left,Height=size+11};
        return Across("* 38",fit,Eye(key,()=>number.Text=vm.Display(key,value)));
    }
    FrameworkElement Metric(string label,string sub,string icon,string color,FrameworkElement value)=>
        Card(Across("* 44",Col(2,T(label,14,Muted),value,T(sub,12,Muted)),
            new Border{Child=Glyph(icon,19,color),CornerRadius=new(13),Background=Brush(color==Red?Blush:Mint),
                Height=41,Width=41,VerticalAlignment=VerticalAlignment.Top}),15);
    FrameworkElement Home()
    {
        var head=Header("إدارة حسابات الزبائن",Today,Row(12,Btn("تحديث",Refresh),Add()),false);
        var cards=Across("* 16 * 16 *",
            Metric("إجمالي الديون","إجمالي المطلوب من الزبائن","\uE8A1",Red,Amount(Secret.Total,vm.Debt,27,Red)),new Border(),
            Metric("تحصيلات اليوم","التسديدات المسجلة منذ بداية اليوم","\uE8C7",Green,Amount(Secret.TodayPaid,vm.Collected,27,Green)),new Border(),
            Metric("عدد الزبائن","الحسابات المسجلة في البرنامج","\uE716",Ink,new Border{Height=38,Child=T(Num(vm.People.Count),27,Ink,true)}));
        var account=new Border();
        var search=Input("بحث",vm.Search);
        var list=new StackPanel();
        var scroll=Scroll(list);
        void Fill(bool reset)
        {
            double offset=reset?0:scroll.VerticalOffset;
            list.Children.Clear();
            var matches=vm.Matches().ToList();
            if(matches.Count==0)list.Children.Add(Pad(T("لا توجد نتائج",15,Muted,false,true),5,20));
            Batch(list,matches,p=>{
                bool active=p.Id==vm.Selected;
                var badge=T(vm.Display(Secret.List,p.CurrentBalance),14,p.CurrentBalance>0?Red:Green,true,true);
                var layout=Across("48 * 104",Avatar(p,39),
                    Col(3,T(p.Name,15,Ink,true),string.IsNullOrEmpty(p.Phone)?null:T(p.Phone,13,Muted)),
                    Col(1,T("الدين الحالي",11.5,Muted,false,true),badge));
                var b=Btn(layout,()=>{
                    vm.Select(p.Id);Fill(false);ShowAccount();
                },active?Mint:White);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                b.BorderBrush=Brush(active?Green:Clear);b.BorderThickness=new(1);
                b.Margin=new Thickness(0,2,0,2);b.Height=72;b.Padding=new Thickness(9,6,9,6);
                CustomerMenu(b,p);return b;
            });
            scroll.ScrollToVerticalOffset(offset);
        }
        void ShowAccount()
        {
            if(vm.Person is Customer person)account.Child=Account(person,false);
            else
            {
                var empty=Col(14,Glyph("\uE8A5",44),T("ابدأ بإضافة أول زبون",21,Ink,true,true),
                    T("سجّل اسمه وأي دين سابق لتظهر حركاته هنا.",15,Muted,false,true),Add());
                empty.HorizontalAlignment=HorizontalAlignment.Center;empty.VerticalAlignment=VerticalAlignment.Center;
                account.Child=Card(empty);
            }
        }
        search.TextChanged+=(_,_)=>{vm.Search=search.Text;Fill(true);};
        Fill(true);ShowAccount();
        var directory=Card(Down("46 11 *",Across("* 42",search,Eye(Secret.List,()=>Fill(false))),new Border(),scroll),14);
        return Down("a 17 a 18 *",head,new Border(),cards,new Border(),Across("340 17 *",directory,new Border(),account));
    }

    static void Batch<TItem>(StackPanel list,IReadOnlyList<TItem> items,Func<TItem,FrameworkElement> create)
    {
        int index=0;
        void More()
        {
            int end=Math.Min(items.Count,index+80);
            while(index<end)list.Children.Add(create(items[index++]));
            if(index<items.Count)
            {
                Button? more=null;
                more=Btn("عرض المزيد",()=>{list.Children.Remove(more!);More();});
                list.Children.Add(more);
            }
        }
        More();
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
        var rows=new StackPanel();
        LoadHistory(rows,true);
        return Card(Down("a 16 50 17 a 10 *",top,new Border(),actions,new Border(),heading,new Border(),Scroll(rows)),19);
    }
    FrameworkElement DirectoryPage()
    {
        var search=Input("بحث...",vm.Search);
        var count=T("",15,Green,true);
        var list=new StackPanel();var scroll=Scroll(list);
        void Fill()
        {
            list.Children.Clear();
            var people=vm.Matches().OrderByDescending(x=>x.CurrentBalance).ToList();
            count.Text="إجمالي الزبائن  ·  "+Num(people.Count);
            Batch(list,people,p=>{
                var row=LineRow(Across("* 160 185 427",
                    Across("54 *",Avatar(p),Col(3,T(p.Name,16,Ink,true),string.IsNullOrEmpty(p.Address)?null:T(p.Address,12,Muted))),
                    T(p.Phone),T(vm.Display(Secret.List,p.CurrentBalance),16,p.CurrentBalance==0?Green:Red,true),
                    Row(7,Btn("الملف المالي والسجل  ←",()=>Navigate(Screen.File,p.Id),Green,White,true),
                    Btn("كشف حساب",()=>Statement(p),Mint,Green,true),Btn("تعديل",()=>CustomerForm(p),Soft,Ink,true),
                    Btn("حذف",()=>Delete(p),Blush,Red,true))),16,13);
                CustomerMenu(row,p);return row;
            });
            if(people.Count==0)list.Children.Add(Pad(T("لا يوجد زبائن مطابقون",16,Muted,false,true),0,25));
        }
        search.TextChanged+=(_,_)=>{vm.Search=search.Text;scroll.ScrollToTop();Fill();};Fill();
        var columns=Pad(Across("* 160 185 427",T("اسم الزبون"),T("رقم الهاتف"),
            Row(6,T("الدين الحالي"),Eye(Secret.List,Fill)),T("عرض السجل والإجراءات")),16,6);
        return Down("a 15 a 16 *",Header("دليل الزبائن","الحسابات مرتبة حسب الدين الحالي من الأعلى إلى الأقل",Add()),
            new Border(),Across("380 12 a * a",search,new Border(),Btn("تحديث",Refresh),new Border(),Card(count,10,Mint,10,false)),
            new Border(),Card(Down("a *",columns,scroll),5));
    }
    FrameworkElement Profile()
    {
        if(vm.Person is not Customer p)return DirectoryPage();
        using var db=ledger.Open();
        var query=vm.History(db);
        FrameworkElement Total(string label,string value,string color)=>Card(Across("* a",T(label,15,Muted),T(value,17,color,true)),13);
        var totals=Col(10,Total("إجمالي الديون المسجلة",Money(query.Where(x=>x.Type==Kind.Debt).Sum(x=>x.Amount)),Red),
            Total("إجمالي المبالغ المسددة",Money(query.Where(x=>x.Type==Kind.Payment).Sum(x=>x.Amount)),Green),
            Total("إجمالي عدد العمليات",Num(query.Count()),Ink));
        var h=Header("الملف المالي وسجل الحركات","تفاصيل ديون الزبون وتسديداته وتاريخ تعاملاته",
            Row(8,Btn("دليل الزبائن",()=>Navigate(Screen.Customers)),Btn("عرض السجل الكامل",()=>Navigate(Screen.History,p.Id)),Primary("كشف حساب واتساب",()=>Statement(p))));
        var list=new StackPanel();LoadHistory(list,false);
        return Down("a 16 a 16 *",h,new Border(),Across("6* 16 4*",Account(p,true),new Border(),totals),new Border(),
            Card(Down("a a *",Pad(Col(3,T("السجل الزمني لكافة العمليات",17,Ink,true),
            T("انقر بالزر الأيمن على الحركة لتعديلها أو حذفها",13,Muted)),12,8),Columns(false),Scroll(list)),8));
    }
}
