namespace StoreDebt;
public partial class Shell
{
    static Grid Buttons(Button ok,Action cancel)=>Across("* 12 *",ok,new Border(),Btn("إلغاء",cancel));
    void CustomerForm(Customer? p=null)
    {
        var name=Input("",p?.Name,100);
        var phone=Input("",p?.Phone,25);
        var address=Input("",p?.Address);
        var previous=Input("أدخل المبلغ السابق","",25);
        var submit=Primary("حفظ الزبون",()=>{
            if(!Parse(previous.Text,out long prior)){Notice("أدخل مبلغًا صحيحًا دون كسور أو إشارة.",true);return;}
            var n=name.Text;var ph=phone.Text;var where=address.Text;
            long id=0;
            Save(()=>id=ledger.SaveCustomer(p?.Id??0,n,ph,where,prior),()=>{
                if(p==null){UiSounds.Play(SoundEffect.CustomerAdded);vm.Go(Screen.Home,id);vm.Select(id);}
            });
        });
        void Validate()=>submit.IsEnabled=!string.IsNullOrWhiteSpace(name.Text) && Parse(previous.Text,out _);
        name.TextChanged+=(_,_)=>Validate();
        previous.TextChanged+=(_,_)=>Validate();
        Validate();
        Modal(Col(17,Col(4,T(p==null?"إضافة زبون جديد":"تعديل بيانات الزبون",22,Ink,true),
            T("الاسم مطلوب، وبقية البيانات يمكن تعديلها لاحقًا.",14,Muted)),
            Col(6,T("اسم الزبون *"),name),Col(6,T("رقم الهاتف"),phone),Col(6,T("العنوان"),address),
            p==null?Col(6,T("المبلغ السابق"),previous):null,Buttons(submit,CloseModal)),500,name);
    }
    void Delete(Customer p)
    {
        if(p.CurrentBalance!=0){Notice(Ledger.DebtBlock,true);return;}
        Ask("حذف الزبون  ·  "+p.Name,"هل أنت متأكد من حذف هذا الزبون؟ سيتم حذف جميع الحركات المرتبطة به.",
            "حذف الزبون",()=>Save(()=>ledger.DeleteCustomer(p.Id),()=>{
                if(vm.Page==Screen.File || vm.FilterId==p.Id)vm.Go(Screen.Customers);
            }));
    }
    void RemoveEntry(Entry entry)
    {
        int x=Random.Shared.Next(1,11),y=Random.Shared.Next(1,11);
        var math=T($"{x} + {y} = ?",26,Ink,true,true);math.FlowDirection=FlowDirection.LeftToRight;
        var answer=Input("اكتب الناتج","",3);answer.TextAlignment=TextAlignment.Center;
        Modal(Col(15,T("تأكيد حذف الحركة",22,Ink,true),P($"{entry.Customer.Name}  ·  {entry.Label}  ·  {Money(entry.Amount)}\nسيُعاد احتساب الدين تلقائيًا. أجب عن المسألة لتأكيد الحذف."),
            math,answer,Buttons(Btn("حذف الحركة",()=>{
                if(!Parse(answer.Text,out long n)||n!=x+y){CloseModal();Notice("الإجابة غير صحيحة. أُلغي الحذف.",true);return;}
                Save(()=>ledger.Remove(entry.Id));
            },Red,White),CloseModal)),440,answer);
    }
    void Transaction(Customer p,Kind kind,Entry? edit=null)
    {
        bool pay=kind==Kind.Payment;
        if(pay && p.CurrentBalance==0 && edit==null){Notice("لا يوجد دين مستحق على هذا الزبون.",true);return;}
        var amount=Input("أدخل المبلغ",edit!=null?Num(edit.Amount):"",26);
        amount.FontSize=23;amount.Height=56;amount.FontWeight=FontWeights.SemiBold;
        amount.TextAlignment=TextAlignment.Center;
        var details=Input(pay?"ملاحظة":"المشتريات والملاحظات (اختياري)...",edit?.Details,500);
        var notes=Input("ملاحظات الحركة",edit?.Notes,500);
        var when=new DatePicker{SelectedDate=edit?.CreatedAt.Date,Language=System.Windows.Markup.XmlLanguage.GetLanguage("en-GB"),
            FlowDirection=FlowDirection.LeftToRight,FontSize=16,VerticalContentAlignment=VerticalAlignment.Center};
        var type=new ComboBox{ItemsSource=new[]{"دين جديد","تسديد"},SelectedIndex=pay?1:0,FontSize=16,Height=43,VerticalContentAlignment=VerticalAlignment.Center};
        var preview=P("",Green,15,true);
        var box=Card(preview,10,"#FFF2D8",10,false);
        var grid=new UniformGrid{Columns=pay?5:4};
        foreach(int delta in pay?new[]{1000,5000,10000,25000,50000}:new[]{250,500,750,1000,2000,3000,4000,5000})
        {
            var b=Btn(Num(delta),()=>{
                if(Parse(amount.Text,out var n)&&n<=long.MaxValue-delta)
                {amount.Text=Num(n+delta);amount.CaretIndex=amount.Text.Length;}
            });
            b.Margin=new Thickness(3);grid.Children.Add(b);
        }
        var full=Primary("✓  تسديد كامل المبلغ",()=>amount.Text=Num(p.CurrentBalance));
        full.HorizontalAlignment=HorizontalAlignment.Right;full.MinHeight=36;
        ScrollViewer scroll=null!;
        var submit=Btn(edit!=null?"حفظ التعديلات":pay?"تأكيد تسجيل التسديد":"تأكيد تسجيل الدين",Submit,
            pay || edit!=null?Green:Red,White);
        var form=Col(14,Col(3,T(edit!=null?"تعديل الحركة":pay?"تسجيل تسديد جديد":"تسجيل دين جديد",22,Ink,true,true),
            T(p.Name,15,Muted,false,true)),edit!=null?Across("* 12 *",type,new Border(),when):pay?full:null,
            amount,edit==null?grid:null,box,details,edit==null?null:notes,Buttons(submit,CloseModal));
        void Update()
        {
            bool valid=Parse(amount.Text,out long n);
            bool over=edit==null && pay && n>p.CurrentBalance;
            submit.IsEnabled=valid && n>0 && !over;
            box.Visibility=amount.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
            preview.Foreground=Brush(!valid||over||n==0?Red:"#713B00");
            preview.Text=!valid||n==0?"أدخل مبلغًا صحيحًا أكبر من صفر.":over?
                $"المبلغ {Money(n)} يتجاوز الدين الحالي {Money(p.CurrentBalance)}":Money(n)+"  ·  "+Words(n);
        }
        scroll=Scroll(form); void Show()=>Modal(scroll,580,amount);
        void Submit()
        {
            if(!Parse(amount.Text,out long value)||value<=0)return;
            string d=details.Text.Trim(),n=notes.Text.Trim();
            if(edit!=null)
            {
                if(when.SelectedDate is not DateTime date){Notice("اختر تاريخًا صحيحًا",true);return;}
                var k=type.SelectedIndex==1?Kind.Payment:Kind.Debt;
                Ask("حفظ تعديل الحركة","هل أنت متأكد من حفظ التعديلات؟ سيُعاد احتساب دين الزبون تلقائيًا.",
                    "تأكيد الحفظ",()=>Save(()=>ledger.Edit(edit.Id,k,value,date+edit.CreatedAt.TimeOfDay,d,n)),Show,false);
                return;
            }
            long left=0;
            Save(()=>left=ledger.Post(p.Id,kind,value,d),()=>{
                try{voice.Notify(p.Name,kind,value,left);}
                catch(Exception e){BackupWorker.Log(ledger.Root,"voice",e);}
            });
        }
        amount.TextChanged+=(_,_)=>Update();Update();Show();
    }
}
