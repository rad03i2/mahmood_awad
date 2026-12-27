namespace StoreDebt;

public partial class App : Application
{
    const string MutexName=@"Local\StoreDebt.Desktop.v1",ActivateName=@"Local\StoreDebt.Desktop.Activate.v1";
    Mutex? mutex;
    EventWaitHandle? activation;
    RegisteredWaitHandle? activationListener;
    readonly CancellationTokenSource startupAudioStop=new();
    BackupWorker? worker;
    Voice? voice;
    Window? loadingWindow;
    bool handingOff;
    string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"StoreDebt.Desktop");
    bool smoke;
    protected override async void OnStartup(StartupEventArgs e)
    {
        var watch=Stopwatch.StartNew();
        base.OnStartup(e);
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-GB");
        smoke=e.Args is ["--smoke"];
        if(smoke)root=Directory.CreateTempSubdirectory("StoreDebt-Verify-").FullName;
        else
        {
            mutex=new Mutex(true,MutexName,out bool owner);
            if(!owner)
            {
                // Double-clicking the shortcut should foreground the existing app.
                // Automatic sign-in launches do not steal focus from an open app.
                if(!e.Args.Contains("--startup"))SignalExistingInstance();
                Shutdown();return;
            }
            ListenForActivation();
        }
        DispatcherUnhandledException+=(_,args)=>{args.Handled=true;Fail(args.Exception);};
        try
        {
            // Paint the window first; never show empty or incorrect balances while
            // the existing ledger is being checked. Closing it cancels the launch.
            loadingWindow=MakeLoadingWindow(smoke);
            loadingWindow.Closed+=(_,_)=>{if(!handingOff&&!Dispatcher.HasShutdownStarted)Shutdown();};
            MainWindow=loadingWindow;
            loadingWindow.Show();
            long firstWindowMs=watch.ElapsedMilliseconds;
            var startup=await Task.Run(()=>{
                var timer=Stopwatch.StartNew();
                var book=new Ledger(root);
                long ledgerMs=timer.ElapsedMilliseconds;
                var initial=new MainViewModel(book).ReadDashboard();
                long dashboardMs=timer.ElapsedMilliseconds-ledgerMs;
                var preferences=Preferences.Load(root);
                return (Book:book,Initial:initial,Prefs:preferences,LedgerMs:ledgerMs,DashboardMs:dashboardMs);
            });
            if(Dispatcher.HasShutdownStarted)return;
            var ledger=startup.Book;
            worker=new BackupWorker(ledger,smoke?null:@"D:\",startup.Prefs);
            voice=new Voice(worker.Prefs.Voice);
            var window=new Shell(ledger,worker,voice,smoke,startup.Initial);
            MainWindow=window;
            window.Show();
            handingOff=true;loadingWindow.Close();loadingWindow=null;
            ShutdownMode=ShutdownMode.OnMainWindowClose;
            long readyMs=watch.ElapsedMilliseconds;
            RecordStartup($"FirstWindowMs={firstWindowMs}; ReadyMs={readyMs}; LedgerMs={startup.LedgerMs}; DashboardMs={startup.DashboardMs}",smoke);
            worker.Queue();
            // The real system volume is never touched by test/smoke mode.
            // The exact release gate also makes it inert in subsequent versions.
            if(!smoke&&Fmt.Version==ReleaseVolumeBoost.TargetVersion)
            {
                var boost=ReleaseVolumeBoost.RunOnce(root,Fmt.Version,WindowsMasterVolume.SetMaximum,startupAudioStop.Token);
                _=Task.Run(async ()=>{
                    var result=await boost;
                    if(result is VolumeBoostResult.Failed or VolumeBoostResult.Unavailable)
                        BackupWorker.Log(root,"one-time-volume",new InvalidOperationException("Default audio endpoint unavailable."));
                });
            }
            if(smoke)Dispatcher.InvokeAsync(async ()=>{
                try{await window.VerifyViews();Shutdown(0);}
                catch(Exception ex){Fail(ex);}
            },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        catch(Exception ex){if(!Dispatcher.HasShutdownStarted)Fail(ex);}
    }
    static Window MakeLoadingWindow(bool preview)
    {
        var panel=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        panel.Children.Add(new TextBlock{Text="دفتر ديون المحل",FontSize=28,FontWeight=FontWeights.Bold,
            Foreground=new SolidColorBrush(Color.FromRgb(0,108,67)),HorizontalAlignment=HorizontalAlignment.Center});
        panel.Children.Add(new TextBlock{Text="جارٍ فتح الدفتر والتحقق من البيانات…",FontSize=16,
            HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,14,0,18)});
        panel.Children.Add(new ProgressBar{IsIndeterminate=true,Width=240,Height=5});
        return new Window{Title="دفتر ديون المحل  ·  StoreDebt Desktop",
            FlowDirection=FlowDirection.RightToLeft,FontFamily=new FontFamily("Segoe UI"),
            Width=1366,Height=768,MinWidth=850,MinHeight=520,WindowStartupLocation=WindowStartupLocation.CenterScreen,
            WindowStyle=WindowStyle.SingleBorderWindow,ResizeMode=ResizeMode.CanResize,
            WindowState=preview?WindowState.Normal:WindowState.Maximized,
            Background=new SolidColorBrush(Color.FromRgb(244,249,247)),Content=panel};
    }
    void ListenForActivation()
    {
        try
        {
            activation=new EventWaitHandle(false,EventResetMode.AutoReset,ActivateName);
            activationListener=ThreadPool.RegisterWaitForSingleObject(activation,(_,_)=>{
                if(!Dispatcher.HasShutdownStarted)
                    Dispatcher.InvokeAsync(()=>{
                        if(MainWindow is not Window w||!w.IsVisible)return;
                        if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Maximized;
                        w.Activate();
                    });
            },null,Timeout.Infinite,false);
        }
        catch(Exception ex){BackupWorker.Log(root,"instance-activation",ex);}
    }
    static void SignalExistingInstance()
    {
        // The primary instance may still be starting, so briefly retry opening
        // the activation event without starting a second copy of the ledger.
        for(int i=0;i<4;i++)
        {
            try{using var signal=EventWaitHandle.OpenExisting(ActivateName);signal.Set();return;}
            catch(WaitHandleCannotBeOpenedException){if(i<3)Thread.Sleep(80);}
            catch(UnauthorizedAccessException){return;}
        }
    }
    void RecordStartup(string timing,bool verification)
    {
        try
        {
            if(verification)
            {
                Directory.CreateDirectory("verification");
                File.WriteAllText(Path.Combine("verification","startup-timing.txt"),timing);
            }
            else _=Task.Run(()=>{
                try
                {
                    var logs=Directory.CreateDirectory(Path.Combine(root,"Logs")).FullName;
                    // A single latest measurement, not an unbounded log.
                    File.WriteAllText(Path.Combine(logs,"startup-timing.txt"),timing);
                }
                catch(IOException){}catch(UnauthorizedAccessException){}
            });
        }
        catch(IOException){}catch(UnauthorizedAccessException){}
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
        startupAudioStop.Cancel();
        activationListener?.Unregister(null);activation?.Dispose();
        worker?.Dispose();voice?.Dispose();UiSounds.Dispose();mutex?.Dispose();
        if(smoke)try{Directory.Delete(root,true);}catch(IOException){}
        base.OnExit(e);
    }
}
