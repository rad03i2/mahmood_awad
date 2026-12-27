namespace StoreDebt;
public partial class Shell
{
    internal void VerifyViews()
    {
        if(!IsVisible||vm.People.Count!=0)throw new InvalidOperationException("Startup smoke test failed");
        Directory.CreateDirectory("verification");
        for(int i=1;i<=10;i++)
        {
            long id=ledger.SaveCustomer(0,"مستخدم "+i,"07000000000","العنوان التجريبي "+i);
            ledger.Post(id,Kind.Debt,i==1?25000:i*10000,"مواد غذائية");
            ledger.Post(id,Kind.Debt,12500,"ألبان وأجبان");
            ledger.Post(id,Kind.Payment,10000,"دفعة نقدية");
        }
        Refresh();Capture("home");
        var p=vm.Person!;
        foreach(var key in Enum.GetValues<Secret>())vm.Toggle(key);
        Draw();Capture("visible");
        CustomerForm();Capture("create");CloseModal();
        Transaction(p,Kind.Debt);Capture("debt");CloseModal();
        Transaction(p,Kind.Payment);Capture("payment");CloseModal();
        Statement(p);Capture("statement");CloseModal();
        var receipt=Render(Paper(p));
        var sample=new JpegBitmapEncoder{QualityLevel=82};sample.Frames.Add(BitmapFrame.Create(receipt));
        using(var file=File.Create("verification/paper.jpg"))sample.Save(file);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(receipt));using(var stream=File.Create("verification/receipt.png"))png.Save(stream);
        foreach(var screen in new[]{Screen.Customers,Screen.File,Screen.History,Screen.Settings})
        {
            Navigate(screen,screen==Screen.History?null:p.Id);Capture(screen.ToString());
        }
        About();Capture("about");CloseModal();
        ledger.Archive.Sync();
        File.Copy(ledger.Archive.Latest,"verification/demo.sdbak",true);
        void Capture(string name)
        {
            root.UpdateLayout();
            var jpeg=new JpegBitmapEncoder{QualityLevel=86};jpeg.Frames.Add(BitmapFrame.Create(Render((Border)Content,1)));
            using var file=File.Create("verification/"+name+".jpg");jpeg.Save(file);
        }
    }
}
