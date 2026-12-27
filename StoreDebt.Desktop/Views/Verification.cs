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
        var eye=Elements(root).OfType<Button>().Single(b=>b.Tag is Secret key&&key==Secret.Total);
        if(eye.Content is not Viewbox)throw new InvalidOperationException("Vector eye icon missing");
        void OpenEye(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));root.UpdateLayout();}
        void EnterPin(params string[] values)
        {
            var boxes=Elements(overlay).OfType<PasswordBox>().ToArray();
            if(boxes.Length!=values.Length||boxes.Any(b=>b.PasswordChar!='*'||b.MaxLength!=4))
                throw new InvalidOperationException("PIN must use masked four-digit inputs");
            for(int i=0;i<values.Length;i++)boxes[i].Password=values[i];
        }
        OpenEye(eye);
        if(!overlay.IsVisible||vm.Visible(Secret.Total))throw new InvalidOperationException("Total must start locked");
        EnterPin("2468","2469");Click("حفظ وإظهار");
        if(!overlay.IsVisible||vm.Visible(Secret.Total))throw new InvalidOperationException("Mismatched setup revealed total");
        EnterPin("2468","2468");Click("حفظ وإظهار");
        if(overlay.IsVisible||!vm.Visible(Secret.Total)||eye.ToolTip as string!="إخفاء المبلغ")
            throw new InvalidOperationException("PIN setup did not reveal total");
        OpenEye(eye);
        if(overlay.IsVisible||vm.Visible(Secret.Total))throw new InvalidOperationException("Hiding must be immediate");
        OpenEye(eye);EnterPin("2469");Click("إظهار المبلغ");
        if(!overlay.IsVisible||vm.Visible(Secret.Total))throw new InvalidOperationException("Wrong PIN revealed total");
        Click("إلغاء");
        if(overlay.IsVisible||vm.Visible(Secret.Total))throw new InvalidOperationException("Cancel revealed total");
        OpenEye(eye);EnterPin("2468");Click("إظهار المبلغ");
        if(overlay.IsVisible||!vm.Visible(Secret.Total))throw new InvalidOperationException("Correct PIN did not reveal total");
        foreach(var key in new[]{Secret.TodayPaid,Secret.List,Secret.Person})
        {
            var other=Elements(root).OfType<Button>().Single(b=>b.Tag is Secret secret&&secret==key);
            OpenEye(other);
            if(overlay.IsVisible||!vm.Visible(key))throw new InvalidOperationException("Other eye unexpectedly requires PIN");
        }
        Draw();await Capture("visible");
        Navigate(Screen.Settings);root.UpdateLayout();Navigate(Screen.Home);root.UpdateLayout();
        if(vm.Visible(Secret.Total))throw new InvalidOperationException("Navigation must relock the total");
        OpenEye(Elements(root).OfType<Button>().Single(b=>b.Tag is Secret key&&key==Secret.Total));
        EnterPin("2468");Click("إظهار المبلغ");
        if(!vm.Visible(Secret.Total))throw new InvalidOperationException("PIN required after navigation");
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
                UPDATE Customers SET Name='حسين تجريبي' WHERE Name='تجربة إضافية 1';
                UPDATE Customers SET Name='حسن تجريبي' WHERE Name='تجربة إضافية 2';
                UPDATE Customers SET Name='محمد حازم' WHERE Name='تجربة إضافية 3';
                UPDATE Customers SET Name='محمد علي حيدر' WHERE Name='تجربة إضافية 4';
                INSERT INTO Transactions(CustomerId,Type,Amount,BalanceAfter,CreatedAt)
                SELECT Id,1,100,100,'2098-01-01 00:00:00' FROM Customers
                WHERE Name IN ('حسين تجريبي','حسن تجريبي','محمد حازم','محمد علي حيدر');
                UPDATE Customers SET CurrentBalance=100 WHERE Name IN ('حسين تجريبي','حسن تجريبي','محمد حازم','محمد علي حيدر');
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
        Navigate(Screen.Home,p.Id);root.UpdateLayout();await WaitForViewReads();root.UpdateLayout();
        var homeCustomers=Elements(root).OfType<MoreRows<Customer>>().Single();
        var homeHistory=Elements(root).OfType<MoreRows<Entry>>().Single();
        await CheckMore(homeCustomers,20,40,x=>x.Id);
        await CheckMore(homeHistory,HistoryQuery.PageSize,2*HistoryQuery.PageSize,x=>x.Id);
        Navigate(Screen.Customers);root.UpdateLayout();
        var directory=Elements(root).OfType<MoreRows<Customer>>().Single();
        await CheckMore(directory,20,40,x=>x.Id);
        while(directory.HasMore)
        {
            var n=directory.RowCount;
            await ClickMore(directory);
            if(directory.RowCount!=Math.Min(n+20,263))throw new InvalidOperationException("Customer batch size");
        }
        if(directory.RowCount!=263||directory.Items.OfType<Customer>().Select(x=>x.Id).Distinct().Count()!=263||
            Elements(directory).OfType<Button>().Count(b=>b.Content as string=="حذف")>=100)
            throw new InvalidOperationException("Customer rows should remain virtualized at end of list");
        var search=Elements(root).OfType<TextBox>().Single();
        search.Text="غير موجود في الاختبار";
        await Task.Delay(350);root.UpdateLayout();
        if(directory.RowCount!=0||directory.HasMore)throw new InvalidOperationException("Customer search must reset batches");
        search.Clear();await Task.Delay(350);root.UpdateLayout();
        if(directory.RowCount!=20||!directory.HasMore)throw new InvalidOperationException("Customer search reset failed");

        Navigate(Screen.File,p.Id);root.UpdateLayout();await WaitForViewReads();root.UpdateLayout();
        await CheckMore(Elements(root).OfType<MoreRows<Entry>>().Single(),25,50,x=>x.Id);
        Navigate(Screen.History);root.UpdateLayout();await WaitForViewReads();root.UpdateLayout();
        var history=Elements(root).OfType<MoreRows<Entry>>().Single();
        await CheckMore(history,HistoryQuery.PageSize,2*HistoryQuery.PageSize,x=>x.Id);
        for(int n=0;n<8;n++)await ClickMore(history);
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        await Task.Delay(250);root.UpdateLayout();
        int distinctHistory=history.Items.OfType<Entry>().Select(x=>x.Id).Distinct().Count();
        int realizedHistory=Enumerable.Range(0,history.Items.Count).Count(i=>history.ItemContainerGenerator.ContainerFromIndex(i)!=null);
        if(history.RowCount!=250||distinctHistory!=250||realizedHistory>=100)
            throw new InvalidOperationException($"History paging: rows={history.RowCount}, distinct={distinctHistory}, realized={realizedHistory}, viewport={history.Scroller?.ViewportHeight}, extent={history.Scroller?.ExtentHeight}");
        history.Scroller!.ScrollToTop();root.UpdateLayout();
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        await Task.Delay(250);root.UpdateLayout();
        if(Enumerable.Range(0,history.Items.Count).Count(i=>history.ItemContainerGenerator.ContainerFromIndex(i)!=null)>=100)
            throw new InvalidOperationException("History did not release offscreen containers after scrolling back");
        Elements(root).OfType<TextBox>().First(t=>t.Tag as string=="بحث في الحركات أو اسم الزبون").Text="غير موجود في الاختبار";
        await WaitForViewReads();root.UpdateLayout();
        if(history.RowCount!=0||history.HasMore)throw new InvalidOperationException("History search must reset batches");

        Navigate(Screen.Settings);root.UpdateLayout();
        if(Elements(root).OfType<Button>().Any(b=>b.Content as string=="حذف الزبون"))
            throw new InvalidOperationException("Settings still creates customer rows");
        Elements(root).OfType<Button>().Single(b=>b.Content as string=="إدارة الزبائن وحذف الحسابات").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        root.UpdateLayout();
        if(vm.Page!=Screen.ManageCustomers)throw new InvalidOperationException("Customer management page failed");
        await CheckMore(Elements(root).OfType<MoreRows<Customer>>().Single(),20,40,x=>x.Id);
        if(UiSounds.AssetName(SoundEffect.Open)!=UiSounds.AssetName(SoundEffect.Touch)||
            UiSounds.Duration(SoundEffect.Open)!=UiSounds.Duration(SoundEffect.Touch))
            throw new InvalidOperationException("Opening screens must use the tap sound");
        Console.WriteLine("Load-more smoke passed: hidden scrollbars, all lists, preserved rows, no duplicates, virtualization and search reset.");
        // All search boxes must use the same strict name-position priority.
        foreach(var screen in new[]{Screen.Home,Screen.Customers,Screen.ManageCustomers})
        {
            Navigate(screen,p.Id);root.UpdateLayout();await WaitForViewReads();root.UpdateLayout();
            var list=Elements(root).OfType<MoreRows<Customer>>().Single();
            var box=Elements(root).OfType<TextBox>().Single();
            await CheckNames(box,list,"ح",["حسين تجريبي","حسن تجريبي"]);
            await CheckNames(box,list,"حا",["محمد حازم"]);
            await CheckNames(box,list,"حي",["محمد علي حيدر"]);
            await CheckNames(box,list,"سين",[]);
        }
        Navigate(Screen.History);root.UpdateLayout();await WaitForViewReads();root.UpdateLayout();
        var movements=Elements(root).OfType<MoreRows<Entry>>().Single();
        var historyBox=Elements(root).OfType<TextBox>().First(t=>t.Tag as string=="بحث في الحركات أو اسم الزبون");
        foreach(var (term,names) in new (string,string[])[]{
            ("ح",["حسين تجريبي","حسن تجريبي"]),("حا",["محمد حازم"]),("حي",["محمد علي حيدر"]),("سين",[])})
        {
            historyBox.Text=term;await WaitForViewReads();root.UpdateLayout();
            if(!movements.Items.OfType<Entry>().Select(e=>e.Customer.Name).Order().SequenceEqual(names.Order()))
                throw new InvalidOperationException("Smart search failed in global history: "+term);
        }
        Console.WriteLine("Smart search smoke passed in Home, Directory, Manage Customers and History.");
        async Task CheckNames(TextBox box,MoreRows<Customer> list,string term,string[] names)
        {
            box.Text=term;await Task.Delay(220);root.UpdateLayout();
            if(list.HasMore||!list.Items.OfType<Customer>().Select(x=>x.Name).Order().SequenceEqual(names.Order()))
                throw new InvalidOperationException("Smart search failed in "+vm.Page+": "+term);
        }
        async Task CheckMore<TItem>(MoreRows<TItem> list,int first,int second,Func<TItem,long> id) where TItem:class
        {
            root.UpdateLayout();
            if(list.RowCount!=first||!list.HasMore||list.Scroller?.VerticalScrollBarVisibility!=ScrollBarVisibility.Hidden||
                list.Scroller.PanningMode!=PanningMode.VerticalOnly||!VirtualizingPanel.GetIsVirtualizing(list))
                throw new InvalidOperationException("Initial batch, hidden scroll or virtualization failed");
            var original=list.Items.OfType<TItem>().Select(id).ToArray();
            var scroll=list.Scroller!;
            scroll.ScrollToTop();root.UpdateLayout();
            if(Elements(list).OfType<Button>().Any(b=>b.Content as string is "التالي" or "السابق"))
                throw new InvalidOperationException("Old pagination still exists");
            var topMore=Elements(list).OfType<Button>().FirstOrDefault(b=>b.Content as string=="المزيد");
            if(topMore!=null&&topMore.TranslatePoint(new Point(0,0),scroll).Y<scroll.ActualHeight)
                throw new InvalidOperationException("More must be at the end, not fixed below the viewport");
            await ClickMore(list);
            if(list.RowCount!=second||!list.Items.OfType<TItem>().Take(first).Select(id).SequenceEqual(original)||
                list.Items.OfType<TItem>().Select(id).Distinct().Count()!=second||scroll.VerticalOffset<=0)
                throw new InvalidOperationException("More must append while preserving old records and scroll");
        }
        async Task ClickMore<TItem>(MoreRows<TItem> list) where TItem:class
        {
            var scroll=list.Scroller!;
            Button? more=null;
            for(int attempt=0;attempt<5;attempt++)
            {
                scroll.ScrollToEnd();root.UpdateLayout();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
                root.UpdateLayout();
                more=Elements(list).OfType<Button>().FirstOrDefault(b=>b.Content as string=="المزيد"&&b.IsEnabled);
                if(more!=null)
                {
                    var top=more.TranslatePoint(new Point(0,0),scroll).Y;
                    if(top<scroll.ActualHeight&&top+more.ActualHeight>0)break;
                    more=null;
                }
            }
            if(more==null)throw new InvalidOperationException("More footer not reachable by scrolling");
            more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,more));
            await WaitForViewReads();root.UpdateLayout();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
            root.UpdateLayout();
        }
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
