using System.Net.Http;
using System.ComponentModel;

namespace StoreDebt;

public partial class Shell
{
    static readonly HttpClient UpdateHttp=new(){Timeout=Timeout.InfiniteTimeSpan};

    async void CheckForUpdates()
    {
        if(busy)return;
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var service=new ReleaseUpdates(UpdateHttp);
        var label=P("جارٍ التحقق من أحدث إصدار على GitHub…",Ink,16);
        Modal(Col(18,T("تحديث البرنامج",21,Ink,true),label,Btn("إلغاء",()=>timeout.Cancel())),510);
        busy=true;
        ReleasePackage? package;
        try{package=await service.Check(System.Version.Parse(Fmt.Version),timeout.Token);}
        catch(OperationCanceledException){busy=false;CloseModal();Notice("توقف البحث عن التحديث.");return;}
        catch(Exception ex){busy=false;CloseModal();Notice(UpdateError(ex,"تعذّر البحث عن تحديث. تحقق من الإنترنت وحاول مجددًا."),true);return;}
        busy=false;
        if(package==null)
        {
            CloseModal();Notice("لا يوجد إصدار أحدث منشور. الإصدار الحالي "+Fmt.Version);return;
        }
        Ask("يتوفر إصدار جديد "+package.Version.ToString(3),
            $"الإصدار الحالي {Fmt.Version}. حجم التنزيل {package.Size/1048576.0:0.0} MB. بعد التحقق من الملف سيُفتح المثبّت ويُغلق البرنامج بأمان. ستبقى قاعدة البيانات والنسخ الاحتياطية محفوظة.",
            "تنزيل وتثبيت",()=>DownloadUpdate(service,package),danger:false);
    }

    async void DownloadUpdate(ReleaseUpdates service,ReleasePackage package)
    {
        if(busy)return;
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(15));
        var label=P("جارٍ تنزيل مثبّت Windows…",Ink,16);
        var bar=new ProgressBar{Minimum=0,Maximum=100,Height=12,Foreground=Brush(Green)};
        Modal(Col(18,T("تنزيل الإصدار "+package.Version.ToString(3),21,Ink,true),label,bar,Btn("إلغاء",()=>timeout.Cancel())),510);
        busy=true;
        string? file=null;
        try
        {
            var progress=new Progress<int>(n=>{bar.Value=n;label.Text=$"جارٍ التنزيل والتحقق   {n}%";});
            file=await service.Download(package,progress,timeout.Token);
            // The normal Windows installer requests UAC consent. Keep the ledger open if consent is denied.
            using var process=Process.Start(new ProcessStartInfo(file){UseShellExecute=true,Verb="runas"})
                ??throw new InvalidOperationException("تعذّر فتح المثبّت.");
            busy=false;
            Application.Current.Shutdown();
        }
        catch(Exception ex)
        {
            if(file!=null)try{Directory.Delete(Path.GetDirectoryName(file)!,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            busy=false;CloseModal();
            Notice(ex is OperationCanceledException?"توقف تنزيل التحديث.":UpdateError(ex,"تعذّر تثبيت التحديث. بقي البرنامج وبياناتك بحالتهما الحالية."),true);
        }
    }

    static string UpdateError(Exception ex,string fallback)=>ex switch
    {
        InvalidDataException or InvalidOperationException=>ex.Message,
        Win32Exception w when w.NativeErrorCode==1223=>"أُلغيت موافقة Windows على التثبيت.",
        _=>fallback
    };
}
