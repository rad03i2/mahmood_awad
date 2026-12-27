using System.IO.Compression;

namespace StoreDebt;

public sealed class Archive(Ledger ledger)
{
    readonly object archiveGate=new();
    public const string Name="StoreDebt_Latest.sdbak";
    public string Folder=>Path.Combine(ledger.Root,"Backups");
    public string Latest=>Path.Combine(Folder,"Latest",Name);
    public string Daily=>Path.Combine(Folder,"Daily",$"StoreDebt_Daily_{DateTime.Today:yyyy-MM-dd}.sdbak");
    public string Monthly=>Path.Combine(Folder,"Monthly",$"StoreDebt_Monthly_{DateTime.Today:yyyy-MM}.sdbak");
    public IEnumerable<string> List(string layer)
    {
        string dir=Path.Combine(Folder,layer);
        return Directory.Exists(dir)? Directory.GetFiles(dir,"*.sdbak").OrderByDescending(File.GetLastWriteTimeUtc):[];
    }
    public Snapshot Inspect(string path)=>Snapshot.Read(path,ledger.Root);

    public static void Atomic(string file,Action<string> create)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var pending=file+"."+Guid.NewGuid()+".tmp";
        try
        {
            create(pending);
            using(var f=new FileStream(pending,FileMode.Open,FileAccess.Write)) f.Flush(true);
            if(File.Exists(file))File.Replace(pending,file,null);
            else File.Move(pending,file);
        }
        finally{File.Delete(pending);}
    }
    public static void Copy(string file,string target) => Atomic(target,tmp=>{
        File.Copy(file,tmp);
        if(Snapshot.Hash(file)!=Snapshot.Hash(tmp))throw new IOException("تعذّر التحقق من النسخة.");
    });

    void Build(string target,string purpose)
    {
        Atomic(target,temp=>{
            string path=Path.Combine(ledger.Root,Guid.NewGuid()+".tmp");
            try
            {
                using var db=ledger.Open();
                long revision;
                string origin;
                using(var copy=Books.Connect(path,SqliteOpenMode.ReadWriteCreate))
                {
                    copy.Open();
                    ((SqliteConnection)db.Database.GetDbConnection()).BackupDatabase(copy);
                    Books.Execute(copy,"PRAGMA journal_mode=DELETE;");
                    Snapshot.Check(copy);
                    revision=(long)Books.Execute(copy,"SELECT DataRevision FROM Metadata WHERE Id=1")!;
                    origin=(string)Books.Execute(copy,"SELECT Origin FROM Metadata WHERE Id=1")!;
                }
                var info=new Manifest(DateTime.UtcNow,Fmt.Version,Books.Schema,revision,
                    new FileInfo(path).Length,Snapshot.Hash(path),origin,purpose);
                using(var zip=ZipFile.Open(temp,ZipArchiveMode.Create))
                {
                    zip.CreateEntryFromFile(path,"database.db",CompressionLevel.Fastest);
                    using var json=zip.CreateEntry("manifest.json").Open();
                    JsonSerializer.Serialize(json,info);
                }
                Inspect(temp);
            }
            finally{ File.Delete(path); }
        });
    }
    void Trim(string layer,int count)
    {
        foreach(var old in List(layer).Skip(count))File.Delete(old);
    }
    internal void Safety(string reason)
    {
        string name=$"Safety_{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fffffff}_{reason}.sdbak";
        Build(Path.Combine(Folder,"Safety",name),reason);
        Trim("Safety",20);
    }

    public bool Sync()
    {
        lock(archiveGate)
        {
            using var db=ledger.Open();
            var state=db.Metadata.Single();
            Manifest? prev=null;
            if(File.Exists(Latest))
            {
                try{prev=Inspect(Latest).Info;}
                catch(InvalidDataException){ /* regenerate from the verified live ledger */ }
            }
            if(prev!=null && (prev.Origin!=state.Origin || prev.DataRevision>state.DataRevision))
                throw new InvalidOperationException("توجد نسخة أحدث أو من دفتر آخر. راجع الاستعادة أولًا.");
            bool changed=prev?.DataRevision!=state.DataRevision;
            if(changed)Build(Latest,"Latest");
            foreach(var file in new[]{Daily,Monthly})
            {
                if(!File.Exists(file) || Snapshot.Hash(file)!=Snapshot.Hash(Latest))
                {
                    Copy(Latest,file);
                    changed=true;
                }
            }
            Trim("Daily",30); Trim("Monthly",24);
            return changed;
        }
    }

    // Import only validated rows into our own schema. All live writes, including metadata,
    // share a single WAL transaction. No executable, schema or settings are imported.
    public void Restore(string path,string expectedHash,long expectedLiveRevision)
    {
        lock(archiveGate)RestoreLocked(path,expectedHash,expectedLiveRevision);
    }
    void RestoreLocked(string path,string expectedHash,long expectedLiveRevision)
    {
        var snapshot=Inspect(path);
        if(snapshot.Info.SHA256!=expectedHash)throw new InvalidOperationException("تغيّرت النسخة. أعد المعاينة.");
        long floor=snapshot.Info.DataRevision;
        if(File.Exists(Latest))
        {
            try{floor=Math.Max(floor,Inspect(Latest).Info.DataRevision);}
            catch(InvalidDataException){ }
        }
        ledger.Write(db=>{
            var state=db.Metadata.Single();
            if(state.DataRevision!=expectedLiveRevision)throw new InvalidOperationException("تغيّر الدفتر. أعد المعاينة.");
            db.Transactions.ExecuteDelete();
            db.Customers.ExecuteDelete();
            foreach(var batch in snapshot.People.Chunk(500))
            {
                db.Customers.AddRange(batch);
                db.SaveChanges();
                foreach(var p in batch)db.Entry(p).State=EntityState.Detached;
            }
            foreach(var batch in snapshot.Rows.Chunk(500))
            {
                db.Transactions.AddRange(batch);
                db.SaveChanges();
                foreach(var e in batch)db.Entry(e).State=EntityState.Detached;
            }
            if(db.Customers.Count()!=snapshot.People.Count || db.Transactions.Count()!=snapshot.Rows.Count ||
               db.Customers.Sum(x=>x.CurrentBalance)!=snapshot.Stats.Net)
                throw new InvalidDataException("لم تتطابق البيانات بعد الاستعادة.");
            state.RestoredFromRevision=snapshot.Info.DataRevision;
            state.RestoredAtUtc=DateTime.UtcNow;
            state.RestoreOperationId=Guid.NewGuid().ToString("N");
        },"BeforeRestore",floor);
    }
}
