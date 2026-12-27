namespace StoreDebt;

public partial class App : Application
{
    Mutex? mutex;
    BackupWorker? worker;
    Voice? voice;
    string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"StoreDebt.Desktop");
    bool smoke;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-GB");
        smoke=e.Args is ["--smoke"];
        if(smoke)root=Directory.CreateTempSubdirectory("StoreDebt-Verify-").FullName;
        else
        {
            mutex=new Mutex(true,@"Local\StoreDebt.Desktop.v1",out bool owner);
            if(!owner){if(!e.Args.Contains("--startup"))MessageBox.Show("دفتر ديون المحل مفتوح بالفعل.");Shutdown();return;}
        }
        DispatcherUnhandledException+=(_,args)=>{
            args.Handled=true;Fail(args.Exception);
        };
        try
        {
            var ledger=new Ledger(root);
            worker=new BackupWorker(ledger,smoke?null:@"D:\");
            voice=new Voice(worker.Prefs.Voice);
            var window=new Shell(ledger,worker,voice,smoke);
            MainWindow=window;
            window.Show();
            worker.Queue();
            if(smoke)Dispatcher.InvokeAsync(()=>{
                try{window.VerifyViews();Shutdown(0);}
                catch(Exception ex){Fail(ex);}
            },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        catch(Exception ex){Fail(ex);}
    }
    void Fail(Exception ex)
    {
        BackupWorker.Log(root,"application",ex);
        if(smoke)File.WriteAllText("smoke-failure.txt",ex.ToString());
        else MessageBox.Show("تعذر إكمال العملية. لم تُحذف قاعدة البيانات. راجع سجل التشغيل في\n"+root+"\n"+ex.Message,"دفتر ديون المحل");
        Shutdown(1);
    }
    protected override void OnExit(ExitEventArgs e)
    {
        worker?.Dispose();voice?.Dispose();mutex?.Dispose();
        if(smoke)try{Directory.Delete(root,true);}catch(IOException){}
        base.OnExit(e);
    }
}
