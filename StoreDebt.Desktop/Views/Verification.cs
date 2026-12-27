namespace StoreDebt;
public partial class Shell
{
    internal async Task VerifyViews()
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
        await RefreshAsync();await Capture("home");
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
        Draw();await Capture("visible");
        CustomerForm();await Capture("create");CloseModal();
        Transaction(p,Kind.Debt);await Capture("debt");
        var quick=ButtonByName("1,000");
        quick.Focus();
        Click("1,000");Click("1,000");root.UpdateLayout();
        var surface=(Border)quick.Template.FindName("bg",quick);
        var tint=(Border)quick.Template.FindName("tint",quick);
        if(surface.BorderThickness!=new Thickness(0) || tint.Background!=null || quick.FocusVisualStyle==null)
            throw new InvalidOperationException("Focus must not restyle the button after release.");
        await Capture("after-click");
        if(!Elements(overlay).OfType<TextBox>().Any(t=>t.Text=="2,000"))
            throw new InvalidOperationException("Quick buttons should add");
        CloseModal();
        Transaction(p,Kind.Payment);await Capture("payment");
        Click("50,000");
        if(ButtonByName("تأكيد تسجيل التسديد").IsEnabled)throw new InvalidOperationException("Overpayment");
        Click("✓  تسديد كامل المبلغ");
        if(!ButtonByName("تأكيد تسجيل التسديد").IsEnabled)throw new InvalidOperationException("Full payment");
        CloseModal();
        using(var db=ledger.Open())
        {
            Transaction(p,Kind.Debt,db.Transactions.OrderBy(x=>x.Id).First());
            await Capture("edit");Click("حفظ التعديلات");root.UpdateLayout();Click("إلغاء");CloseModal();
        }
        Statement(p);await Capture("statement");CloseModal();
        CycleData cycle;using(var db=ledger.Open())cycle=HistoryQuery.Cycle(db,p.Id);
        var receipt=Render(Paper(p,cycle));
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(receipt));using(var stream=File.Create("verification/receipt.png"))png.Save(stream);
        foreach(var screen in new[]{Screen.Customers,Screen.File,Screen.History,Screen.Settings})
        {
            Navigate(screen,screen==Screen.History?null:p.Id);await Capture(screen.ToString());
        }
        About();await Capture("about");CloseModal();
        if(WindowStyle!=WindowStyle.SingleBorderWindow||ResizeMode!=ResizeMode.CanResize)
            throw new InvalidOperationException("Standard Windows caption missing");
        WindowState=WindowState.Maximized;
        if(WindowState!=WindowState.Maximized||WindowStyle!=WindowStyle.SingleBorderWindow)
            throw new InvalidOperationException("Standard maximized window failed");
        WindowState=WindowState.Normal;
        Navigate(Screen.Home);root.UpdateLayout();await WaitForViewReads();
        if(Elements(root).OfType<Button>().Any(b=>b.Content as string is "تحديث البيانات" or "خروج" or "نافذة (F11)"))
            throw new InvalidOperationException("Obsolete controls are still visible");
        // Populate exactly 263 synthetic customers and many more chronological rows.
        using(var db=ledger.Open())
        {
            using var tx=db.Database.BeginTransaction();
            db.Database.ExecuteSqlRaw("""
                WITH RECURSIVE nums(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM nums WHERE i<253)
                INSERT INTO Customers(Name,Phone,CreatedAt,CurrentBalance)
                SELECT 'تجربة إضافية '||i,'07000000000','2026-01-01 00:00:00',0 FROM nums;
                """);
            db.Database.ExecuteSqlInterpolated($"""
                WITH RECURSIVE nums(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM nums WHERE i<1000)
                INSERT INTO Transactions(CustomerId,Type,Amount,BalanceAfter,CreatedAt)
                SELECT {p.Id},CASE WHEN i%2=1 THEN 1 ELSE 2 END,100,
                    {p.CurrentBalance}+CASE WHEN i%2=1 THEN 100 ELSE 0 END,'2099-01-01 00:00:00' FROM nums;
                """);
            db.Database.ExecuteSqlRaw("UPDATE Metadata SET DataRevision=DataRevision+1;");
            tx.Commit();
        }
        await RefreshAsync();
        if(vm.People.Count!=263)throw new InvalidOperationException("Synthetic customer fixture failed");
        Navigate(Screen.Customers);root.UpdateLayout();await WaitForViewReads();
        if(Elements(root).OfType<Button>().Count(b=>b.Content as string=="حذف")!=20)
            throw new InvalidOperationException("Customer page is not bounded");
        Elements(root).OfType<Button>().Single(b=>b.Content as string=="التالي").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        root.UpdateLayout();
        if(Elements(root).OfType<Button>().Count(b=>b.Content as string=="حذف")!=20)
            throw new InvalidOperationException("Customer controls accumulated");
        Navigate(Screen.History);root.UpdateLayout();await WaitForViewReads();root.UpdateLayout();
        if(Elements(root).OfType<Border>().Count(b=>b.ContextMenu!=null)!=HistoryQuery.PageSize)
            throw new InvalidOperationException("History page is not bounded");
        Elements(root).OfType<Button>().Single(b=>b.Content as string=="التالي").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitForViewReads();root.UpdateLayout();
        if(Elements(root).OfType<Border>().Count(b=>b.ContextMenu!=null)!=HistoryQuery.PageSize)
            throw new InvalidOperationException("History controls accumulated");
        Navigate(Screen.Settings);root.UpdateLayout();
        if(Elements(root).OfType<Button>().Any(b=>b.Content as string=="حذف الزبون"))
            throw new InvalidOperationException("Settings still creates customer rows");
        Elements(root).OfType<Button>().Single(b=>b.Content as string=="إدارة الزبائن وحذف الحسابات").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        root.UpdateLayout();
        if(vm.Page!=Screen.ManageCustomers||Elements(root).OfType<Button>().Count(b=>b.Content as string=="حذف الزبون")!=20)
            throw new InvalidOperationException("Customer management page is not bounded");
        foreach(var effect in Enum.GetValues<SoundEffect>())using(UiSounds.OpenAsset(effect)){}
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
        async Task Capture(string name)
        {
            root.UpdateLayout();await WaitForViewReads();root.UpdateLayout();
            var jpeg=new JpegBitmapEncoder{QualityLevel=96};jpeg.Frames.Add(BitmapFrame.Create(Render((Border)((Border)Content).Child,1.35)));
            using var file=File.Create("verification/"+name+".jpg");jpeg.Save(file);
        }
    }
}
