using Microsoft.Win32;
namespace StoreDebt;
public partial class Shell
{
    void RestoreDialog(string? first=null,bool drive=false)
    {
        var archive=ledger.Archive;
        var files=Col(6);
        var preview=new Border();
        var confirm=new CheckBox{Content="أفهم أن البيانات الحالية ستُستبدل، وستُحفظ نسخة أمان قبل الاستعادة.",
            FontSize=15,VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
        string? file=null;
        VerifiedSnapshot? selected=null;
        Summary? current=null;
        var apply=Primary("استعادة النسخة",()=>{
            if(file==null||selected==null||current==null||confirm.IsChecked!=true)return;
            string source=file,hash=selected.Info.SHA256;
            long before=current.Revision;
            preview.Child=T("جارٍ التحقق وحفظ نسخة الأمان واستعادة الحسابات…",16,Green,true,true);
            confirm.IsChecked=false;
            _=Run(()=>archive.Restore(source,hash,before),()=>{
                worker.MarkRestored(hash);CloseModal();vm.Go(Screen.Home);Draw();Notice("تمت الاستعادة والتحقق من الحسابات");
            },refresh:true);
        });
        apply.IsEnabled=false;
        confirm.Checked+=(_,_)=>apply.IsEnabled=selected!=null;
        confirm.Unchecked+=(_,_)=>apply.IsEnabled=false;
        FrameworkElement Stats(string title,Summary s)=>Card(Col(13,T(title,16,Ink,true),
            T("الزبائن  ·  "+Num(s.People)),T("الحركات  ·  "+Num(s.Rows)),
            T("الديون  ·  "+Money(s.Debt),14,Red),T("التسديدات  ·  "+Money(s.Paid),14,Green),
            T("الدين الحالي  ·  "+Money(s.Net),15,Red,true),T("المراجعة  ·  "+s.Revision,14,Muted)),15);
        void Pick(string path)
        {
            file=path;selected=null;confirm.IsChecked=false;confirm.IsEnabled=false;
            preview.Child=T("جارٍ فحص سلامة النسخة والحسابات…",16,Green,true,true);
            _=Run(()=>{
                using var db=ledger.Open();
                current=new Summary(db.Customers.Count(),db.Transactions.Count(),
                    db.Transactions.Where(x=>x.Type==Kind.Debt).Sum(x=>x.Amount),
                    db.Transactions.Where(x=>x.Type==Kind.Payment).Sum(x=>x.Amount),db.Metadata.Single().DataRevision);
                try{selected=archive.Preview(path);}catch(Exception e){BackupWorker.Log(ledger.Root,"preview",e);}
            },()=>{
                if(selected==null||current==null)
                {
                    preview.Child=P("لم يجتز الملف فحص السلامة والتوافق. اختر نسخة أخرى. لم تتغير الحسابات.",Red,16,true);
                    return;
                }
                var m=selected.Info;
                bool same=m.Origin!=null && m.DataRevision==current.Revision && selected.Stats==current &&
                    m.SHA256==LatestHash();
                confirm.IsEnabled=!same;
                preview.Child=Col(13,T(Path.GetFileName(path),16,Green,true),
                    T($"{Stamp(m.CreatedUtc.ToLocalTime())}   ·   {Num(m.DatabaseSize)} بايت   ·   {m.AppVersion}",14,Muted),
                    P(same?"هذه النسخة مطابقة للحالة الحالية.":"ستحل بيانات النسخة محل جميع الحسابات الحالية.",same?Green:Red),
                    Across("* 12 *",Stats("النسخة المختارة",selected.Stats),new Border(),Stats("البيانات الحالية",current)));
            });
        }
        string? LatestHash()
        {
            try{using var z=System.IO.Compression.ZipFile.OpenRead(archive.Latest);return Snapshot.Header(z).SHA256;}
            catch{return null;}
        }
        void Browse(bool google)
        {
            string? dir=google?Path.GetDirectoryName(worker.Cloud)??FindDrive():archive.Folder;
            var dlg=new OpenFileDialog{Filter="StoreDebt (*.sdbak)|*.sdbak",InitialDirectory=dir??"",
                Title=google?"استعادة من Google Drive":"اختيار نسخة احتياطية"};
            if(dlg.ShowDialog(this)==true)Pick(dlg.FileName);
        }
        foreach(var layer in new[]{"Latest","Daily","Monthly","Safety","Auto"})
        foreach(var item in archive.List(layer))
        {
            var choice=Btn(Col(2,T(layer switch{"Latest"=>"أحدث نسخة","Daily"=>"يومية","Monthly"=>"شهرية","Safety"=>"نسخة أمان",_=>"تلقائية"},15,Green,true),
                T(Stamp(File.GetLastWriteTime(item)),13,Muted)),()=>Pick(item),Soft);
            choice.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            choice.ToolTip=Path.GetFileName(item);
            choice.Margin=new Thickness(0,0,0,7);files.Children.Add(choice);
        }
        preview.Child=P("اختر نسخة من القائمة أو من جهازك لمقارنة بياناتها بالدفتر الحالي.",Muted,16,true);
        confirm.IsEnabled=false;
        Modal(Down("a 17 * 17 a",Card(Across("* a",T("استعادة النسخ الاحتياطية",21,White,true),
            Row(10,Primary("استعادة من Google Drive",()=>Browse(true)),Btn("اختيار ملف من الجهاز",()=>Browse(false)))),15,Ink),
            new Border(),Across("275 16 *",Card(Down("a 8 *",T("النسخ المتاحة",17,Ink,true),new Border(),Scroll(files)),14),
                new Border(),Card(preview,18)),new Border(),Across("* a",confirm,Row(10,apply,Btn("إلغاء",CloseModal)))),1010);
        ((Border)overlay.Children[0]).Height=600;
        if(first!=null&&File.Exists(first))Pick(first);
        else if(drive)Browse(true);
        else if(File.Exists(archive.Latest))Pick(archive.Latest);
    }
}
