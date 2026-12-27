namespace StoreDebt;
public partial class Shell
{
    internal void VerifyViews()
    {
        if(!IsVisible||vm.People.Count!=0)throw new InvalidOperationException("Startup smoke test failed");
        Directory.CreateDirectory("verification");
        int[][] example=[
            [25000,12500,-10000],[50000,-20000,15750],[80000,-30000],
            [18500,4750,2000,-15500],[100000,-40000,7500],[34750,-14000],
            [12000,3500,-5500],[75750,-25750,11500],[45000,-20000,5750],[150000,-50000,18500,-18500]
        ];
        string[] goods=["مواد غذائية","مواد تنظيف","تجهيز أسبوعي","مشتريات منزلية","مواد تموينية",
            "أرز وزيت","خضار وفواكه","بضاعة المحل","طلبية خاصة","شحنة بضاعة تجارية"];
        for(int i=1;i<=10;i++)
        {
            long id=ledger.SaveCustomer(0,"مستخدم "+i,"07000000000","العنوان التجريبي "+i);
            int j=0;
            foreach(int n in example[i-1])
            {
                string note=n<0?"دفعة نقدية":j==0?goods[i-1]:i==1?"ألبان وأجبان":i==10?"أجور شحن ونقل":"مشتريات إضافية";
                ledger.Post(id,n>0?Kind.Debt:Kind.Payment,Math.Abs(n),note,when:DateTime.Today.AddDays(i-15).AddHours(15+j++));
            }
        }
        ledger.Archive.Sync();
        File.Copy(ledger.Archive.Latest,"verification/demo.sdbak",true);
        ledger.Post(2,Kind.Payment,10000,"تسديد دفعة");
        ledger.Post(2,Kind.Payment,6000,"تسديد دفعة");
        Refresh();Capture("home");
        var p=vm.Person!;
        if(vm.Debt!=407500 || vm.Collected!=16000 || p.CurrentBalance!=27500)
            throw new InvalidDataException("Dashboard totals");
        var update=Elements(root).OfType<Button>().Single(b=>b.Content as string=="تحديث البرنامج");
        var eye=Elements(root).OfType<Button>().First(b=>b.ToolTip as string=="إظهار المبلغ");
        if(eye.Content is not Viewbox)throw new InvalidOperationException("Vector eye icon missing");
        eye.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,eye));
        if(eye.ToolTip as string!="إخفاء المبلغ")throw new InvalidOperationException("Eye toggle failed");
        eye.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,eye));
        foreach(var key in Enum.GetValues<Secret>())vm.Toggle(key);
        Draw();Capture("visible");
        CustomerForm();Capture("create");CloseModal();
        Transaction(p,Kind.Debt);Capture("debt");
        var quick=ButtonByName("1,000");
        quick.Focus();
        Click("1,000");Click("1,000");root.UpdateLayout();
        var surface=(Border)quick.Template.FindName("bg",quick);
        var tint=(Border)quick.Template.FindName("tint",quick);
        if(surface.BorderThickness!=new Thickness(0) || tint.Background!=null || quick.FocusVisualStyle==null)
            throw new InvalidOperationException("Focus must not restyle the button after release.");
        Capture("after-click");
        if(!Elements(overlay).OfType<TextBox>().Any(t=>t.Text=="2,000"))
            throw new InvalidOperationException("Quick buttons should add");
        CloseModal();
        Transaction(p,Kind.Payment);Capture("payment");
        Click("50,000");
        if(ButtonByName("تأكيد تسجيل التسديد").IsEnabled)throw new InvalidOperationException("Overpayment");
        Click("✓  تسديد كامل المبلغ");
        if(!ButtonByName("تأكيد تسجيل التسديد").IsEnabled)throw new InvalidOperationException("Full payment");
        CloseModal();
        using(var db=ledger.Open())
        {
            Transaction(p,Kind.Debt,db.Transactions.OrderBy(x=>x.Id).First());
            Capture("edit");Click("حفظ التعديلات");root.UpdateLayout();Click("إلغاء");CloseModal();
        }
        Statement(p);Capture("statement");CloseModal();
        var receipt=Render(Paper(p));
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(receipt));using(var stream=File.Create("verification/receipt.png"))png.Save(stream);
        foreach(var screen in new[]{Screen.Customers,Screen.File,Screen.History,Screen.Settings})
        {
            Navigate(screen,screen==Screen.History?null:p.Id);Capture(screen.ToString());
        }
        About();Capture("about");CloseModal();
        SetFullscreen(true);
        if(!fullscreen || WindowStyle!=WindowStyle.None || WindowState!=WindowState.Maximized)
            throw new InvalidOperationException("Fullscreen failed");
        SetFullscreen(false);
        if(WindowStyle!=WindowStyle.SingleBorderWindow || WindowState!=WindowState.Normal)
            throw new InvalidOperationException("Window restore failed");
        static IEnumerable<DependencyObject> Elements(DependencyObject parent)
        {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
            {
                var child=VisualTreeHelper.GetChild(parent,i);
                yield return child;
                foreach(var x in Elements(child))yield return x;
            }
        }
        Button ButtonByName(string name)=>Elements(overlay).OfType<Button>().Single(b=>b.Content as string==name);
        void Click(string name)
        {
            var b=ButtonByName(name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
        }
        void Capture(string name)
        {
            root.UpdateLayout();
            var jpeg=new JpegBitmapEncoder{QualityLevel=96};jpeg.Frames.Add(BitmapFrame.Create(Render((Border)((Border)Content).Child,1.35)));
            using var file=File.Create("verification/"+name+".jpg");jpeg.Save(file);
        }
    }
}
