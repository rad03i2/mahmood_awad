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
    void LoadHistory(StackPanel list,bool mini,TextBlock? count=null)
    {
        list.Children.Clear();
        using var db=ledger.Open();
        var total=vm.History(db).Count();
        if(count!=null)count.Text="عدد الحركات  ·  "+Num(total);
        if(total==0)list.Children.Add(Pad(T("لا توجد حركات",15,Muted,false,true),0,25));
        void Page(int skip)
        {
            using var read=ledger.Open();
            var rows=vm.History(read).OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id)
                .Skip(skip).Take(70).ToList();
            foreach(var e in rows)
            {
                string color=e.Payment?Green:Red;
                var amount=T(e.Signed,16,color,true);
                string detail=string.IsNullOrWhiteSpace(e.Details)?e.Label:e.Details;
                var type=Card(T(e.Label,13,color,true,true),6,e.Payment?Mint:Blush,8,false);
                type.Width=80;type.HorizontalAlignment=HorizontalAlignment.Left;
                var label=Col(3,T(detail),string.IsNullOrWhiteSpace(e.Notes)?null:T(e.Notes,12,Muted));
                var after=T(Money(e.BalanceAfter),14,Ink);
                Border row;
                if(mini)
                {
                    var body=Across("* 155",Col(4,Row(9,T(e.Label,14,color,true),T(Stamp(e.CreatedAt),13,Muted)),T(detail,14)),
                        Col(3,amount,T("الدين  "+Money(e.BalanceAfter),12,Muted)));
                    row=Card(body,11,White,10,false);row.Margin=new Thickness(0,0,0,8);
                }
                else
                {
                    var d=T(Day(e.CreatedAt),14);var time=T(Clock(e.CreatedAt),14);
                    row=LineRow(vm.Page==Screen.History?
                        Across(AllCols,d,time,Across("43 *",Avatar(e.Customer,32),T(e.Customer.Name,15,Ink,true)),type,amount,label):
                        Across(FileCols,d,time,type,amount,T(detail,14),T(e.Notes,13,Muted),after),12,12);
                }
                row.ToolTip=(detail+"\n"+e.Notes).Trim();
                EntryMenu(row,e);list.Children.Add(row);
            }
            if(skip+rows.Count<total)
            {
                Button? more=null;
                more=Btn("عرض المزيد",()=>{list.Children.Remove(more!);Page(skip+rows.Count);});
                list.Children.Add(more);
            }
        }
        Page(0);
    }
    FrameworkElement HistoryPage()
    {
        var list=new StackPanel();var scroll=Scroll(list);
        var count=T("",15,Green,true);
        var search=Input("بحث في الحركات أو اسم الزبون",vm.Query);
        var date=new DatePicker{SelectedDate=vm.Date,SelectedDateFormat=DatePickerFormat.Short,
            FontSize=16,VerticalContentAlignment=VerticalAlignment.Center,FlowDirection=FlowDirection.LeftToRight,
            Language=System.Windows.Markup.XmlLanguage.GetLanguage("en-GB")};
        date.Loaded+=(_,_)=>{
            if(date.Template?.FindName("PART_TextBox",date) is DatePickerTextBox box &&
                box.Template?.FindName("PART_Watermark",box) is ContentControl mark)mark.Content="اختر التاريخ";
        };
        void Reload(){LoadHistory(list,false,count);scroll.ScrollToTop();}
        search.TextChanged+=(_,_)=>{vm.ChangeQuery(search.Text);Reload();};
        date.SelectedDateChanged+=(_,_)=>{vm.Date=date.SelectedDate?.Date;Reload();};
        var clear=Btn("مسح الفلتر",()=>{vm.ChangeQuery("");search.Clear();date.SelectedDate=null;Reload();});
        Reload();
        return Down("a 16 a 16 *",Header("سجل الحركات العام","الديون والتسديدات حسب التاريخ واسم الزبون",
            Row(12,vm.Person!=null?Btn("رجوع لملف الزبون",()=>Navigate(Screen.File,vm.Selected)):null,Card(count,12,Mint,10,false))),
            new Border(),Card(Across("* 14 210 14 a 14 a",search,new Border(),date,new Border(),clear,new Border(),Primary("تحديث",Refresh)),14),
            new Border(),Card(Down("a *",Columns(true),scroll),6));
    }
}
