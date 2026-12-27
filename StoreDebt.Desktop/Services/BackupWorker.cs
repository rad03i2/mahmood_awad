namespace StoreDebt;

public record Preferences(string? Voice=null,string? Drive=null,string? RestoredHash=null)
{
    public static Preferences Load(string root)
    {
        var file=Path.Combine(root,"preferences.json");
        return File.Exists(file)?JsonSerializer.Deserialize<Preferences>(File.ReadAllText(file))??new():new();
    }
}

public sealed class BackupWorker : IDisposable
{
    readonly Ledger book;
    readonly string? externalRoot;
    public const string CloudFolder="StoreDebt Cloud Backup";
    public string? External=>externalRoot==null?null:Path.Combine(externalRoot,"StoreDebt_Desktop_Backup",Archive.Name);
    public string? Cloud=>Prefs.Drive==null?null:Path.Combine(Prefs.Drive,CloudFolder,Archive.Name);
    public Preferences Prefs {get;private set;}
    public string LocalStatus {get;private set;}="بانتظار النسخ";
    public string DriveStatus {get;private set;}="لم يُحدَّد المجلد";
    public string ExternalStatus {get;private set;}="بانتظار المزامنة";
    public bool HasError {get;private set;}
    public event Action? Updated;
    readonly SemaphoreSlim local=new(1,1),external=new(1,1),cloud=new(1,1);
    readonly System.Threading.Timer retry;
    readonly object queueGate=new();
    readonly CancellationTokenSource shutdown=new();
    bool pending,scheduled;
    volatile bool stopped;
    public BackupWorker(Ledger ledger,string? externalRoot,Preferences? preferences=null)
    {
        book=ledger;this.externalRoot=externalRoot;
        Prefs=preferences??Preferences.Load(book.Root);
        retry=new(_=>Queue(),null,TimeSpan.FromMinutes(5),TimeSpan.FromMinutes(5));
        book.Committed+=Queue;
    }
    public void MarkRestored(string hash)
    {
        try{Configure(Prefs with { RestoredHash=hash });}
        catch(Exception e){Log(book.Root,"restore-preferences",e);}
    }
    public void Configure(Preferences settings)
    {
        Archive.Atomic(Path.Combine(book.Root,"preferences.json"),tmp=>File.WriteAllText(tmp,JsonSerializer.Serialize(settings)));
        Prefs=settings;
        if(Prefs.Drive!=null)Queue();
    }
    public void Queue()
    {
        lock(queueGate)
        {
            if(stopped)return;
            pending=true;
            if(scheduled)return;
            scheduled=true;
        }
        _=Task.Run(Drain);
    }
    async Task Drain()
    {
        // One scheduled worker, a bounded coalescing interval, no cancel/restart of
        // ZIP compression on every click. The live SQLite commit is already durable.
        try
        {
            while(true)
            {
                await Task.Delay(TimeSpan.FromSeconds(3),shutdown.Token);
                lock(queueGate)
                {
                    if(stopped){scheduled=false;return;}
                    pending=false;
                }
                await Sync(false,shutdown.Token);
                lock(queueGate)
                {
                    if(!pending){scheduled=false;return;}
                }
            }
        }
        catch(OperationCanceledException){lock(queueGate)scheduled=false;}
        catch(Exception e)
        {
            Log(book.Root,"backup-queue",e);
            bool again;lock(queueGate){scheduled=false;again=pending&&!stopped;}
            if(again)Queue();
        }
    }
    public async Task Sync(bool manual=true,CancellationToken token=default)
    {
        await local.WaitAsync(token);
        try
        {
            bool changed=await Task.Run(book.Archive.Sync);
            LocalStatus=changed?"تم التحديث والتحقق":"لا توجد تغييرات جديدة منذ آخر نسخة احتياطية";
            HasError=false;
        }
        catch(Exception ex)
        {
            HasError=true;LocalStatus="تعذّر تحديث النسخ المحلية. راجع مساحة القرص والنسخ المحفوظة.";
            Log(book.Root,"local",ex);return;
        }
        finally{local.Release();Updated?.Invoke();}
        async Task CloudLater()
        {
            if(!manual)await Task.Delay(2800,token);
            await Mirror(true,token);
        }
        await Task.WhenAll(Mirror(false,token),CloudLater());
    }
    async Task Mirror(bool drive,CancellationToken token)
    {
        var mutex=drive?cloud:external;
        await mutex.WaitAsync(token);
        try
        {
            var file=drive?Cloud:External;
            string? root=drive?Prefs.Drive:externalRoot;
            if(file==null || root==null)return;
            string status=await Task.Run(()=>{
                if(!Directory.Exists(root))return drive?"Google Drive غير متاح حاليًا":"القرص D غير متاح حاليًا";
                token.ThrowIfCancellationRequested();
                return book.Archive.MirrorTo(file,Prefs.RestoredHash);
            });
            if(drive)DriveStatus=status;else ExternalStatus=status;
        }
        catch(OperationCanceledException){}
        catch(Exception ex)
        {
            if(drive)DriveStatus="تعذّرت الكتابة إلى مجلد Google Drive";
            else ExternalStatus="تعذّرت المزامنة مع القرص D";
            Log(book.Root,drive?"cloud":"external",ex);
        }
        finally{mutex.Release();Updated?.Invoke();}
    }
    public static void Log(string root,string section,Exception e)
    {
        try
        {
            string dir=Directory.CreateDirectory(Path.Combine(root,"Logs")).FullName;
            File.AppendAllText(Path.Combine(dir,"app.log"),$"{DateTime.UtcNow:O} {section} {e.GetType().Name} {e.HResult}\n");
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
    }
    public void Dispose()
    {
        lock(queueGate){if(stopped)return;stopped=true;}
        retry.Dispose();shutdown.Cancel();book.Committed-=Queue;
        try{Task.Run(()=>Sync()).Wait(TimeSpan.FromSeconds(5));}
        catch(Exception e){Log(book.Root,"backup-exit",e);}
    }
}
