using Microsoft.Win32;
using System.Windows.Threading;

namespace StoreDebt;
public partial class Shell
{
    FrameworkElement Settings()
    {
        var a=ledger.Archive;
        var sound=Col(9);
        string? chosen=voice.Selected;
        foreach(var v in voice.Voices)
        {
            var opt=new RadioButton{GroupName="voice",Content=$"{v.Name}   ·   {v.Culture.Name}   ·   {v.Gender}",
                IsChecked=v.Name==chosen,FontSize=16,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(10)};
            opt.Checked+=(_,_)=>chosen=v.Name;
            sound.Children.Add(Card(opt,9,Mint,10,false));
        }
        if(voice.Voices.Length==0)sound.Children.Add(P("لا توجد أصوات عربية مثبتة على Windows.",Red));
        var test=Btn("تجربة الصوت",()=>{
            if(chosen==null)return;
            try{voice.Test(chosen,"تم تسجيل دين بمبلغ خمسة آلاف دينار عراقي");}
            catch(Exception){Notice("تعذّر تشغيل الصوت. تحقق من إعدادات Windows.",true);}
        });
        var save=Primary("✓  حفظ الاختيار",()=>{
            if(chosen==null)return;
            try
            {
                voice.Set(chosen);worker.Configure(worker.Prefs with {Voice=chosen});Notice("تم حفظ الصوت");
            }
            catch(Exception){Notice("تعذّر اعتماد الصوت على الجهاز.",true);}
        });
        var speech=Card(Col(12,T("إعدادات الصوت والنطق الآلي",19,Ink,true),
            P("اختر الصوت العربي لنطق مبلغ الدين بعد تسجيله وتأكيد التسديد الكامل."),sound,
            chosen==null?null:Row(10,test,save)));
        var search=Input("بحث عن زبون بالاسم أو الهاتف أو العنوان");
        var people=new StackPanel();
        void Fill()
        {
            people.Children.Clear();
            Batch(people,vm.Matches().ToList(),p=>LineRow(Across("* 180 a",
                Col(2,T(p.Name,16,Ink,true),T(p.Phone,13,Muted)),T(vm.Display(Secret.List,p.CurrentBalance),16,Red,true),
                Btn("حذف الزبون",()=>Delete(p),Blush,Red,true))));
        }
        Fill();search.TextChanged+=(_,_)=>{vm.Search=search.Text;Fill();};
        var peopleScroll=Scroll(people);peopleScroll.MaxHeight=285;
        var manage=Card(Col(10,T("إدارة الزبائن وحذف الحسابات",19,Ink,true),
            P("يمكن حذف الحساب بعد تسديد الدين بالكامل. ستُحذف معه جميع حركاته بعد التأكيد."),
            Across("* 45",search,Eye(Secret.List,Fill)),peopleScroll));
        var local=P("");var ext=P("");var cloud=P("");
        async void SummaryText()
        {
            var statuses=await Task.Run(()=>{
                string Info(string? file)
                {
                    if(file==null||!File.Exists(file))return "لا توجد نسخة حتى الآن";
                    try
                    {
                        using var z=System.IO.Compression.ZipFile.OpenRead(file);
                        var m=Snapshot.Header(z);
                        return $"آخر تحديث  {Stamp(m.CreatedUtc.ToLocalTime())}     ·     المراجعة  {m.DataRevision}";
                    }
                    catch{return "الملف غير قابل للقراءة";}
                }
                return new[]{worker.LocalStatus+"\n"+Info(a.Latest)+
                    $"\nالنسخ اليومية  {a.List("Daily").Count()} / 30    ·    الشهرية  {a.List("Monthly").Count()} / 24    ·    الحماية  {a.List("Safety").Count()} / 20",
                    worker.ExternalStatus+"\n"+Info(worker.External),
                    worker.DriveStatus+"\n"+Info(worker.Cloud)};
            });
            local.Text=statuses[0];ext.Text=statuses[1];cloud.Text=statuses[2];
        }
        void Changed()=>Dispatcher.BeginInvoke(new Action(SummaryText));
        local.Loaded+=(_,_)=>{worker.Updated+=Changed;SummaryText();};
        local.Unloaded+=(_,_)=>worker.Updated-=Changed;
        void OpenFolder(string? file)
        {
            if(file==null||!Directory.Exists(file)){Notice("المجلد غير متاح حاليًا",true);return;}
            Launch(file);
        }
        async void Sync(){Notice("جارٍ التحقق من النسخ…");await worker.Sync();SummaryText();}
        var backup=Card(Col(13,T("النسخ الاحتياطي المحتفظ به محليًا",19,Ink,true),
            P("تُحدّث النسخة المحلية تلقائيًا بعد حفظ العمليات. يحتفظ البرنامج بنسخة أمان قبل الحذف والتعديل والاستعادة."),
            local,P(a.Folder),Row(10,Primary("إنشاء نسخة احتياطية الآن",Sync),Btn("فتح مجلد النسخ",()=>OpenFolder(a.Folder)),
            Btn("استعادة نسخة احتياطية",()=>RestoreDialog()))));
        var external=Card(Col(13,T("النسخة الاحتياطية خارج قرص C",19,Ink,true),ext,P(worker.External??""),
            Row(10,Primary("مزامنة النسخة الخارجية الآن",Sync),Btn("فتح مجلد النسخة الخارجية",()=>OpenFolder(Path.GetDirectoryName(worker.External))),
            Btn("استعادة من D",()=>RestoreDialog(worker.External)))));
        var drive=Card(Col(13,T("النسخة السحابية عبر Google Drive for desktop",19,Ink,true),
            P("اختر مجلدًا متزامنًا على جهازك. بعد الإعداد يُحدّث البرنامج النسخة تلقائيًا. يتولى تطبيق Google رفع الملف إلى حسابك."),
            cloud,P(worker.Cloud??""),
            Row(8,worker.Cloud==null?null:Primary("مزامنة Google Drive الآن",Sync),
            worker.Cloud==null?null:Btn("فتح مجلد Google Drive",()=>OpenFolder(Path.GetDirectoryName(worker.Cloud))),
            Btn(worker.Cloud==null?"إعداد Google Drive لأول مرة":"تغيير مجلد Google Drive",ChooseDrive),
            Btn("استعادة من Google Drive",()=>RestoreDialog(worker.Cloud,true)))));
        return Scroll(Col(18,Header("الإعدادات","الصوت وإدارة الحسابات وحماية البيانات",Btn("حول البرنامج",About)),
            speech,manage,backup,external,drive,Card(Col(10,T("معلومات النظام",18,Ink,true),
            T("دفتر ديون المحل    ·    الإصدار "+Fmt.Version+"    ·    SQLite محلية تعمل بدون إنترنت"),
            Primary("البحث عن تحديث البرنامج",CheckForUpdates),P(ledger.FilePath)))));
    }
    static string? FindDrive()
    {
        foreach(var root in new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Google Drive")}
            .Concat(Directory.GetLogicalDrives().Select(x=>Path.Combine(x,"My Drive"))))
            if(Directory.Exists(root))return root;
        return null;
    }
    void ChooseDrive()
    {
        var dlg=new OpenFolderDialog{Title="اختر مجلدًا متزامنًا مع Google Drive",InitialDirectory=worker.Prefs.Drive??FindDrive()??""};
        if(dlg.ShowDialog(this)!=true)return;
        var folder=dlg.FolderName;
        Ask("تأكيد مجلد النسخ","سيُحفظ ملف الدفتر في هذا المجلد تلقائيًا. تأكد أن المجلد خاص بك ومتزامن مع Google Drive.\n"+folder,
            "حفظ المجلد",()=>{worker.Configure(worker.Prefs with {Drive=folder});CloseModal();Draw();},danger:false);
    }
}
