namespace StoreDebt;

public partial class App : Application
{
    Mutex? mutex;
    BackupWorker? worker;
    Voice? voice;
    string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"StoreDebt.Desktop");
    bool smoke;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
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
            var startup=await Task.Run(()=>{
                var book=new Ledger(root);
                var initial=new MainViewModel(book).ReadDashboard();
                UiSounds.Initialize();
                return (Book:book,Initial:initial);
            });
            var ledger=startup.Book;
            worker=new BackupWorker(ledger,smoke?null:@"D:\");
            voice=new Voice(worker.Prefs.Voice);
            var window=new Shell(ledger,worker,voice,smoke,startup.Initial);
            MainWindow=window;
            window.Show();
            ShutdownMode=ShutdownMode.OnMainWindowClose;
            worker.Queue();
            if(smoke)Dispatcher.InvokeAsync(async ()=>{
                try{await window.VerifyViews();Shutdown(0);}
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
        worker?.Dispose();voice?.Dispose();UiSounds.Dispose();mutex?.Dispose();
        if(smoke)try{Directory.Delete(root,true);}catch(IOException){}
        base.OnExit(e);
    }
}
